# Architecture Decision Records

Each record captures a significant decision, its context, and its consequences.
Status values: **Accepted**, **Superseded**, **Deprecated**.

---

## ADR-001: Target .NET 10 (LTS)

**Status:** Accepted

**Context:** .NET 8 and .NET 9 reached end of support in November 2026. .NET 10 is the current Long-Term Support release (supported until November 2028).

**Decision:** Build on .NET 10 and ASP.NET Core 10.

**Consequences:** Long support window and current language/runtime features. Requires the .NET 10 SDK on all development machines and CI.

---

## ADR-002: Modular monolith architecture

**Status:** Accepted

**Context:** The product has several business areas (identity, customers, operations, billing) but a single team and a single deployment target. Microservices would add network, deployment and data-consistency complexity without a matching benefit.

**Decision:** One deployable application split into modules (one project per module), sharing one database with a schema per module. Modules interact only through contracts and domain events.

**Alternatives considered:**
- *Layered Clean Architecture (4 projects):* simpler at first, but business areas tend to blur over time.
- *Microservices:* rejected — no scaling or team-autonomy requirement justifies the operational cost.

**Consequences:** Clear boundaries and an easy path to extract a module later if ever required. Boundaries must be enforced with architecture tests.

---

## ADR-003: Shared-database multi-tenancy with `TenantId`

**Status:** Accepted

**Context:** Many small tenants with identical schema; low operating cost is required.

**Decision:** All tenants share one database. Tenant-owned entities carry a `TenantId`, and EF Core global query filters restrict queries to the current tenant.

**Alternatives considered:**
- *Database per tenant:* strongest isolation, but higher cost and complex migrations.
- *Schema per tenant:* middle ground, still complex to migrate and manage.

**Consequences:** Cheapest and simplest to operate. Data leakage is the main risk, mitigated by global filters, tenant resolution from the authenticated token, and dedicated isolation tests.

---

## ADR-004: SQL Server with Entity Framework Core

**Status:** Accepted

**Decision:** SQL Server as the database; EF Core as the primary data-access technology. Raw SQL or a micro-ORM may be used for reporting queries where EF Core is not a good fit.

**Consequences:** Strong tooling and wide industry use. Hosting options are narrower than for PostgreSQL, which is acceptable.

---

## ADR-005: ASP.NET Core Identity with JWT access tokens and refresh tokens

**Status:** Accepted

**Decision:** ASP.NET Core Identity for user management; short-lived JWT access tokens; refresh tokens stored server-side and delivered to the browser in an HttpOnly, Secure cookie.

**Alternatives considered:** External identity providers (Keycloak, Microsoft Entra ID) — production-grade, but add an extra service to host and operate, and tenant-scoped users and roles are fully covered by the built-in Identity system.

**Consequences:** No additional infrastructure and full control over authentication flows; refresh-token rotation and revocation must be implemented and tested.

---

## ADR-006: No MediatR or AutoMapper

**Status:** Accepted

**Context:** Both libraries moved to commercial licensing in 2025. The project must remain free of paid dependencies.

**Decision:** Use plain command/query handler classes resolved through dependency injection, and explicit mapping code.

**Consequences:** No licensing cost, explicit and debuggable code; slightly more boilerplate.

---

## ADR-007: Controllers for the HTTP API

**Status:** Accepted

**Decision:** Use controller-based endpoints.

**Alternatives considered:** Minimal APIs — lighter, but controllers remain the most common style in existing codebases.

**Consequences:** Familiar structure, built-in conventions for filters and model binding.

---

## ADR-008: Supporting libraries

**Status:** Accepted

| Concern | Choice |
|---|---|
| Validation | FluentValidation |
| Logging | Serilog |
| API documentation | Microsoft.AspNetCore.OpenApi + Scalar |
| Testing | xUnit, Testcontainers |

All are free and open source.

---

## ADR-009: Monorepo

**Status:** Accepted

**Decision:** Backend, frontend, documentation and CI workflows live in a single repository.

**Consequences:** One place to review the whole product; API and UI changes can ship in one pull request. CI uses path filters so backend and frontend jobs run only when relevant files change.

---

## ADR-010: Serve the Angular app from the API host (same origin)

**Status:** Accepted

**Context:** Refresh tokens are stored in cookies. Hosting the frontend and API on different domains requires cross-site cookies and CORS, which browsers increasingly restrict, and a custom domain to work around.

**Decision:** The Angular build output is served as static files by the ASP.NET Core application. UI and API share one origin.

**Consequences:** No CORS configuration, first-party cookies, a single deployment, and no paid domain required. Frontend and backend are deployed together.

---

## ADR-011: Zero-cost infrastructure

**Status:** Accepted

