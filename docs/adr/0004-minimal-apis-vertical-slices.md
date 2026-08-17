# 0004. Api project uses Minimal APIs and vertical slices, not MVC controllers

Date: 2026-08-17

## Status

Accepted

## Context

BookIt, TaskFlow, and ShopSphere all use MVC controllers (`[ApiController]` classes in
`Api/Controllers/`) with all DI/pipeline wiring inline in a single flat `Program.cs`. That is a
reasonable, working pattern, and this project keeps their five-project layering
(`Domain`/`Application`/`Infrastructure`/`Api`/`Web`) for portfolio consistency. But the current
house standard for new .NET backend work (see the project's `dotnet-api-feature` and
`dotnet-architecture` guidance) is Minimal APIs with a vertical-slice folder structure — one
operation per folder, `TypedResults` with explicit `.Produces<T>()` metadata, no generic
repository/unit-of-work layer. A fourth project that simply re-runs the controller pattern a fourth
time would not demonstrate that this standard has actually been adopted.

## Decision

`StaySphere.Api` uses Minimal APIs exclusively — no `Controllers/` folder, no `[ApiController]`
classes. Endpoints are organized under `Features/<Area>/<Operation>/`, each operation getting its
own `XxxEndpoint.cs` (+ a `XxxDtos.cs` where the operation has request/response shapes not already
covered by an `Application` DTO), wired into the pipeline through a `MapXxx()` extension per
feature area, called once from `Program.cs`. `Extensions/Add*.cs` replaces the sibling projects'
inline `Program.cs` wiring: one file per concern (auth, caching, rate limiting, observability,
health checks) — `Program.cs` itself is reduced to a sequence of `builder.AddXxx()` /
`app.UseXxx()` calls, not the implementation of any of them.

`Application`/`Infrastructure`/`Domain` keep the pattern already proven across the other three
projects unchanged: `DbContext` is the repository and unit of work, services are DI-registered
interfaces implemented in `Infrastructure`, and DTOs project straight from EF Core queries.

## Consequences

**Easier:** endpoint files stay small and locatable — finding "the check-in endpoint" means opening
`Features/Reservations/CheckIn/CheckInEndpoint.cs`, not scrolling a `ReservationsController` with
every reservation operation in one class; `Program.cs` reads as a table of contents of what the app
does, not 200+ lines of inline configuration; adding a feature never means growing an existing
controller.

**Harder:** cross-cutting concerns that a controller base class would centralize (shared model
binding, a common `[Authorize]` attribute pattern) have to be expressed as route-group
`.RequireAuthorization()`/`.AddEndpointFilter()` calls instead — slightly more boilerplate per
group, in exchange for no implicit inheritance to trace through. This is also the one place this
project's file layout genuinely diverges from its three siblings, so a reader moving between all
four repos has to hold two Api-layer patterns in mind rather than one.
