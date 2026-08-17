# 0001. Model room availability as a per-night inventory ledger, not a per-booking overlap check

Date: 2026-08-17

## Status

Accepted

## Context

BookIt's booking system (a sibling portfolio project) answers "is *this* resource free at *this*
time" — a single-row overlap check between a new booking and existing ones on the same resource. A
hotel PMS has to answer a different question: "do we have *any* room of a given type free for
*every* night of a stay", where the answer must be atomic across N separate nights while multiple
guests race for the last unit of inventory.

An overlap check does not generalize to this. Each room type on each night has an independent
capacity (`Allotment`), which changes over time (maintenance takes rooms out of order, management
deliberately oversells by a buffer). Modelling reservations as ranges that must not overlap other
ranges cannot express "we have 3 rooms of this type and 2 are already sold on this night" without
scanning and counting every overlapping reservation on every request — expensive, and still racy
without an explicit lock.

## Decision

We will model availability as an explicit per-night inventory ledger: one row per
`(PropertyId, RoomTypeId, Date)` carrying `Allotment` (capacity for that night) and `Sold` (rooms
committed). A booking is a single conditional `UPDATE` across the affected date range —
`Sold = Sold + n WHERE Sold + n <= Allotment` — inside a transaction. If the affected row count is
less than the number of nights requested, the range was not fully available, and the whole
transaction rolls back. This is a set-based write the database itself arbitrates; there is no
read-then-write gap for two concurrent requests to race through.

`ReservationNight` rows carry a `PriceSnapshot` locked at booking time, so a later rate change never
rewrites a historical bill — the same lesson ShopSphere's checkout learned for product prices.

## Consequences

**Easier:** availability queries are a single indexed range scan over the ledger, not a join against
every existing reservation; overbooking buffers and out-of-order rooms are just adjustments to
`Allotment`, not special-cased logic; the concurrency guarantee is enforced by the database itself
(`CHECK (Sold >= 0 AND Sold <= Allotment)`), not by application discipline alone.

**Harder:** the ledger must be kept in sync whenever `Allotment` changes for reasons other than a
sale — a maintenance ticket taking a room out of order, or a manager adjusting the overbooking
buffer, both have to write to the same table a booking does. Cancellation must return inventory in
the same transaction it removes, guarded against double-cancel under-counting `Sold`. A very long
stay (many nights) means more rows touched per booking than a single overlap check would touch —
acceptable for a hotel's realistic stay lengths, but not free.
