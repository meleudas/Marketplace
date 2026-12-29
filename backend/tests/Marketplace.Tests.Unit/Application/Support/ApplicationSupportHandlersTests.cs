using Marketplace.Application.Common.Ports;
using Marketplace.Application.Support.Commands.AddSupportMessage;
using Marketplace.Application.Support.Commands.AssignSupportTicket;
using Marketplace.Application.Support.Commands.CreateSupportTicket;
using Marketplace.Application.Support.Commands.EscalateSupportTicket;
using Marketplace.Application.Support.Commands.UpdateTicketStatus;
using Marketplace.Application.Support.Options;
using Marketplace.Application.Support.Policies;
using Marketplace.Application.Support.Services;
using Marketplace.Domain.Common.ValueObjects;
using Marketplace.Domain.Support.Entities;
using Marketplace.Domain.Support.Enums;
using Marketplace.Domain.Support.Repositories;
using Marketplace.Tests.Common.Fakes;
using Microsoft.Extensions.Options;
using Moq;

namespace Marketplace.Tests;

[Trait("Suite", "Support")]
public sealed class ApplicationSupportHandlersTests
{
    private const string CustomerId = "33333333-3333-3333-3333-333333333333";
    private const string StaffId = "99999999-9999-9999-9999-999999999999";

    private readonly SupportOptions _options = new() { Enabled = true, HelpdeskSyncEnabled = true };
    private readonly Mock<ISupportTicketRepository> _tickets = new();
    private readonly Mock<ISupportTicketMessageRepository> _messages = new();
    private readonly Mock<ISupportTicketAssignmentRepository> _assignments = new();
    private readonly Mock<ISupportTicketEventRepository> _events = new();
    private readonly Mock<ISupportExternalLinkRepository> _links = new();
    private readonly Mock<IOutboxWriter> _outbox = new();

