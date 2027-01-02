# Deployment

> The demo runs on MonsterASP.NET's free plan as an evaluation environment (see [ADR-018](DECISIONS.md#adr-018-free-windows-hosting-for-the-public-demo-with-self-registration-disabled)): **https://fieldops-app.runasp.net** (API only until the frontend is deployed).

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
| Address | `fieldops-app.runasp.net`; HTTPS with a Let's Encrypt certificate (enabled and renewed from the control panel) and the host's HTTP-to-HTTPS redirect |
| Hosting model | IIS in-process, 32-bit application pool, framework-dependent deployment |
| Self-registration | Disabled (`Registration:Enabled = false`); the demo company was created by enabling registration briefly |
| Demo accounts | Kept private for now: any visitor of a shared account could change its password or deactivate users. Public demo accounts are added together with an automatic demo data reset. |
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

## Deploying the demo

Prerequisites: Web Deploy on the developer machine (installed with Visual Studio), and in the host's control panel the site with Web Deploy enabled and the SQL Server database created.

1. **Settings:** in *Scripting → Environment variables* set the variables listed under [Configuration](#configuration). They belong to the application pool, so deployments never overwrite them. Restart the application after changing them.
2. **Database:** generate the idempotent migration script of each module (see [Database migrations](#database-migrations)) and run each with the host's *Import SQL* tool, which uses sqlcmd. Check that every import reports no errors.
3. **Publish profile:** download the Web Deploy publish profile from the control panel and keep it **outside the repository**; it contains the deployment password.
4. **Deploy:** from the repository root, optionally with `-WhatIf` first to see what would change:

   ```powershell
   ./scripts/deploy-webdeploy.ps1 -ProfilePath "<path to the .publishSettings file>"
   ```

   The script builds a Release version and synchronizes it with Web Deploy: files are compared by content, the app is taken offline during the copy, and files not in the build are removed.
5. **Verify:** `/health/live` and `/health/ready` return `Healthy`, `POST /api/v1/auth/register` returns 404, and `/scalar` is not available.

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

On the demo host forwarded headers stay disabled: the app runs in-process in IIS, and the free plan offers no access logs to confirm whether another proxy sits in front of it. Disabled fails safe — at worst clients behind one proxy share a rate limit — whereas trusting the header wrongly would let clients bypass it.

## Database migrations

Migrations are applied as a separate, explicit deployment step — never automatically at application startup in production.

Generate an idempotent script (safe to run more than once; it applies only missing migrations) from the `backend/` folder, then review it and run it against the hosted database with SQL Server Management Studio or the host's SQL tool. The script separates batches with `GO`, which SSMS understands.

```bash
dotnet ef migrations script --idempotent   --project src/Modules/Identity/FieldOps.Modules.Identity   --startup-project src/FieldOps.Api   --context IdentityModuleDbContext   --output identity-migrations.sql
dotnet ef migrations script --idempotent   --project src/Modules/Customers/FieldOps.Modules.Customers   --startup-project src/FieldOps.Api   --context CustomersModuleDbContext   --output customers-migrations.sql
dotnet ef migrations script --idempotent   --project src/Modules/Operations/FieldOps.Modules.Operations   --startup-project src/FieldOps.Api   --context OperationsModuleDbContext   --output operations-migrations.sql
```

Generating a script needs the application's configuration to build the host; placeholder values are enough, because no database is contacted. Each module DbContext has its own script and keeps its migration history in its own schema (`[identity].[__EFMigrationsHistory]`, `[customers].[__EFMigrationsHistory]`, `[operations].[__EFMigrationsHistory]`), so the scripts are independent and can run in any order. Run every module's script on each deployment; scripts with nothing to apply change nothing.

SQL Server compiles each batch before running it, and the script puts each migration in one batch. Custom SQL in a migration (`migrationBuilder.Sql`) that uses a column or table created earlier in the same migration must therefore be wrapped in `EXEC(N'...')`. Integration tests find every module DbContext and run its idempotent script batch by batch on an empty database, twice, so such mistakes fail CI.

## Operations

| Concern | Approach |
|---|---|
| Logging | Serilog to the console: readable text in Development, one JSON object per event elsewhere (read by the host's log viewer). Each request is logged once with status, duration, trace id, user and tenant; the trace id matches the `traceId` returned in error responses. Bodies, tokens and passwords are never logged. |
| Health | `/health/live` (process running) and `/health/ready` (database reachable), plus a free uptime monitor |
| Backups | Provider backups where available, plus periodic database export |
| Caching | In-memory in production; Redis in local development |

## Free-tier trade-offs

- The provider may suspend, change or delete free accounts without notice, including after inactivity; the demo is rebuilt from these steps.
- The app may sleep when idle; the first request after idle time is slower (cold start, about 3 seconds after a deployment).
- Limited CPU, memory and database size — sufficient for a demo, not for production load.
- Provider terms can change; the host-agnostic setup keeps migration cheap.
