# Marketplace

[![backend-ci](https://github.com/meleudas/Marketplace/actions/workflows/backend-ci.yml/badge.svg?branch=main)](https://github.com/meleudas/Marketplace/actions/workflows/backend-ci.yml)
[![.NET 10](https://img.shields.io/badge/.NET-10-512BD4)](backend/README.md)
[![Next.js 16](https://img.shields.io/badge/Next.js-16-black)](frontend/README.md)

Full-stack B2C/B2B marketplace: buyers shop across many sellers, companies manage their products, stock and team, and administrators moderate the platform. The demo catalogue is a bookstore.

## Features

- **Catalogue:** search and filters on Elasticsearch with a database fallback, on-sale / new / popular lists, similar products and personal recommendations (ML.NET)
- **Checkout:** cart, coupons, orders split by seller, LiqPay payments, refunds and returns
- **Seller workspace:** products, warehouses and stock reservations, company members and roles
- **Admin:** companies, categories and product moderation
- **Accounts:** JWT with refresh tokens, Google sign-in, two-factor codes by email or Telegram
- **Communication:** order chats, support, reviews, email / Telegram / Web Push notifications

## Tech stack

| Part | Technologies |
| --- | --- |
| Backend | .NET 10, ASP.NET Core, EF Core, MediatR (CQRS), Hangfire |
| Frontend | Next.js 16, React 19, TypeScript, TanStack Query, Zustand, Tailwind CSS 4 |
| Data | PostgreSQL, Redis, Elasticsearch, ClickHouse, MinIO / S3 |
| Tests | xUnit, Testcontainers, NetArchTest, Playwright, Storybook |
| Operations | Docker Compose, GitHub Actions, OpenTelemetry, Prometheus, Grafana, Jaeger |

## Architecture

The backend follows Clean Architecture; dependencies point towards the domain, and architecture tests enforce it.

```text
backend/src/
  Marketplace.Domain/          entities and business rules
  Marketplace.Application/     commands, queries and ports
  Marketplace.Infrastructure/  database, search, payments, background jobs
  Marketplace.API/             HTTP API
frontend/src/
  app/                         routes: storefront, workspace, admin
  features/                    feature modules
  shared/                      API client and common UI
```

## Quick start

You need Docker with Compose 2.20 or newer.

```bash
git clone https://github.com/meleudas/Marketplace.git
cd Marketplace
cp backend/.env.example backend/.env
cp frontend/.env.example frontend/.env
```

Set `JWT__SECRETKEY` in `backend/.env` to any string of at least 32 characters, then start everything:

```bash
docker compose --profile frontend up -d --build
```

Once the API is up, you can load the demo data:

```bash
docker compose --profile tools run --rm db-seed
```

| Service | Address |
| --- | --- |
| Storefront | http://localhost:3000 |
| API (Swagger) | http://localhost:8080/swagger |
| MinIO console | http://localhost:9001 |

Payments, email, Google sign-in and Telegram need their own keys; see the [backend README](backend/README.md).

## Tests

```bash
dotnet test backend/tests/Marketplace.Tests.Unit
dotnet test backend/tests/Marketplace.Tests.Integration
dotnet test backend/tests/Marketplace.Tests.Integration.Containers   # needs Docker
dotnet test backend/tests/Marketplace.Tests.E2E                      # needs Docker
```

Frontend end-to-end tests are described in the [frontend README](frontend/README.md).

## Documentation

- [Backend setup and API](backend/README.md)
- [Architecture and request flow](backend/ARCHITECTURE_AND_REQUEST_FLOW.md)
- [Domain contexts](backend/src/Marketplace.API/Docs/DDD/README.md)
- [Observability, CI/CD and deployment](docs/platform-engineering/README.md)
