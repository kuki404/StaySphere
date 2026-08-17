# 0003. Never store card data — a simulated gateway behind IPaymentGateway

Date: 2026-08-17

## Status

Accepted

## Context

A hotel PMS has to take payment, and the honest options are: integrate a real processor (Stripe,
Adyen) in test mode, or simulate one. A real integration needs an API key and network access,
which breaks every other project's "clone it, `docker compose up`, works offline, no account
needed" promise — and it pulls this portfolio project into PCI-DSS scope for no real benefit, since
the point of this project is the booking/inventory/staffing domain, not payments-processor
integration.

## Decision

We will never store primary account numbers, CVVs, or expiry dates, in any form, anywhere in the
system — not even encrypted. Payment is handled through an `IPaymentGateway` abstraction with a
`SimulatedPaymentGateway` implementation: it accepts a payment request, returns a provider
reference, a masked `Last4`, and a `Brand`, and produces deterministic outcomes (success, decline,
timeout) keyed off specific test card numbers, so every payment code path — including failure paths
— is testable without any network dependency. The interface is deliberately provider-shaped
(reference id, idempotency key in, status out) so a real Stripe/Adyen adapter could be dropped in
behind the same contract without touching any calling code, even though building that adapter is
out of scope here.

## Consequences

**Easier:** the project stays fully offline and account-free, matching BookIt/TaskFlow/ShopSphere's
"clone and run" promise; there is no PCI-DSS scope to reason about, document, or get wrong; decline
and timeout paths — usually the hardest payment code to test against a real sandbox — are
deterministic and instant.

**Harder:** this project cannot demonstrate a genuine third-party payment integration (webhook
verification, real 3DS flow, provider-side idempotency semantics) — only the shape our own system
presents to one. That trade is deliberate: those are integration details of one specific vendor's
API, not evidence of the architectural skill this portfolio is demonstrating.
