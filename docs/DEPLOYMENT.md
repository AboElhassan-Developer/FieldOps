# Deployment

> The public demo runs on MonsterASP.NET's free plan as an evaluation environment (see [ADR-018](DECISIONS.md#adr-018-free-windows-hosting-for-the-public-demo-with-self-registration-disabled)).

## Constraints

- **Zero cost:** only free tools, services and hosting plans.
- **Host-agnostic:** configuration through environment variables; a Dockerfile is maintained so the app can move between hosts.

## Target topology

```
GitHub repository
  └─ GitHub Actions
       ├─ Pull requests: build + tests
       └─ main branch: build → publish → deploy
                                │
                                ▼
                 Free .NET hosting (single app)
                 ├─ ASP.NET Core API  (/api/v1)
                 ├─ Angular static files (same origin)
                 └─ SQL Server database
```

A single deployment serves both the UI and the API, so no custom domain or CORS configuration is required. The host's default subdomain and managed HTTPS are used.

## Demo environment

| Item | Value |
|---|---|
| Host | MonsterASP.NET free plan: Windows Server and IIS, SQL Server 2025, 256 MB RAM, 1 GB database |
| Address | `*.runasp.net` subdomain; HTTPS is enabled on request through a support ticket |
| Self-registration | Disabled (`Registration:Enabled = false`); visitors use the seeded demo company |
| Data | Fictitious demo data only; never real personal data |
| Backups | None on the free plan; export the database manually before risky changes |

The API uses Workstation garbage collection to keep memory use low on the small plan.

## Configuration

All settings come from environment variables on the host (double underscore = section separator). Secrets are never committed.

| Variable | Value |
|---|---|
| `ASPNETCORE_ENVIRONMENT` | `Production` (the default when not set) |
| `ConnectionStrings__FieldOps` | SQL Server connection string of the hosted database |
| `Jwt__SigningKey` | Random value of at least 32 characters, unique to the environment |
| `Registration__Enabled` | `false` on the public demo |
| `ForwardedHeaders__*` | Only if the host runs the app behind a reverse proxy that hides the client address (see below) |

The application refuses to start if the JWT settings are missing or the signing key is too short.

ASP.NET Core logs warnings that Data Protection keys are not persisted. The API does not protect data with these keys (no authentication cookies or antiforgery tokens; refresh tokens are stored as hashes), so the warnings are harmless.

## Container image

`backend/Dockerfile` builds a chiseled, non-root image (including time zone and culture data used for validation). CI builds it on every change; it is not published.

```bash
docker build -t fieldops-api backend
docker run -p 8080:8080 -e ConnectionStrings__FieldOps="..." -e Jwt__SigningKey="..." fieldops-api
```

## Environments

| Environment | Where | Secrets |
|---|---|---|
| Development | Developer machine | .NET User Secrets (outside the repository) |
| CI | GitHub Actions; database via Testcontainers | GitHub Actions secrets |
| Production | Free hosting provider | Host environment variables |

**Rule:** no connection strings, keys or passwords are ever committed.

## Reverse proxy

Hosts usually run the app behind a reverse proxy, so the client address arrives in `X-Forwarded-For`. Forwarded headers are ignored unless enabled, and then trusted only from the configured proxies; otherwise clients could fake their address and bypass per-IP rate limits.

```json
"ForwardedHeaders": {
  "Enabled": true,
  "KnownProxies": [ "<proxy IP>" ],
  "KnownNetworks": [ "<proxy network in CIDR notation>" ]
}
```

In production these values are set as environment variables, e.g. `ForwardedHeaders__Enabled=true` and `ForwardedHeaders__KnownNetworks__0=10.0.0.0/8`. HTTPS is enforced with HSTS outside Development.

## Database migrations

Migrations are applied as a separate, explicit deployment step — never automatically at application startup in production.

Generate an idempotent script (safe to run more than once; it applies only missing migrations) from the `backend/` folder, then review it and run it against the hosted database with SQL Server Management Studio or the host's SQL tool. The script separates batches with `GO`, which SSMS understands.

```bash
dotnet ef migrations script --idempotent   --project src/Modules/Identity/FieldOps.Modules.Identity   --startup-project src/FieldOps.Api   --context IdentityModuleDbContext   --output identity-migrations.sql
```

Generating the script needs the application's configuration to build the host; placeholder values are enough, because no database is contacted. Each module DbContext has its own script.

SQL Server compiles each batch before running it, and the script puts each migration in one batch. Custom SQL in a migration (`migrationBuilder.Sql`) that uses a column or table created earlier in the same migration must therefore be wrapped in `EXEC(N'...')`. Integration tests run each module's idempotent script batch by batch on an empty database, twice, so such mistakes fail CI; each new module DbContext gets the same test.

## Operations

| Concern | Approach |
|---|---|
| Logging | Serilog to the console: readable text in Development, one JSON object per event elsewhere (read by the host's log viewer). Each request is logged once with status, duration, trace id, user and tenant; the trace id matches the `traceId` returned in error responses. Bodies, tokens and passwords are never logged. |
| Health | `/health/live` (process running) and `/health/ready` (database reachable), plus a free uptime monitor |
| Backups | Provider backups where available, plus periodic database export |
| Caching | In-memory in production; Redis in local development |

## Free-tier trade-offs

- The provider may suspend, change or delete free accounts without notice, including after inactivity; the demo is rebuilt from these steps.

- The app may sleep when idle; the first request after idle time is slower (cold start).
- Limited CPU, memory and database size — sufficient for a demo, not for production load.
- Provider terms can change; the host-agnostic setup keeps migration cheap.
