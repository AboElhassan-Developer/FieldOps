# Deployment

> Deployment plan. The hosting provider is selected at the first deployment (Sprint 3).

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

## Operations

| Concern | Approach |
|---|---|
| Logging | Serilog to the console: readable text in Development, one JSON object per event elsewhere (read by the host's log viewer). Each request is logged once with status, duration, trace id, user and tenant; the trace id matches the `traceId` returned in error responses. Bodies, tokens and passwords are never logged. |
| Health | `/health/live` (process running) and `/health/ready` (database reachable), plus a free uptime monitor |
| Backups | Provider backups where available, plus periodic database export |
| Caching | In-memory in production; Redis in local development |

## Free-tier trade-offs

- The app may sleep when idle; the first request after idle time is slower (cold start).
- Limited CPU, memory and database size — sufficient for a demo, not for production load.
- Provider terms can change; the host-agnostic setup keeps migration cheap.