    public ApplicationSupportHandlersTests()
    {
        _tickets.Setup(x => x.AddAsync(It.IsAny<SupportTicket>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((SupportTicket ticket, CancellationToken _) => ticket);
        _messages.Setup(x => x.AddAsync(It.IsAny<SupportTicketMessage>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((SupportTicketMessage message, CancellationToken _) => message);
    }

    [Fact]
    public async Task Create_Opens_Ticket_And_Queues_Helpdesk_Sync()
    {
        var result = await CreateHandler().Handle(CreateCommand(), CancellationToken.None);

        Assert.True(result.IsSuccess, result.Error);
        Assert.Equal((short)SupportTicketStatus.Open, result.Value!.Status);
        Assert.StartsWith("SUP-", result.Value.TicketNumber);
        VerifyEvent(SupportTicketEventType.Created);
        VerifyOutbox("SupportTicketCreated");
        _links.Verify(x => x.UpsertAsync(It.IsAny<SupportExternalLink>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Create_Rejects_When_Rate_Limit_Is_Reached()
    {
        _tickets.Setup(x => x.CountRecentByUserAsync(CustomerId, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(_options.CreateRateLimitPerWindow);

        var result = await CreateHandler().Handle(CreateCommand(), CancellationToken.None);

        Assert.True(result.IsFailure);
        _tickets.Verify(x => x.AddAsync(It.IsAny<SupportTicket>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateStatus_Resolves_Ticket_For_Staff()
    {
        var ticket = GivenTicket();

        var result = await UpdateHandler().Handle(
            new UpdateTicketStatusCommand(StaffId, 1, (short)SupportTicketStatus.Resolved, "done", true), CancellationToken.None);

        Assert.True(result.IsSuccess, result.Error);
        Assert.Equal(SupportTicketStatus.Resolved, ticket.Status);
        Assert.NotNull(ticket.ResolvedAt);
        VerifyEvent(SupportTicketEventType.StatusChanged);
        VerifyOutbox("SupportTicketStatusChanged");
    }

    [Theory]
    [InlineData(SupportTicketStatus.Open, false)]
    [InlineData(SupportTicketStatus.Closed, true)]
    public async Task UpdateStatus_Rejects_Customer_And_Closed_Ticket(SupportTicketStatus current, bool isStaff)
    {
        var ticket = GivenTicket(current);

        var result = await UpdateHandler().Handle(
            new UpdateTicketStatusCommand(CustomerId, 1, (short)SupportTicketStatus.Resolved, "done", isStaff), CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.Equal(current, ticket.Status);
        VerifyNotSaved();
    }

    [Fact]
    public async Task Assign_Moves_Open_Ticket_To_Assigned()
    {
        var ticket = GivenTicket();
        var handler = new AssignSupportTicketCommandHandler(
            _tickets.Object, _assignments.Object, _events.Object, Access(), Publisher(), Options.Create(_options));

        var result = await handler.Handle(new AssignSupportTicketCommand(StaffId, 1, StaffId, "mine"), CancellationToken.None);

        Assert.True(result.IsSuccess, result.Error);
        Assert.Equal(SupportTicketStatus.Assigned, ticket.Status);
        Assert.Equal(StaffId, ticket.AssignedToId);
        _assignments.Verify(x => x.AppendAsync(It.IsAny<SupportTicketAssignment>(), It.IsAny<CancellationToken>()), Times.Once);
        VerifyEvent(SupportTicketEventType.Assigned);
    }

    [Theory]
    [InlineData(SupportTicketStatus.Open, true)]
    [InlineData(SupportTicketStatus.Closed, false)]
    public async Task Escalate_Works_Only_For_Active_Ticket(SupportTicketStatus current, bool expected)
    {
        var ticket = GivenTicket(current);
        var handler = new EscalateSupportTicketCommandHandler(
            _tickets.Object, _events.Object, new SupportEscalationPolicy(Options.Create(_options)), Publisher(), Options.Create(_options));

        var result = await handler.Handle(new EscalateSupportTicketCommand(StaffId, 1, "urgent"), CancellationToken.None);

        Assert.Equal(expected, result.IsSuccess);
        Assert.Equal(expected ? SupportTicketStatus.Escalated : current, ticket.Status);
    }

    [Fact]
    public async Task AddMessage_Saves_Owner_Message()
    {
        var ticket = GivenTicket();

        var result = await MessageHandler().Handle(
            new AddSupportMessageCommand(CustomerId, 1, "Any news?", false, false), CancellationToken.None);

        Assert.True(result.IsSuccess, result.Error);
        Assert.Equal("Any news?", result.Value!.Message);
        Assert.Equal("Any news?", ticket.Message);
        VerifyEvent(SupportTicketEventType.MessageAdded);
        VerifyOutbox("SupportTicketMessageAdded");
    }

    [Theory]
    [InlineData("11111111-1111-1111-1111-111111111111", false)]
    [InlineData(CustomerId, true)]
    public async Task AddMessage_Rejects_Stranger_And_Internal_Note_From_Customer(string actorId, bool isInternal)
    {
        GivenTicket();

        var result = await MessageHandler().Handle(
            new AddSupportMessageCommand(actorId, 1, "Hello", isInternal, false), CancellationToken.None);

        Assert.True(result.IsFailure);
        VerifyNotSaved();
        _messages.Verify(x => x.AddAsync(It.IsAny<SupportTicketMessage>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private static CreateSupportTicketCommand CreateCommand() =>
        new(CustomerId, "Order is late", "Where is my order?", (short)SupportTicketPriority.Normal, 5, null, null);

    private SupportTicket GivenTicket(SupportTicketStatus status = SupportTicketStatus.Open)
    {
        var now = DateTime.UtcNow;
        var ticket = SupportTicket.Reconstitute(
            SupportTicketId.From(1), "SUP-TEST", CustomerId, null, null, "subject", "message", status,
            SupportTicketPriority.Normal, null, null, now, null, null, null, now.AddHours(24), now, now, false, null);
        _tickets.Setup(x => x.GetByIdAsync(It.IsAny<SupportTicketId>(), It.IsAny<CancellationToken>())).ReturnsAsync(ticket);
        return ticket;
    }

    private SupportTicketAccessPolicy Access() => new(_tickets.Object);

    private SupportHelpdeskOutboxPublisher Publisher() => new(_outbox.Object, Options.Create(_options));

    private CreateSupportTicketCommandHandler CreateHandler() => new(
        _tickets.Object, _events.Object, _links.Object, new SupportAntiAbusePolicy(_tickets.Object, Options.Create(_options)),
        new SupportEscalationPolicy(Options.Create(_options)), Publisher(), Options.Create(_options));

    private UpdateTicketStatusCommandHandler UpdateHandler() => new(
        _tickets.Object, _events.Object, Access(), new SupportTicketStatePolicy(), Publisher(),
        new NoopAppNotificationScheduler(), Options.Create(_options));

    private AddSupportMessageCommandHandler MessageHandler() => new(
        _tickets.Object, _messages.Object, _events.Object, Access(), Publisher(), Options.Create(_options));

    private void VerifyEvent(SupportTicketEventType type) =>
        _events.Verify(x => x.AppendAsync(It.Is<SupportTicketEvent>(e => e.EventType == type), It.IsAny<CancellationToken>()), Times.Once);

    private void VerifyOutbox(string eventType) =>
        _outbox.Verify(x => x.AppendAsync("SupportTicket", It.IsAny<string>(), eventType, It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);

    private void VerifyNotSaved() =>
        _tickets.Verify(x => x.UpdateAsync(It.IsAny<SupportTicket>(), It.IsAny<CancellationToken>()), Times.Never);
}