**Decision:** Only free tools and services are used. Production hosting uses a free .NET hosting plan with SQL Server; the final provider is chosen at the first deployment. The application stays host-agnostic: configuration through environment variables and a Dockerfile available.

**Consequences:** Free tiers have resource limits and may sleep when idle (cold starts). Redis is used locally; production caching is in-memory unless a free option is adopted.

---

## ADR-012: Internationalization (Arabic / English) from the start

**Status:** Accepted

**Context:** The target market is Arabic-speaking. Retrofitting i18n and RTL later would require changes to every screen.

**Decision:** The UI supports Arabic and English with runtime switching and RTL layout. The API returns stable error codes and localized messages. Business data is stored as entered and not translated in the MVP.

**Consequences:** Every UI string goes through translation files; styles use logical CSS properties.

---

## ADR-013: API versioning from the first endpoint

**Status:** Accepted

**Decision:** All endpoints are versioned in the URL (`/api/v1/...`).

**Consequences:** Breaking changes can be introduced as a new version without affecting existing clients. The prefix is defined once (`ApiRoutes.V1`); a versioning library will be added only when a second version is introduced, since the only client today is the web application released together with the API.

---

## ADR-014: Time-ordered GUIDs (version 7) as primary keys

**Status:** Accepted

**Context:** Sequential integers expose record counts and are easy to guess in URLs. Random GUIDs (version 4) fragment SQL Server clustered indexes and slow down inserts.

**Decision:** Primary keys are GUID version 7 values generated by the application (`Guid.CreateVersion7()`). Human-readable, per-tenant sequential numbers are stored separately where users need them (work orders, invoices).

**Consequences:** Non-guessable identifiers with insert performance close to integers; ids are known before saving, which simplifies domain events and related inserts. Keys are larger (16 bytes) than integers.

---

## ADR-015: No foreign keys across module boundaries

**Status:** Accepted

**Context:** Modules share one database but must stay independent so that a module can be changed, or extracted later, without touching others.

**Decision:** Inside a module, relationships use regular foreign keys. Across modules, entities store only the referenced Id, with no navigation properties and no database foreign key; the referencing module validates the reference through the other module's public contract.

**Consequences:** Clear module boundaries and independent schemas. Referential integrity across modules is enforced by application code; the risk is low because referenced business records are deactivated, never deleted.

---

## ADR-016: Results for expected errors, exceptions for unexpected ones

**Status:** Accepted

**Context:** Business operations fail for expected reasons (duplicate email, record not found, rule violated). Throwing exceptions for these hides failure paths from method signatures and makes normal control flow expensive and harder to follow.

**Decision:** Operations that can fail for a business reason return a `Result` carrying an `Error` with a stable code, a message and a kind (validation, not found, conflict). Controllers map errors to ProblemDetails with the matching status code. Exceptions are reserved for unexpected failures and are returned as a generic `500` without internal details.

**Alternatives considered:** Domain exceptions mapped by a global handler — less code at call sites, but failures are invisible in signatures. Third-party result libraries — not needed for a type this small.

**Consequences:** Failure paths are explicit and testable; every error response has the same shape and a stable `code` that clients can rely on and translate.

---

## ADR-017: Endpoints require authentication by default

**Status:** Accepted

**Context:** Every business endpoint must be protected. Relying on each controller to declare `[Authorize]` means a single forgotten attribute exposes data.

**Decision:** A fallback authorization policy requires an authenticated user for every request. Public endpoints (registration, sign-in, health checks, development API documentation) opt out explicitly with `AllowAnonymous`. Unknown routes also return `401` to anonymous callers, which avoids revealing which routes exist.

**Consequences:** A missing attribute fails closed, not open, and is caught by tests. Every new public endpoint is a visible, reviewable decision. The default and fallback policies also require that a temporary password has been replaced; role checks therefore use named policies that include the same requirement, since `[Authorize(Roles = ...)]` does not apply the default policy.

---

## ADR-018: Free Windows hosting for the public demo, with self-registration disabled

**Status:** Accepted

**Context:** The demo must run at zero cost (ADR-011) on .NET 10 with SQL Server. Free options without a payment card are scarce: cloud platforms require a card at sign-up, container hosts offer no free SQL Server, and several ASP.NET hosts offer only time-limited trials. The free plan chosen permits testing and evaluation but not commercial use, production workloads or production processing of personal data, and has no backups or service guarantees.

**Decision:** Host the demo on MonsterASP.NET's free plan (Windows Server and IIS, SQL Server 2025, `runasp.net` subdomain). Run it as an evaluation environment: self-registration is disabled by configuration (`Registration:Enabled = false`, the endpoint then responds 404) and visitors use a seeded demo company with fictitious data. Keep a Dockerfile, built in CI, so the application can move to a container host without changes.

