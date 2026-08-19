# StaySphere

> A multi-property hotel PMS — reservations, housekeeping, maintenance, staff scheduling, and
> payments, for a hotel group running more than one property.

A portfolio project (fourth of four, after [BookIt](https://github.com/kuki404/BookIt),
[TaskFlow](https://github.com/kuki404/TaskFlow), and
[ShopSphere](https://github.com/kuki404/ShopSphere)) demonstrating the problem none of the other
three needed to solve: selling from a **per-night inventory pool** under concurrency, where the
answer to "is a room available" must stay atomic across every night of a stay while multiple
guests race for the last one.

**Stack:** .NET 10 · ASP.NET Core Minimal API (vertical slices) · EF Core 10 + SQL Server 2025 ·
ASP.NET Core Identity + JWT · SignalR · HybridCache + Redis L2 · OpenTelemetry · Blazor Server +
MudBlazor · Docker Compose · xUnit v3 + Testcontainers. Official Microsoft packages throughout,
with two deliberate exceptions: MudBlazor (UI) and Mapster (DTO mapping).

## Run it

```bash
git clone https://github.com/kuki404/StaySphere.git && cd StaySphere
cp .env.example .env
docker compose up -d --build
```

Open **http://localhost:5235**, click **Log in** and pick any of the six demo buttons — one
account per staff role (Manager, Receptionist, Housekeeper, Maintenance, Accountant) at **Aurora
Hotels**, plus a Manager at **Meridian Stays**, so cross-tenant isolation is visible with no
typing. Runs fully offline: the `.env.example` placeholders are valid as-is, no cloud account or
API keys. A fresh clone always gets a fresh database (the SQL Server volume is created empty and
migrated + seeded on startup); `docker compose down -v` resets it.

## What it demonstrates

**Selling from a ledger, not checking for overlaps** — the flagship feature. Availability isn't
computed by checking whether a new date range overlaps existing bookings (BookIt's approach,
which only works for single-resource-at-a-time booking); it's a per-`(Property, RoomType, Date)`
ledger row with `Allotment` and `Sold` columns. The sale is one conditional set-based
`UPDATE ... WHERE Sold + @n <= Allotment`, run per night inside a transaction — if the affected
row count is less than the number of nights requested, the range wasn't fully available and the
whole transaction rolls back. No read-then-write gap for two concurrent guests to race through; a
real hotel's overselling buffer, out-of-order rooms, and rate plans are all just adjustments to the
same ledger. See [`docs/adr/0001`](docs/adr/0001-inventory-ledger-for-availability.md).

**Multi-tenancy that can't be bypassed** — every tenant-scoped table carries a denormalized
`TenantId` with an EF Core global query filter, resolved from exactly one place: the `tenant_id`
claim on the validated JWT — never a header, query string, or route value. A valid token for one
tenant gets an **empty result** for another tenant's data, never a `403` that would confirm it
exists. Property-level access goes one step further: a `StaffRole` claim isn't enough on its own
— every write is checked against a real `StaffAssignment` row for *that* property. See
[`docs/adr/0002`](docs/adr/0002-tenancy-model.md).

**Security — on by default, not bolted on:**

| Concern | Handling |
|---|---|
| Overselling / double-booking | The ledger's conditional `UPDATE` — `409` for the guest who loses the race, `Sold` never exceeds `Allotment` |
| Cross-tenant read | `tenant_id` claim → EF global query filter → empty result, never a `403` |
| Staff acting outside their property | Resource-based `IAuthorizationHandler` against real `StaffAssignment` rows, not a role claim |
| Double-charging on a retried payment | `Idempotency-Key` header + unique index — a replay returns the *original* stored result, never a second charge |
| Price tampering | The amount charged is always server-computed from the folio's own charges — the payment request has no amount field for a client to alter |
| Card data | Never stored — no PAN, no CVV, no expiry, ever. Provider reference + last-4 + brand only. See [`docs/adr/0003`](docs/adr/0003-no-card-data.md) |
| Brute-force login | Account locks for 15 min after 5 failed attempts (Identity lockout) |
| Stolen refresh token | Rotated on every use; reusing a rotated token revokes **every** session for that user |
| Endpoint added without an auth decision | `FallbackPolicy = RequireAuthenticatedUser()` — locked by default, `.AllowAnonymous()` is the explicit opt-out |
| Leaked internals | Every unhandled exception → RFC 9457 `ProblemDetails` with a `traceId`, never a stack trace |
| Forged/weak JWTs | Pinned to `HmacSha256`; refuses to start if `Jwt:Secret` is under 256 bits |

**Real-time that stays authorized** — one `[Authorize]`'d `HousekeepingHub`; `JoinPropertyAsync`
separately verifies the caller has a `StaffAssignment` for that property *before* adding them to
the SignalR group — a hub method is an endpoint too, joining a group is not itself authorization.
Every room-status change broadcasts to the property's group after a successful save; a housekeeper
marking a room clean on a phone shows up on the front desk's screen without a refresh.

**EF Core & performance:** `HybridCache` with Redis as an explicit L2 tier behind it (not L1-only,
unlike BookIt/TaskFlow/ShopSphere — a distributed L2 is what makes tag-based cache invalidation
correct across more than one Api replica); a hard-won lesson wiring that up: `HybridCache`'s
stampede-protection factory runs detached from the calling request's context, so a cached query
behind a tenant-scoped EF filter needs the tenant id captured *before* entering the cache, not read
from ambient state inside it. `ExecuteUpdateAsync`/`ExecuteDeleteAsync` for every set-based write;
SQL-side projection into DTOs everywhere; `DbUpdateConcurrencyException` caught on every
optimistic-concurrency write path and turned into a `409`, not an unhandled 500. **No repository
layer** — services talk to `DbContext` directly and project into DTOs.

**Observability** — OpenTelemetry traces, metrics, and structured logs (opt-in OTLP export via the
standard `OTEL_EXPORTER_OTLP_ENDPOINT` env var, so `docker compose up` stays fully offline with no
collector container required); custom spans around the two operations worth tracing individually
(the ledger write, payment capture); source-generated `LoggerMessage` on those same hot paths.
Live/ready health checks split correctly — liveness never touches the database.

**The night audit** — the classic PMS nightly job: posts each checked-in guest's room charge to
their folio, flags no-shows, rolls the property's business date forward. Idempotent per
`(Property, BusinessDate)` via a unique index — two overlapping runs (a retry, or two replicas'
sweeps racing) commit exactly once between them, proven with a real concurrent-request test.

## Architecture

```mermaid
flowchart LR
    Browser["Browser"] -- Blazor circuit --> Web["StaySphere.Web<br/>Blazor Server + MudBlazor"]
    Browser -- "SignalR (JWT)" --> Hub["HousekeepingHub<br/>/hubs/housekeeping"]
    Web -- "typed HttpClient (JWT)" --> Api["StaySphere.Api<br/>Minimal API vertical slices"]
    Api --> App["StaySphere.Application<br/>DTOs · Result&lt;T&gt; · contracts"]
    Api --> Infra["StaySphere.Infrastructure<br/>services · DbContext · Identity · cache · gateway"]
    Infra --> Domain["StaySphere.Domain<br/>entities · ledger · state machines"]
    Infra --> Db[("SQL Server 2025<br/>tenant filters · inventory ledger")]
    Infra --> Cache[("HybridCache<br/>L1 + Redis L2")]
    Infra --> Gateway[("Simulated payment gateway")]
    Hub -.->|"broadcast on write"| Infra
```

```
src/
  StaySphere.Domain/          Entities, ledger, state machines, Money VO — no framework dependency
  StaySphere.Application/     DTOs, Result<T>, contracts, projections — zero packages
  StaySphere.Infrastructure/  DbContext (tenant filters), migrations, services, Identity, JWT,
                               cache, interceptors, HousekeepingHub, night-audit background job
  StaySphere.Api/             Minimal API vertical slices (Features/), auth/rate-limit/OTel wiring
  StaySphere.Web/             Blazor Server + MudBlazor, full design system, one HubConnection
tests/
  StaySphere.UnitTests/        Domain state-machine and invariant tests
  StaySphere.IntegrationTests/ Tenant isolation, the inventory race, idempotency, RBAC, night audit
```

Api uses Minimal API vertical slices (`Features/<Name>/`, one operation per folder) rather than
the controllers the other three projects use — see
[`docs/adr/0004`](docs/adr/0004-minimal-apis-vertical-slices.md) for why this project made that
switch while keeping the same five-project solution shape.

## Tests

```bash
dotnet test
```

No prerequisites — `StaySphereWebApplicationFactory` starts its own disposable SQL Server 2025
container via Testcontainers and resets state between tests with Respawn, so there's no shared
database to seed or migrate first, and no secrets to configure. This is the one genuine
simplification over BookIt/TaskFlow/ShopSphere's test setup, which runs against a SQL Server
instance you start yourself.

Highlights: two concurrent bookings for the last room, one `201` and one `409`, `Sold` never
exceeds `Allotment`; a token for one tenant gets an empty result for another tenant's data; the
same `Idempotency-Key` posted twice produces exactly one payment; a booking that supplies a
tampered price is charged the real computed rate anyway; two overlapping night-audit runs commit
exactly once between them.

## Configuration

Two secrets, neither committed to git: `MSSQL_SA_PASSWORD` (local SQL Server SA account) and
`JWT_SECRET` (token signing key, 32+ chars). `docker compose` reads them from `.env` (gitignored,
copied from `.env.example`); running via `dotnet run` reads them from
[User Secrets](https://learn.microsoft.com/aspnet/core/security/app-secrets). Generate real ones
with `openssl rand -base64 24` / `48`. There's no external identity provider and no payment
provider account — the API signs and validates its own JWTs and the payment gateway is simulated,
so the whole stack works fully offline.

To run without Docker: start SQL Server and Redis (`docker compose up -d db redis`), set the two
secret values via `dotnet user-secrets --project src/StaySphere.Api`, then
`dotnet run --project src/StaySphere.Api` (:5101) and `src/StaySphere.Web` (:5235). CI for
GitHub Actions ([`.github/workflows/ci.yml`](.github/workflows/ci.yml)) and Azure DevOps
([`azure-pipelines.yml`](azure-pipelines.yml)) is included — both manual-trigger and, unlike the
other three projects' pipelines, entirely secret-free (see the comment at the top of each file).
