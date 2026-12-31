# Architecture

> This document describes the target architecture. Details are refined as each sprint is implemented.

## Overview

FieldOps is a **modular monolith**: one deployable ASP.NET Core application, internally split into modules with explicit boundaries.

```
                ┌──────────────────────────────────────────┐
  Browser ────► │  FieldOps.Api (host)                     │
  (Angular,     │   ├─ serves Angular static files         │
   same origin) │   ├─ /api/v1/...  REST endpoints         │
                │   └─ /hubs/...    SignalR                │
                │                                          │
                │  Modules                                 │
                │   ├─ Identity    tenants, users, roles   │
                │   ├─ Customers   customers, sites        │
                │   ├─ Operations  services, work orders,  │
                │   │              scheduling              │
                │   └─ Billing     invoices, payments      │
                │                                          │
                │  SharedKernel   base types, results,     │
                │                 domain event abstractions│
                └───────────────────┬──────────────────────┘
                                    │
                             SQL Server (one database,
                             one schema per module)
```

## Solution layout

```
backend/
├── global.json                  SDK version and test runner
├── Directory.Build.props        Shared build settings (net10.0, nullable, warnings as errors)
├── Directory.Packages.props     Central package versions
├── FieldOps.slnx
├── src/
│   ├── FieldOps.Api/            Host: startup, middleware, composition of modules
│   ├── FieldOps.SharedKernel/   Building blocks shared by all modules
│   └── Modules/
│       ├── Identity/
│       │   ├── FieldOps.Modules.Identity/            Implementation
│       │   └── FieldOps.Modules.Identity.Contracts/  Public surface for other modules
│       ├── Customers/   (same structure)
│       ├── Operations/  (same structure)
│       └── Billing/     (same structure)
└── tests/
    ├── FieldOps.ArchitectureTests/
    ├── FieldOps.UnitTests/          (planned)
    └── FieldOps.IntegrationTests/
frontend/   (Angular, planned)
```

Each module implementation is a single project organized internally by folders (Domain, Application, Infrastructure, Controllers).
A module references only its own contracts and the shared kernel; to use another module it references that module's `.Contracts` project, never its implementation. Architecture tests fail the build if this rule is broken.

## Key principles

- **Module boundaries:** modules communicate through public contracts and domain events only; architecture tests enforce this.
- **Multi-tenancy:** shared database; every tenant-owned row has a `TenantId`; EF Core global query filters scope all queries to the current tenant resolved from the authenticated user (see [Tenant isolation and auditing](#tenant-isolation-and-auditing)).
- **Extensibility:** postponed features (inventory, branches, payment providers, notification channels) are added as new modules or implementations without rewriting existing ones.
- **API:** RESTful, versioned from the start (`/api/v1`), errors returned as RFC 9457 ProblemDetails with stable error codes. List endpoints are paged (`?page=1&pageSize=20`, at most 100) and return `items`, `page`, `pageSize` and `totalCount`.
- **Authorization:** every endpoint requires a signed-in user whose temporary password, if any, has been replaced; public endpoints opt out explicitly. Role checks use named policies (e.g. `IdentityPolicies.TenantAdmin`), never `[Authorize(Roles = ...)]`, because a roles-only attribute replaces the default policy instead of adding to it; an architecture test enforces this.
- **Sessions:** access tokens are short-lived (15 minutes) and stateless, and carry their sign-in session id (`sid`) so a password change can end every other session. Deactivating a user or resetting their password ends their sessions immediately, but an access token already issued stays valid until it expires; role changes apply from the next token refresh.
- **Localization:** UI text and API error messages support Arabic and English; business data is stored as entered. The API picks the message language from the `Accept-Language` header (`ar` or `en`, English otherwise; the response states it in `Content-Language`); the frontend sends the language it displays, which is the user's saved preference after sign-in. Only messages follow the request; numbers and dates are always formatted the same way. Error titles, details and field errors are translated when the response is written, from English-keyed `.resx` resources owned by each module; the error `code` never changes, and business errors stay in English in the logs (see ADR-019).
- **Time:** all timestamps stored in UTC (`DateTimeOffset`).

## Tenant isolation and auditing

Shared building blocks in `FieldOps.SharedKernel/Persistence` apply to every module's DbContext:

| Mechanism | Behaviour |
|---|---|
| `ITenantOwned` + `ApplyTenantQueryFilters` | A named query filter (`Tenant`) limits every query, including `ExecuteUpdate`/`ExecuteDelete`, to the current tenant. Without a current tenant no rows match. |
| `TenantSaveChangesInterceptor` | Assigns the current tenant to new rows; rejects adding rows for another tenant, changing a row's tenant, or changing another tenant's rows. |
| `IAuditable` + `AuditSaveChangesInterceptor` | Records `CreatedAt`/`CreatedBy` on insert and `ModifiedAt`/`ModifiedBy` on update (UTC); creation details cannot be changed. |
| `ITenantContext` | Supplies the current tenant. For requests it comes from the signed-in user; work without a user (e.g. background jobs) can provide a tenant explicitly. |

Rules for module code:

- Tenant-owned entities implement `ITenantOwned`, and the module DbContext implements `ITenantScopedDbContext` and calls `ApplyTenantQueryFilters` at the end of `OnModelCreating`. An architecture test fails if any entity with a `TenantId` has no tenant filter, unless it is listed as an exemption with a reason.
- Disable the filter only by name and only where cross-tenant access is intended (platform administration): `IgnoreQueryFilters([TenantQueryFilters.Name])`.
- Change audited entities through `SaveChanges`. Bulk `ExecuteUpdate`/`ExecuteDelete` stay tenant-filtered but bypass auditing, so they must set audit columns themselves.
- Identity tables are not filtered automatically: sign-in looks up users across tenants by email. Queries that list a tenant's users filter by tenant explicitly and have isolation tests.

See [DECISIONS.md](DECISIONS.md) for the reasoning behind each choice.