**Alternatives considered:** Open self-registration on the free plan — would collect real visitors' personal data against the plan's terms, with no backups or data processing agreement. Time-limited trials — the demo would disappear after 60 days. Paid hosting — conflicts with ADR-011.

**Consequences:** No real user data is stored on the demo. Shared demo accounts are published only together with an automatic demo data reset, because any visitor of a shared account could otherwise change its password or deactivate its users. The demo can be suspended or deleted by the provider without notice; data is recreated from documented steps, and the database is exported manually. Registration remains fully implemented and tested, and enabling it is a configuration change.

---

## ADR-019: API message language from the request, translated when the response is written

**Status:** Accepted

**Context:** ADR-012 requires localized API messages. Some errors occur before a user is known (sign-in, registration), and the language a user prefers can change between sessions. Error codes are stable, but one code can carry several messages (`validation_failed`, `user_not_found` for the signed-in user and for a team member), so a code alone cannot select the text.

**Decision:** The message language comes from the `Accept-Language` header only (English when absent or unsupported). Only the UI culture follows the request; the formatting culture stays English. Business errors keep their English message; ProblemDetails titles, details and field errors are translated in one place when the response is written, using `.resx` resources keyed by the English text, one per module plus one shared. Messages that contain values are built in the request language where they are created: FluentValidation's built-in messages (with translated field names) and the ASP.NET Core Identity password errors. A test checks that every business error of every module has an Arabic translation.

**Alternatives considered:** The language from a token claim — unavailable for anonymous requests and stale until the token is refreshed. Translation by error code — codes are not unique to a message. Translation only in the frontend — other API clients would receive English, and parameterized validation messages are hard to rebuild on the client.

**Consequences:** Services and logs stay language-neutral, and a missing translation falls back to English instead of failing. Changing an English text requires changing its resource key; the coverage test catches this for business errors. Errors from malformed JSON stay in English, since they indicate a client defect rather than a user mistake.

---

## ADR-020: Customer search on normalized names and phone digits

**Status:** Accepted

**Context:** Dispatchers search for a caller while on the phone (US-11). Arabic names are spelled inconsistently (أحمد / احمد, فاطمة / فاطمه, with or without diacritics), and phone numbers are typed with spaces, dashes, a leading zero or a country code. A plain `LIKE` on the stored text misses these customers, which leads to duplicates.

**Decision:** Store a normalized copy of the name (`SearchName`) and normalize the search term with the same function; store phone numbers as digits with an optional leading `+`; match the term's digits, without leading zeros and with at least four digits, anywhere in either phone number. Names starting with the term are listed first.

**Alternatives considered:** SQL Server full-text search — does not unify these Arabic spellings and adds catalog maintenance on the host. An accent-insensitive collation — ignores diacritics but not hamza forms or taa marbuta. Parsing numbers into E.164 with a phone number library — needs each company's country, which is not recorded yet.

**Consequences:** Search is predictable and tested in plain .NET code. Phone matching scans a tenant's customers instead of seeking an index; a reversed-number column or full-text search can be added if volumes grow. A number stored without its country code is not found by a term that includes it.

---

## ADR-021: Optimistic concurrency with a row version

**Status:** Accepted

**Context:** Several office users edit the same records (customers now, work orders later). Without a check, the last save silently overwrites changes made in between (lost update).

**Decision:** Entities edited by more than one person carry a SQL Server `rowversion`. Responses include it as `version` (Base64); updates must send the version they started from, and a mismatch returns `409 concurrency_conflict` without saving. State changes without a payload (deactivate, reactivate) need no version and also report a conflict if the row changed during the request.

**Alternatives considered:** Last write wins — loses data silently. `ETag` / `If-Match` headers — standard, but less visible to API clients than a body field for the same check. Pessimistic locks — hold locks while a user is editing.

**Consequences:** Clients reload and reapply their change after a conflict. An update that changes nothing does not touch the row and therefore succeeds with any valid version.

---

## ADR-022: One default site per customer, enforced by the database

**Status:** Accepted

**Context:** Work orders pick the customer's default site (US-10). Two dispatchers can change the default of the same customer at the same time; checking in code alone would let both succeed and leave two defaults.

**Decision:** The domain keeps one default per customer, and a filtered unique index on `Sites (CustomerId) WHERE IsDefault = 1` rejects a second one. SQL Server checks the index after every statement, and EF Core orders updates by key, so moving the default is saved in two steps inside one transaction: the old default is cleared, then the new one is set. A violation of the index is returned as `409 concurrency_conflict`.

**Alternatives considered:** A `DefaultSiteId` column on the customer — one value by construction, but it needs a foreign key in each direction between the two tables and its own rules for inactive sites. Locking the customer row on every site change — correct, but serializes work the index already protects.

**Consequences:** The rule holds for any writer, including scripts. A request that loses the race gets a conflict and can retry; moving the default costs two statements instead of one.
