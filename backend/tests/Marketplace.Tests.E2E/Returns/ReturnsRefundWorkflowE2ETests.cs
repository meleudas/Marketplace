using System.Net;
using System.Net.Http.Json;
using Marketplace.API.Controllers;
using Marketplace.Application.Payments.Ports;
using Marketplace.Tests.Common.Fakes;
using Marketplace.Tests.Common.Seed;
using Marketplace.Tests.Fixtures;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Marketplace.Tests.Returns;

[Collection(nameof(MarketplaceSeededE2ECollection))]
[Trait("Suite", "Returns")]
[Trait("Layer", "E2E")]
public sealed class ReturnsRefundWorkflowE2ETests
{
    private readonly MarketplaceSeededE2EFixture _fixture;

    public ReturnsRefundWorkflowE2ETests(MarketplaceSeededE2EFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task Admin_Refund_Completes_Seeded_Return_Workflow()
    {
        var companyId = SeedTestConstants.HomeComfortCompanyId;
        var returnId = SeedTestConstants.ReturnRequestId;

        var buyer = await _fixture.LoginSeedUserAsync(SeedTestConstants.BuyerEmail);
        buyer.DefaultRequestHeaders.Add("Idempotency-Key", $"e2e-return-approve-{returnId}");

        var approve = await buyer.PostAsync($"/companies/{companyId}/returns/{returnId}/approve", null);
        Assert.Equal(HttpStatusCode.OK, approve.StatusCode);

        buyer.DefaultRequestHeaders.Remove("Idempotency-Key");
        buyer.DefaultRequestHeaders.Add("Idempotency-Key", $"e2e-return-received-{returnId}");
        var received = await buyer.PostAsync($"/companies/{companyId}/returns/{returnId}/received", null);
        Assert.Equal(HttpStatusCode.OK, received.StatusCode);

        // Refund calls the payment provider, so replace LiqPay with the shared fake.
        // The fixture disposes derived factories; disposing here would break Hangfire's static logger for later tests.
        var factory = _fixture.Factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddScoped<ILiqPayPort, FakeLiqPayPort>()));
        var admin = factory.CreateClient();
        admin.DefaultRequestHeaders.Authorization =
            (await _fixture.LoginSeedUserAsync(SeedTestConstants.AdminEmail)).DefaultRequestHeaders.Authorization;
        admin.DefaultRequestHeaders.Add("Idempotency-Key", $"e2e-return-refund-{returnId}");
        var refund = await admin.PostAsJsonAsync(
            $"/admin/returns/{returnId}/refund",
            new ProcessReturnRefundBody(349m),
            E2EJsonOptions.Default);
        Assert.Equal(HttpStatusCode.OK, refund.StatusCode);

        var body = await refund.Content.ReadAsStringAsync();
        Assert.Contains("Refunded", body, StringComparison.OrdinalIgnoreCase);
    }
}
