# 5. Module outboxes and an in-process relay for cross-module events

Date: 2026-12-10

## Status

Accepted

## Context

M03 records every decision and action taken through Grant in an append-only
audit trail owned by the Audit module
([M03, design](../milestones/M03.md#design)). The actions happen in other
modules (Inventory, Access, Identity), each with its own `DbContext` and
PostgreSQL schema ([ADR 2](0002-modular-monolith-with-a-backend-for-frontend.md)).
An action saved without its record, or a record kept for an action rolled
back, breaks the evidence every framework requires
([compliance](../research/compliance.md)); issue #20 asked how to keep them
consistent.

The M02 review found a second need of the same kind: reclassifying an
environment or moving a database (Inventory) changes the approval policy in
force (Access), yet nobody hears of it, because Access's notification outbox
only sees Access's own changes (#94,
[ADR 4](0004-notification-outbox-inside-the-access-module.md)).

The constraints: one deployable host, possibly several replicas; one
maintainer, so no extra service to run; no query across two schemas; a slow
or failing consumer must never fail or delay the action.

## Decision

We will publish cross-module events through an outbox in each publishing
module's own schema, written in the transaction of the change, and deliver
them from a relay inside the host to the modules that subscribe to them:

- **Events are contracts.** An integration event is a record in the
  publishing module's `Contracts` project (`EnvironmentReclassified`,
  `DatabaseMoved`, ...), deriving from `IntegrationEvent` in
  `Grant.SharedKernel`: its identifier (a version 7 UUID), when it happened,
  its actor (a user, or Grant itself), its action name, and what it concerns.
- **Written with the change.** A module's aggregates raise events; a shared
  `SaveChanges` interceptor adds one `outbox` row per event to the module's
  schema, in the same transaction. No handler writes an event by hand, so no
  change can forget its own.
- **Relayed in process.** A background relay per module reads its outbox in
  order and hands each event to every subscriber registered in the container
  for its type or one of its base types (`IIntegrationEventSubscriber<T>`; a
  subscriber to `IntegrationEvent` hears them all), then marks the row
  relayed. One replica at a time relays a module's outbox: a run holds a
  PostgreSQL advisory lock for its transaction, and a replica that cannot take
  it skips its run. A failure retries the row with the backoff of ADR 4 (30
  seconds, four times longer each time, up to 4 hours) and holds the rows
  behind it, so that order is kept; a row is never given up, so a stuck
  subscriber shows in the readiness health check instead of losing events.
  Relayed rows are deleted after `Outbox:Retention`.
- **At least once, idempotent subscribers.** A subscriber may see an event
  twice (a replica stopped after delivering, before marking). Each one
  deduplicates by the event's identifier: the audit trail by a unique key on
  it, Access through a `processed_events` table written in the transaction of
  its own reaction.
- **Order per module.** Events of one module reach a subscriber in the order
  they were written to the outbox; nothing orders events of two modules, and
  no subscriber relies on it.
- **Access's notification outbox stays.** It remains Access's internal queue
  of emails and webhooks (ADR 4); Access's notifications for Inventory's
  events are written there by its subscriber, in the transaction that records
  the event as processed.

What an action records without changing state (a read, a sign-out, a refused
call) has no transaction to share: the host appends it to the audit trail
directly, through a contract of `Grant.Audit.Contracts`, before the response
is sent ([M03, what is recorded](../milestones/M03.md#what-is-recorded)).

## Consequences

- A change and its event are saved or rolled back together; the audit trail
  and Access receive every committed event, and only those.
- The audit trail lags the action by the relay's polling interval
  (`Outbox:RelayInterval`, one second by default); a read straight after an
  action may not show its record yet.
- Every subscriber must be idempotent; a test per subscriber delivers the same
  event twice.
- Each module that publishes gets an `outbox` table and a migration; the
  shared code (entity, interceptor, relay) lives in `Grant.SharedKernel`,
  which stays free of any module.
- Modules remain separable: a module's events could later leave through a
  broker without changing the publishers.
- Two queues coexist in Access (its notification outbox and its
  `processed_events`), each with one purpose.

## Rejected alternatives

- **One transaction across schemas**: Audit's table written on the
  publishing module's connection. Simple, but every module then writes
  another module's table, which the module rules forbid, and the audit trail
  could never move to its own database.
- **A message broker** (RabbitMQ, NATS): one more service to deploy, secure
  and monitor for a few events a second at most, for one maintainer; the
  outbox would still be needed to publish atomically.
- **One outbox shared by every module**: a table in no module's schema, or in
  one module's, written by all; it breaks schema ownership for no gain over
  one table per module.
- **Mediator notifications published after `SaveChanges`**: in process and
  simple, but a crash between the commit and the publication loses the event.
  The relay does not dispatch through Mediator either: its source generator
  sees only the host's handlers, and a subscriber to every event needs
  dispatch by base type.
- **Leasing each row through its row version**, as the notification
  dispatcher does: replicas would relay different rows at once, and a
  module's events could reach a subscriber out of order.
