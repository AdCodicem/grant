# 4. A notification outbox inside the Access module

Date: 2026-12-09

## Status

Accepted

## Context

M02 tells people about requests, grants and policy changes, by email and by a
signed webhook ([M02, notifications](../milestones/M02.md#notifications-19)).
A notification must go out for every change that was saved, and for none that
was rolled back; the SMTP server or the webhook receiver may be down or slow,
and several replicas of the host may run at once. The changes announced (a
request's events, a stored policy) all belong to the Access module.
[docs/architecture.md](../architecture.md) asks for a record when a module
introduces messaging or an outbox.

## Decision

We will write each notification to an outbox in the `access` schema, in the
same transaction as the change it announces, and send it from a background
dispatcher in the same host:

- A `SaveChanges` interceptor adds a `notifications` row for each request event
  and each stored policy added, changed or removed, under the event's own
  identifier.
- The dispatcher expands a notification into `deliveries`: one webhook message
  and one email per recipient, the recipients read at that moment from the
  owners and the people directory.
- A replica leases a delivery for two minutes through its row version
  (PostgreSQL `xmin`), so replicas never send one twice at once; a failed
  attempt waits 30 seconds, then four times longer each time up to 4 hours,
  and is given up after `Notifications:MaxAttempts` attempts.
- Delivery is at least once: a webhook message keeps its `webhook-id` on every
  attempt so that receivers drop duplicates. Sent notifications are deleted
  after `Notifications:Retention`.

The outbox stays inside the module: nothing outside Access writes to it or
reads it.

## Consequences

- A change and its notification are saved or rolled back together; a slow or
  failing receiver never delays or fails a request.
- Receivers see a message more than once after a lost answer, and must drop
  duplicates by `webhook-id`.
- No broker to run: PostgreSQL holds the queue, at the cost of polling every
  `Notifications:DispatchInterval`.
- A change in another module that alters the policy in force (an environment
  reclassified, a database moved to another environment) does not reach the
  outbox. Announcing it needs cross-module messaging, a decision of its own
  (with the audit trail, M03).

## Rejected alternatives

- **Sending from the request**: a failure would lose the notification or fail
  the request, and a rolled-back change could still be announced.
- **A message broker**: one more service to deploy, secure and monitor for a
  few messages an hour, for one maintainer.
- **One outbox shared by every module**: cross-module messaging, which M02
  does not need; it belongs to the record that decides how modules publish
  events.
