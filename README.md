# FieldOps

[![Backend CI](https://github.com/AboElhassan-Developer/FieldOps/actions/workflows/backend-ci.yml/badge.svg)](https://github.com/AboElhassan-Developer/FieldOps/actions/workflows/backend-ci.yml)

**Multi-tenant field service management platform** for maintenance and service companies — built with ASP.NET Core and Angular.

> 🚧 **Status:** In active development. The backend is being built first; the Angular frontend follows.
>
> 🌐 **Live API:** [fieldops-app.runasp.net](https://fieldops-app.runasp.net/health/ready) (health check). The user interface and public demo accounts come with the frontend; see [Deployment](docs/DEPLOYMENT.md).

---

## What is FieldOps?

FieldOps lets service companies (HVAC, plumbing, electrical, appliance repair, …) run their daily operations on one shared platform, while each company's data stays fully isolated.

**Core workflow**

```
Customer request → Work order → Schedule & assign technician
  → Technician updates status (en route → in progress → completed)
  → Invoice → Payment
```

**Main users**

| Role | Responsibilities |
|---|---|
| Platform Admin | Manages tenant companies on the platform |
| Tenant Admin | Manages the company: users, roles, services, settings |
| Dispatcher | Creates work orders, schedules and assigns technicians |
| Technician | Views assigned jobs, updates status, records parts and notes |

## MVP scope

- Tenant registration and isolation (shared database, tenant-scoped data)
- Users, roles and authentication (JWT + refresh tokens)
- Customers and service sites
- Service catalog
- Work orders with status workflow and history
- Scheduling and technician assignment with double-booking prevention
- Real-time notifications for technicians
- Invoices and manual payment recording
- Basic dashboard
- Arabic / English UI with RTL support

See [docs/ROADMAP.md](docs/ROADMAP.md) for planned phases and postponed features.

## Tech stack

| Area | Technology |
|---|---|
| Backend | .NET 10, ASP.NET Core Web API |
| Data | SQL Server, Entity Framework Core |
| Architecture | Modular Monolith |
| Auth | ASP.NET Core Identity, JWT, refresh tokens |
| Validation & logging | FluentValidation, Serilog |
| API docs | OpenAPI + Scalar |
| Real-time | SignalR |
| Testing | xUnit, Testcontainers |
| Frontend | Angular (planned) |
| DevOps | Docker, GitHub Actions |

## Documentation

- [Roadmap](docs/ROADMAP.md)
- [MVP user stories](docs/USER_STORIES.md)
- [Architecture](docs/ARCHITECTURE.md)
- [Architecture decisions](docs/DECISIONS.md)
- [Deployment](docs/DEPLOYMENT.md)

## Getting started

### Prerequisites

- .NET 10 SDK
- SQL Server 2022 or later (any edition, including Developer)
- Docker (required by the integration tests)

### Run the backend locally

All commands run from the `backend/` folder.

```bash
# 1. Restore the local .NET tools (dotnet-ef)
dotnet tool restore

# 2. Store secrets outside the repository (user secrets): the database connection string
#    and the access token signing key (a random value of at least 32 characters)
dotnet user-secrets set "ConnectionStrings:FieldOps" "Server=<your-server>;Database=FieldOps;Trusted_Connection=True;TrustServerCertificate=True" --project src/FieldOps.Api
dotnet user-secrets set "Jwt:SigningKey" "<random-value-of-at-least-32-characters>" --project src/FieldOps.Api

# 3. Create or update the database schema (each module has its own migrations)
dotnet ef database update --project src/Modules/Identity/FieldOps.Modules.Identity --startup-project src/FieldOps.Api --context IdentityModuleDbContext
dotnet ef database update --project src/Modules/Customers/FieldOps.Modules.Customers --startup-project src/FieldOps.Api --context CustomersModuleDbContext
dotnet ef database update --project src/Modules/Operations/FieldOps.Modules.Operations --startup-project src/FieldOps.Api --context OperationsModuleDbContext

# 4. Run the API
dotnet run --project src/FieldOps.Api
```

Health endpoints: `/health/live` (process is running) and `/health/ready` (database reachable).

In the Development environment, interactive API documentation is available at `/scalar`. Sign in with `POST /api/v1/auth/login` and use the returned access token with the **Bearer** authentication option.

### Run the tests

```bash
dotnet test --solution FieldOps.slnx
```

Integration tests start a disposable SQL Server container through Testcontainers; Docker must be running.

### Run in a container

```bash
docker build -t fieldops-api backend
docker run -p 8080:8080 -e ConnectionStrings__FieldOps="<connection string>" -e Jwt__SigningKey="<random value of at least 32 characters>" fieldops-api
```

See [docs/DEPLOYMENT.md](docs/DEPLOYMENT.md) for configuration and the hosted demo.

---

© 2026 Abo Elhassan Mamdoh. All rights reserved.
