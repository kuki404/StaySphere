# 0002. Tenant is the hotel group; property is a scoped child, not a second tenant dimension

Date: 2026-08-17

## Status

Accepted

## Context

StaySphere serves hotel *groups*, not single independent hotels — a group the size of a small
chain shares one back office (accounting, corporate reporting) but operates several physically
distinct properties, each with its own staff, rooms, and inventory. We need isolation at two
levels: no group can see another group's data at all, and within a group, staff assigned to one
property should not act on another property's data by default.

TaskFlow (a sibling portfolio project) already solved single-level tenant isolation cleanly:
`TenantId` denormalized onto every tenant-scoped row, enforced by an EF Core global query filter,
resolved from exactly one place — the `tenant_id` claim on the validated JWT, never a header, query
string, or route value. The open question was whether "property" needed to be a second, independent
tenancy dimension (its own claim, its own filter) or something lighter.

## Decision

We will treat `Tenant` (the hotel group) as the only claim-based isolation boundary, exactly as
TaskFlow does. `Property` is a plain child entity of `Tenant` — itself carrying `TenantId` and
covered by the same global query filter — not a second tenant axis with its own JWT claim. Property
scoping for staff is handled as **resource-based authorization**, not tenancy: a `StaffAssignment`
row (`UserId`, `PropertyId`, `Role`) is checked against the specific property a request targets,
the same way TaskFlow's `ProjectRoleAuthorizationHandler` checks a `ProjectMember` row against a
specific project.

The distinction matters: tenancy answers "does this data exist for you at all" (empty/404 on
mismatch, never 403 — a 403 would confirm the resource exists); property scoping answers "are you
allowed to act on this specific thing you can see" (403 is correct here, because staff at other
properties in the same group legitimately know the property exists).

## Consequences

**Easier:** one claim, one query filter, one mental model — the same isolation primitive TaskFlow
already proved correct, rather than inventing a second one. Corporate-level roles (say, a group
Accountant who reports across every property) fall out naturally as a `StaffAssignment` with no
`PropertyId` restriction, or one row per property — no schema change needed either way.

**Harder:** every property-scoped endpoint must remember to add the resource-based check on top of
the tenant filter — the tenant filter alone does not stop a Receptionist at property 1 from acting
on property 2's reservation, since both properties belong to the same tenant and pass the same
query filter. This is the same trap `dotnet-auth`'s hardening guide calls out generally: endpoint
authorization is not ownership authorization.
