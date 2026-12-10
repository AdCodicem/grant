# Reference

Exact descriptions of what Grant exposes.

## HTTP API

The API lives under `/api`, one group per module (`/api/inventory`, ...). Every
endpoint needs a signed-in session; state-changing calls also need the
`X-CSRF: 1` header. Errors are [RFC 9457](https://www.rfc-editor.org/rfc/rfc9457)
problem details.

In development, the host serves the OpenAPI document at `/openapi/v1.json` and
an interactive reference at `/scalar`.

| Method | Route | Permission | Does |
| --- | --- | --- | --- |
| `PUT` | `/api/inventory/environments/{name}` | `grant-inventory-admin` role | Defines an environment and its kind, or changes its kind |
| `GET` | `/api/inventory/environments` | signed in | Lists environments and their kind, by slug |
| `POST` | `/api/inventory/databases` | `grant-inventory-admin` role | Registers a database in a defined environment |
| `GET` | `/api/inventory/databases` | signed in | Lists databases, by name; `?environment=` and `?kind=` filter, `?status=retired` lists the retired ones (administrators) |
| `GET` | `/api/inventory/databases/{id}` | signed in | Reads one database |
| `PUT` | `/api/inventory/databases/{id}` | `grant-inventory-admin` role | Changes a database's attributes, all but its engine |
| `PUT` | `/api/inventory/databases/{id}/owners` | `grant-inventory-admin` role | Replaces a database's owners |
| `PUT` | `/api/inventory/databases/{id}/profiles` | `grant-inventory-admin` role | Replaces the access profiles a database offers |
| `POST` | `/api/inventory/databases/{id}/retire` | `grant-inventory-admin` role | Retires a database |
| `POST` | `/api/inventory/databases/{id}/connection-check` | `grant-inventory-admin` role | Checks Grant's connection to the database's server |
| `GET` | `/api/access/policies` | signed in | Lists the approval policy of each environment kind |
| `PUT` | `/api/access/policies/{kind}` | `grant-inventory-admin` role | Changes an environment kind's approval policy |
| `GET` | `/api/access/databases/{id}/policy` | signed in | Reads the approval policy that decides a database's requests |
| `PUT` | `/api/access/databases/{id}/policy` | owner of the database, or `grant-inventory-admin` role | Gives a database its own approval policy, or replaces it |
| `DELETE` | `/api/access/databases/{id}/policy` | owner of the database, or `grant-inventory-admin` role | Removes a database's own policy: it follows its kind's again |
| `POST` | `/api/access/requests` | signed in | Asks for access to a database |
| `GET` | `/api/access/requests` | signed in | Lists the caller's own requests and grants, newest first |
| `GET` | `/api/access/requests/{id}` | requester, owner of the database, or `grant-inventory-admin` role | Reads a request and its history |
| `POST` | `/api/access/requests/{id}/approve` | owner of the database, not the requester | Approves a pending request (`{ "comment": "..." }`, optional) |
| `POST` | `/api/access/requests/{id}/refuse` | owner of the database, not the requester | Refuses a pending request (`{ "comment": "..." }`, required) |
| `POST` | `/api/access/requests/{id}/cancel` | requester | Cancels a pending request |
| `POST` | `/api/access/requests/{id}/relinquish` | requester | Gives a scheduled or active grant up |
| `POST` | `/api/access/requests/{id}/revoke` | owner of the database, or `grant-inventory-admin` role | Revokes a scheduled or active grant (`{ "reason": "..." }`, required) |
| `GET` | `/api/access/approvals` | signed in | Lists the pending requests the caller may decide, oldest first |
| `GET` | `/api/audit/integrity` | `grant-auditor` or `grant-inventory-admin` role | Checks the audit trail's hash chain |
| `GET` | `/api/audit/records` | any signed-in user, within their scope | Lists audit records, newest first, filtered and paged |
| `GET` | `/api/audit/records/{sequence}` | any signed-in user, within their scope | Reads one audit record |
| `GET` | `/api/audit/records/export` | any signed-in user, within their scope | Exports audit records, oldest first, as JSON Lines or CSV |
| `GET` | `/api/access/databases/{id}/grants` | owner of the database, or `grant-inventory-admin` role | Lists a database's scheduled and active grants |
| `GET` | `/api/identity/people` | signed in | Finds people who signed in: `?search=` by name, email or subject, repeated `?subject=` by subject |

Enumerations travel as lowercase names:

| Field | Values |
| --- | --- |
| `engine` | `postgresql`, `sqlserver` |
| `kind`, `environmentKind` | `production`, `non-production` |
| `hosting` | `self-managed`, `amazon-rds`, `azure`, `cloud-sql` |
| `profiles` | `read`, `write`, `admin` |

An environment's slug is free (`production`, `staging-eu`); its kind is what
approval rules and policies key on. A database belongs to a defined
environment and takes its kind from it: reclassifying an environment
reclassifies its databases.

A database's owners are users, by their OpenID Connect subject (`sub`), and
groups, as the identity provider's groups claim names them:
`"owners": { "users": ["8b5e3d6a-..."], "groups": ["sales-dba"] }`. Registration
sets them (empty lists for none yet); at most 50 of each. Owners approve
requests for the database; a database without an owner cannot be requested.

A database offers access profiles, at least one: `"profiles": ["read", "write"]`.
Registration sets them; they come back in their order, each once. A request
names one of them. Each allows, inside the database's catalog only, everything
the one before it allows:

| Profile | Allows |
| --- | --- |
| `read` | Read every table and view |
| `write` | `read`, plus insert, update and delete rows |
| `admin` | `write`, plus create, alter and drop objects; no role, login or server setting |

A database is edited or retired, never deleted. A retired database is listed
apart, accepts no change (`409`) and no new request, and frees its endpoint: the
same host, port and catalog can be registered again. Inventory administrators
see every database; other users see the databases they could request, governed
and owned, and get a `404` for the others.

Reading a database, or listing databases or environments, gives each one a
`version`, an opaque string (`"version": "1234"`); reading one database also
answers it as a strong entity tag, `ETag: "1234"`. A change to something that
exists names the version it was made from in `If-Match: "1234"`: editing a
database, replacing its owners or its profiles, retiring it, and reclassifying
an environment. Defining a new environment names none; naming one for an
environment that does not exist answers `412`. A change without a version (or
with `*`, a weak tag or a list) answers `428` (Version required); a change from
a version someone else has changed since answers `412` (Version out of date)
and changes nothing: read the resource again, then retry. An invalid payload
still answers `400`, an unknown database `404` and a retired one `409`, whatever
the version. A change that succeeds answers the new version, in `version` and as
`ETag`:

| Change | Answers |
| --- | --- |
| Edit | `200` `{ "version" }` |
| Owners | `200` `{ "users", "groups", "version" }` |
| Profiles | `200` `{ "profiles", "version" }` |
| Retire | `200` `{ "retiredAt", "version" }` |
| Environment | `201` when defined, `200` when reclassified, `{ "name", "kind", "version" }` |

A database names the secret that holds Grant's privileged credential for its
server (`"connectionSecret": "sales-production"`, a lowercase slug, or `null`),
never the credential. Registration and edits carry the member explicitly. The
secret, in Grant's configuration, names the servers it may be used against;
Grant uses it for no other host and port, always over TLS, and on PostgreSQL
signs in with SCRAM only. The connection check answers `{ "outcome", "serverVersion", "checkedAt" }`, where
the outcome is one of:

| Outcome | Means |
| --- | --- |
| `succeeded` | Grant reached the server, signed in, opened the catalog and found a supported engine (PostgreSQL 15 or later, SQL Server 2017 or later, Azure SQL) |
| `secret-not-configured` | The database names no secret |
| `secret-missing` | Grant's configuration holds no credential under that name |
| `secret-not-allowed` | The secret does not name the database's host and port among its servers: Grant did not use it |
| `unreachable` | No server answered at the host and port in time, or TLS failed (the server refused it, or its certificate could not be validated) |
| `authentication-failed` | The server refused the credential |
| `catalog-unavailable` | The catalog does not exist, or the account may not open it |
| `unsupported-server` | Another engine or a version Grant does not support, or a PostgreSQL server that asked to sign in otherwise than with SCRAM |
| `failed` | Anything else; Grant's logs say more |

The server's own error never reaches the browser. A check is recorded whatever
ends it (see `inventory.database.connection-checked` below), so the audit trail
can also hold `cancelled`: the call was cancelled while the check ran, and
answered nothing.

## Approval policies

A policy decides how a request for a database is approved:
`{ "approvals": 1, "maxDuration": "08:00:00", "autoApproval": { "upTo": "read", "maxDuration": "1.00:00:00" } }`.

| Member | Means |
| --- | --- |
| `approvals` | How many distinct owners, none of them the requester, approve a request: `1` or `2` |
| `maxDuration` | The longest duration a request may ask for: whole minutes, from `00:15:00` to `90.00:00:00` |
| `autoApproval` | Up to which profile and for how long the policy approves a request alone, no longer than `maxDuration`; `null` for never (send the member explicitly) |

Each environment kind has a policy, Grant's default until an inventory
administrator changes it: `production` asks one approval for at most 8 hours
and never approves alone; `non-production` asks one approval for at most 7 days
and approves `read` for up to a day alone. A database follows its kind's policy
until an owner or an administrator gives it its own; removing that makes it
follow its kind again. A request is judged by the policy in force when it is
submitted. `GET /api/access/databases/{id}/policy` says which applies:
`"source": "environment-kind"` or `"database"`. Reclassifying an environment,
or moving a database to an environment of another kind, changes the policy in
force for the databases that follow their kind's, and is announced as a policy
change (`policy.changed`, below).

A stored policy carries a `version`, also sent as the `ETag` header. A change
or removal of a stored policy sends it back in `If-Match`: without it the answer
is `428`, with an outdated one `412`; read the policy again, then retry. A
default policy, or a database following its kind, has no version: send no
`If-Match` to store the first one.

## Requests and grants

A request names a database, a profile it offers, a duration within its
policy's longest, a reason, and optionally a start up to 30 days ahead:
`{ "databaseId": "...", "profile": "read", "duration": "04:00:00", "reason": "INC-4211", "start": null }`.
Without a start, the grant starts at approval; with one, it covers the window
from the start for the duration, or what remains of it when approved late. The
policy in force at submission judges it and stays with it (`policy`): when it
approves the request alone, the answer is already `approved`. A request from
someone who may change that policy, an owner of the database or an inventory
administrator, keeps it without its auto-approval (`policy.autoApproval` is
`null`): another owner decides it.

| `status` | Means |
| --- | --- |
| `pending` | Waiting for its approvals (`approvalsReceived` of `policy.approvals`) |
| `approved` | A grant: see `grant` |
| `refused` | An owner refused it, with a comment |
| `cancelled` | Its requester withdrew it |
| `lapsed` | No one decided it within 24 hours (configurable), or before the end of its scheduled window |

| `grant.state` | Means |
| --- | --- |
| `scheduled` | Approved; its window has not started |
| `active` | Inside its window, from `grant.start` to `grant.end` |
| `expired` | Past `grant.end` |
| `relinquished` | Its requester gave it up |
| `revoked` | An owner or an inventory administrator ended it, with a reason |

Lapses and expiries follow the clock: a request reads `lapsed` or `expired` the
moment its deadline passes, before the background sweep records it in its
`history`. `actions` lists what the caller may do now: `approve`, `refuse`,
`cancel`, `relinquish`, `revoke`.

An owner approves when a user the database names, or a member of a group it
names as their session says; never their own request, never twice, and with
two approvals two different owners decide. Inventory administrators approve only
the databases they own. A requester has at most one pending, scheduled or active
request per database (`409`). A request that no owner but the requester could
approve, even one the policy would approve alone, a database without an owner
and a retired database are refused (`409`); retiring a database ends no grant, but its pending requests are no
longer decided. A request that changed at the same time answers `409`: read it
again. A request's `version`, also its `ETag` when read alone, only says
whether it changed since it was read: its actions take no `If-Match`.

## Notifications

Each request, grant and policy event below is written to an outbox in the
same transaction as the change, then sent at least once by a background
dispatcher: by email to the people it concerns, and to the webhook endpoint
when one is configured.

| `type` | When | Email to |
| --- | --- | --- |
| `request.submitted` | A request waits for its approvals | The database's owners, by name and by group, but the requester |
| `request.approved` | Its last approval, or its policy alone, approved a request | The requester |
| `request.refused` | An owner refused a request | The requester |
| `request.cancelled` | The requester cancelled a request | No one |
| `request.lapsed` | No one decided a request in time | The requester |
| `grant.expired` | A grant reached its end | The requester |
| `grant.relinquished` | The requester gave a grant up | No one |
| `grant.revoked` | An owner or an administrator revoked a grant | The requester |
| `policy.changed` | A kind's policy changed, or a database's own was given, changed or removed; or the inventory changed the policy in force: an environment reclassified, or a database moved to an environment of another kind, for the databases without a policy of their own | The owners of the databases it applies to, and the people with an open request on them |

No one is emailed about what they did themselves. A group's members are the
people whose last sign-in or session refresh, in the past 30 days, carried it.
An approval that leaves a request waiting for another announces nothing.

A webhook message is a `POST` of `application/json` with three headers, as
[Standard Webhooks](https://www.standardwebhooks.com/) defines them:
`webhook-id` (the same on every attempt: drop the duplicates),
`webhook-timestamp` (Unix seconds of the attempt: refuse an old one) and
`webhook-signature` (`v1,` then the base64 HMAC-SHA256 of
`<webhook-id>.<webhook-timestamp>.<body>`, keyed with the bytes of the secret
after `whsec_`). Any 2xx answer accepts it; anything else, or no answer within
10 seconds, is retried after 30 seconds, then four times longer each time up to
4 hours, and given up after `Notifications:MaxAttempts` attempts. Redirects are
not followed. The body:

```json
{
  "type": "request.approved",
  "timestamp": "2026-11-30T09:00:00+00:00",
  "data": {
    "request": {
      "id": "...",
      "database": { "id": "...", "name": "Sales (production)", "environmentKind": "production" },
      "requester": { "subject": "bob", "name": "Bob Martin" },
      "profile": "write",
      "duration": "04:00:00",
      "reason": "Investigate INC-4211",
      "start": null,
      "grant": { "start": "2026-11-30T09:00:00+00:00", "end": "2026-11-30T13:00:00+00:00" },
      "url": "https://grant.example.com/requests/..."
    },
    "actor": { "subject": "carol", "name": "Carol Diaz" },
    "comment": "For INC-4211 only."
  }
}
```

`actor` is `null` when Grant did it (a policy's approval, a lapse, an expiry);
`comment` holds a decision's comment or a revocation's reason; `grant` is
`null` until approved; a `name` is `null` when Grant does not know it, and
`url` without `Notifications:BaseUrl`. A `policy.changed` message's `data` is
`{ "cause", "scope", "environmentKind", "environment", "database", "policy", "actor", "url" }`:

- `cause` is `policy` when a policy itself changed, `environment-reclassified`
  when an environment changed kind, or `database-moved` when a database without
  a policy of its own moved to an environment of another kind;
- `scope` is `environment-kind` when the databases concerned follow their
  kind's policy (a kind's policy, a reclassification, a move), or `database`
  for a database's own;
- `environmentKind` is the kind whose policy changed or is now followed;
- `environment` is `null` when a policy changed, else
  `{ "name", "previousName", "previousKind" }`: the environment reclassified,
  or the one the database moved to, the one it left (`null` for a
  reclassification), and the kind before;
- `database` is `null` for a kind's policy and a reclassification;
- `policy` is the policy set or now followed, or `null` when a database's own
  was removed and it follows its kind's again.

Access hears of a reclassification or a move from the inventory's events,
delivered at least once: it announces each once, and reads which databases
follow their kind's policy when it hears of it, within seconds.

## People

`GET /api/identity/people` answers `[{ "subject", "name", "email" }]` by name,
`name` and `email` `null` when the provider gave none. It knows only the people
who signed in, as of their last sign-in or session refresh. `?search=` (1 to 100
characters) matches a name or an email that contains the text, or a subject that
starts with it, case aside, and answers at most 20 people. `?subject=`, repeated
up to 100 times, resolves those subjects and leaves out the unknown ones. Both
together search among the subjects; neither answers `400`.

## Audit trail

Grant records each action in `audit.records`, a hash chain: record *n* holds
the hash of record *n - 1* (`previousHash`), and its own `hash` is the SHA-256,
in lowercase hexadecimal, of its canonical form. The canonical form is the JSON
object below, without `hash`, serialized after RFC 8785: no whitespace, members
sorted by name (UTF-16 code units), strings escaped only where JSON requires,
numbers as the shortest decimal of their value. Instants are UTC, to the
microsecond (`2026-12-10T09:30:00.123456Z`); a missing value is `null`.

```json
{
  "action": "access.request.approved",
  "actor": "alice",
  "category": "change",
  "clientAddress": null,
  "details": { "profile": "read" },
  "eventId": "01938a1e-7a00-7000-8000-000000000001",
  "occurredAt": "2026-12-10T09:30:00.000000Z",
  "outcome": "succeeded",
  "previousHash": "0000000000000000000000000000000000000000000000000000000000000000",
  "reason": "on call",
  "recordedAt": "2026-12-10T09:30:00.123456Z",
  "sequence": 1,
  "targets": [{ "id": "r-1", "type": "request" }],
  "traceId": null,
  "userAgent": null
}
```

The first record follows the genesis, 64 zeros. Records are numbered from 1
without a gap. The retention purge (`Audit:Retention`, 396 days unless set)
deletes the oldest records and keeps the last one deleted as the chain's
anchor: the next record follows its hash. The database itself refuses a purge
of the 90 days before the newest record, the shortest retention allowed, and
logs every purge in `audit.purges` (when, up to which record, how many, the
anchor's hash, the database role), a table nothing can change.

`GET /api/audit/integrity` answers `{ "intact", "checked", "anchorSequence",
"anchorHash", "lastSequence", "firstBrokenSequence" }`: whether every record,
from the anchor on, follows the previous one and carries its own hash, and
otherwise the first sequence number that breaks, a record altered or the gap a
removed one left. The database refuses every update and truncate of the
records, whatever the session, and every delete but the purge's.

A record's `clientAddress` is the address of the connection, or, for a call
through a reverse proxy the operator listed in `ForwardedHeaders` (see the
deployment guide), the client's address that proxy forwarded in
`X-Forwarded-For`; from any other sender the header is ignored.

At the `Reads` level (`Audit:Level`, the default), every `GET` of the API is
recorded once answered, as `<module>.api.read` in the `read` category, with
`details` `{ "method", "route", "path", "query", "status" }` and, for one
database or one request, its target. The audit trail's own reads are recorded
at every level. A read refused `401` or `403` is not recorded as a read but as
`security.call.refused`, at every level, so a refused call leaves one record
(or, from a client that is not signed in, counts in one: see Security below).
A read Grant cannot record is not served: it answers `503`. The
level in force is recorded as `audit.level.set` when the host starts and
whenever it changes.

### Reading and exporting

Auditors (`grant-auditor`) and inventory administrators read every record; a
database's owners read the records that name it among their targets; everyone
reads the records of their own actions. A record outside the reader's scope
answers `404`.

`GET /api/audit/records` takes `from` (inclusive) and `to` (exclusive), on
`occurredAt`, `actor`, `database` (an identifier), `action`, `category`,
`outcome`, `limit` (1 to 200, 50 unless set) and `before`, and answers
`{ "items", "nextCursor" }`, newest first: pass `nextCursor` as `before` for
the next page. Each item holds the record's fields as above, with `targets` as
`{ "type", "id" }` objects and `details` as an object, plus its `hash`.

`GET /api/audit/records/export` takes the same filters and `format`: `jsonl`
(the default) writes one record per line in its canonical form with its
`hash`, so a reader can recompute every hash offline; `csv` writes RFC 4180
with a header row, `targets` and `details` as JSON, and an apostrophe before
any field a spreadsheet would read as a formula. Both stream oldest first.

What an export lets a reader check depends on its filters:

- **An unfiltered export, or one filtered by period only** (`from`, `to`), read
  by someone who sees every record (an auditor or an inventory administrator),
  holds a contiguous run of the chain, and can be checked as a chain: each
  record's `hash` is the SHA-256 of its canonical form without `hash`, and each
  record's `previousHash` is the previous record's `hash`. The first record's
  `previousHash` is the hash of the record just before the run, or, for an
  export from the oldest record kept, the anchor's: the genesis (64 zeros), or
  the last record the retention purge deleted. No export states the anchor:
  read it from `GET /api/audit/integrity` (`anchorSequence`, `anchorHash`).
- **An export filtered by actor, database, action, category or outcome, or
  narrowed by the reader's scope** (an owner's databases, a user's own
  actions), has gaps: each record's own `hash` can be checked, record by
  record, but not the links between them.

### Recorded actions

Each action has a stable name, `<module>.<resource>.<verb>`, kept in the
record's `action`, with its category and its targets. Its `details` hold the
fields listed; no record holds a secret or a credential, only the name of the
secret that holds one. Grant's own actions (an approval by the policy, a lapse,
an expiry, a purge) have `grant` as their actor; a call without a session has
`anonymous`. Both subjects, and `system`, are reserved: the identity provider
cannot sign them in.

#### Inventory

| Action | Category | Targets | Details |
| --- | --- | --- | --- |
| `inventory.environment.defined` | `change` | environment | `name`, `kind` |
| `inventory.environment.reclassified` | `change` | environment | `name`, `previousKind`, `kind` |
| `inventory.database.registered` | `change` | database, environment | `databaseId`, `name`, `engine`, `environment`, `environmentKind`, `hosting`, `host`, `port`, `catalog`, `connectionSecret`, `ownerUsers`, `ownerGroups`, `profiles` |
| `inventory.database.edited` | `change` | database, environments | `databaseId`, `environment`, `previousEnvironment` when it moved, and each changed field among `name`, `hosting`, `host`, `port`, `catalog`, `connectionSecret` as `{ "previous", "current" }` |
| `inventory.database.moved` | `change` | database, both environments | `databaseId`, `previousEnvironment`, `previousKind`, `environment`, `kind` |
| `inventory.database.owners-changed` | `change` | database, environment | `databaseId`, `environment`, `previousOwnerUsers`, `previousOwnerGroups`, `ownerUsers`, `ownerGroups` |
| `inventory.database.profiles-changed` | `change` | database, environment | `databaseId`, `environment`, `previousProfiles`, `profiles` |
| `inventory.database.retired` | `change` | database, environment | `databaseId`, `name`, `environment` |
| `inventory.database.connection-checked` | `privileged` | database | `databaseId`, `engine`, `host`, `port`, `catalog`, `connectionSecret`, `result` (the check's outcome), `serverVersion`; `succeeded`, or `failed` for any other result |

A change that changes nothing (the same kind, the same owners) and a change
that is refused (`400`, `409`, `412`, `428`) record nothing; one refused `401`
or `403` is recorded as `security.call.refused`.

`inventory.database.connection-checked` records every use of Grant's
privileged credential, whatever ends it, once the check has started: its own
outcome; `cancelled` when the call is cancelled during the check (the client
went away, the host is stopping), with the call then answering nothing; or
`failed` when a checker throws an error it does not classify, with the call
answering `500`. The record is written once the check ends, detached from the
call's cancellation and within 30 seconds; if it cannot be written, the call
fails.

#### Access

Every request and grant action is in the `change` category, concerns the
request (`request`, its identifier) and its database (`database`), and holds
in its details the request as it stands after the action: `requestId`,
`databaseId`, `requester`, `profile`, `duration`, `requestedStart`,
`grantStart`, `grantEnd`, `approvalsRequired`, `approvalsReceived`, the
`policy` applied at submission (`approvals`, `maxDuration`, `autoApproval`) and
its `policySource` (`database` or `environment-kind`).

| Action | Category | Targets | Actor | Reason | Details besides the above |
| --- | --- | --- | --- | --- | --- |
| `access.kind-policy.changed` | `change` | `environment-kind` | The administrator | | `kind`, `policy` (the new one) |
| `access.database-policy.changed` | `change` | `database` | The owner or administrator | | `databaseId`, `policy` (the new one), `replaced` (whether it replaced the database's own) |
| `access.database-policy.removed` | `change` | `database` | The owner or administrator | | `databaseId`, `policy` (the one removed) |
| `access.request.submitted` | `change` | `request`, `database` | The requester | The request's reason | |
| `access.request.approved` | `change` | `request`, `database` | The owner, or `grant` for the policy | The owner's comment | `byPolicy`, `granted` (whether it made the request a grant) |
| `access.request.refused` | `change` | `request`, `database` | The owner | The owner's comment | |
| `access.request.cancelled` | `change` | `request`, `database` | The requester | | |
| `access.request.lapsed` | `change` | `request`, `database` | `grant` | | |
| `access.grant.expired` | `change` | `request`, `database` | `grant` | | |
| `access.grant.relinquished` | `change` | `request`, `database` | The requester | | |
| `access.grant.revoked` | `change` | `request`, `database` | The owner or administrator | The revocation's reason | |

A grant's start is not an action of its own: a scheduled grant starts at
`grantStart`, recorded with its approval, and reads active from then on.

#### Identity

Recorded at each sign-in and session refresh, with the person as actor and
`person` (their subject) as target. A change of name or email only is not
recorded; claims issued before those kept change nothing.

| Action | Category | Details |
| --- | --- | --- |
| `identity.person.recorded` | `change` | `subject`, `name`, `email`, `groups` |
| `identity.person.groups-changed` | `change` | `subject`, `previousGroups`, `groups` |

#### Security

These actions carry the reason in the record's `reason`.

| Action | Category | Outcome | Reason | Details |
| --- | --- | --- | --- | --- |
| `security.session.signed-in` | `security` | `succeeded` | | |
| `security.session.sign-in-failed` | `security` | `refused` | The provider's error, cut to 2000 characters, or a reserved subject | |
| `security.session.signed-out` | `security` | `succeeded` | | |
| `security.session.ended` | `security` | `refused` | Why the session could not be refreshed | |
| `security.call.refused` | `security` | `refused` | `not signed in`, `not allowed`, `no anti-forgery header`, or `too many calls` | `method`, `route`, `path`, `status` (`401`, `403`, `400`, `429`); counted ones (`401` without a session, `429`) also `count`, `lastAt`, and `otherSources` when they stand for many addresses |

Every `401` and `403` an `/api` call answers is recorded as
`security.call.refused`, at every level and whatever refused it: the
authorization middleware (no session, no role) or the endpoint itself (deciding
one's own request, changing the policy of a database one does not own, listing
retired databases without the role). A refused read is recorded this way and
not as `<module>.api.read`. A `404`, Grant's answer for what the caller may not
see, is not a refusal. A reason longer than 2000 characters is cut. A security
event Grant cannot record is not served: the call answers `503`.

A signed-in user's refusal is recorded once per call. Calls from clients that
are not signed in are counted instead, since anyone can repeat them at will:
the `401`s, and the `429`s of the rate limiter (`RateLimiting:Anonymous`, see
the deployment guide), which limits those clients per address on `/api`, `/bff`
and the OpenID Connect callbacks. Each replica records, every
`Audit:CountInterval` (a minute by default) and when it stops, one record per
client address and reason: the first call of the interval, its time as the
record's, with `count` the number of calls and `lastAt` the time of the last.
Past 10,000 addresses in one interval, the others share one record per reason,
without a client address and with `otherSources` set. A counted call is
answered before it is recorded, so it never answers `503`; counts that cannot
be written are kept for the next interval, and lost if the replica stops
before they are written.

#### Audit

| Action | Category | Actor | Details |
| --- | --- | --- | --- |
| `audit.records.purged` | `change` | `grant` | `purged`, `throughSequence`, `recordedBefore` |
| `audit.level.set` | `change` | `grant` | `level`, when the host starts and whenever it changes |
| `<module>.api.read` | `read` | The reader | `method`, `route`, `path`, `query`, `status`; `succeeded` below `400`, `failed` otherwise (a `401` or `403` is a `security.call.refused`) |

### Streaming to a SIEM

Two streams copy every record to a SIEM, each off until the operator configures
it (`Audit:Streams:*`, see the deployment guide). Each sends the records in
sequence order from the oldest still kept, the webhook stream at least once,
the Syslog stream without that guarantee (below), and keeps its own
cursor, the sequence number it sent last, in `audit.stream_cursors`: a receiver
that is down delays only its own stream, which resumes with the record that
failed. One replica at a time sends a stream. A receiver drops duplicates by
the record's event identifier or sequence number. The retention purge never
deletes a record that an enabled stream has not sent, and the readiness check
reports `Degraded` while a stream has not sent a record recorded more than
`Audit:Streams:LagWarning` ago (15 minutes unless set).

**Webhooks** follow [Standard Webhooks](https://www.standardwebhooks.com/),
signed as the [notifications](#notifications) are: one `POST` per record, its
`webhook-id` the record's `eventId`, its body `{ "type": "audit.record",
"timestamp", "data" }` as the notifications' are, where `timestamp` is the
record's `occurredAt` and `data` the record's canonical form (above) with its
`hash` added. To check the chain, remove `hash` from `data`, hash the rest, and compare with `hash` and with the next record's
`previousHash`. Any status but `2xx` is a failure. A record counts as sent once
the endpoint answers `2xx`, so the webhook stream delivers every record at
least once.

**Syslog** messages follow RFC 5424, over TLS (RFC 5425) unless the operator
chose plain TCP, framed by octet counting (`MSG-LEN SP SYSLOG-MSG`). Syslog has
no acknowledgment: a record counts as sent once written to the connection,
which only means the operating system took it, and the cursor moves past it.
Records written to a connection that the collector then drops, or that it had
not read when it failed, can be lost from the SIEM's copy, up to a whole run
(`Audit:Streams:BatchSize`); they stay in Grant's trail, and the gap shows in
`metadata.sequence`. A failure to connect or to write is retried as the
webhook's is. The header
is `<PRI>1 TIMESTAMP HOSTNAME grant - MSGID -`: the facility is 13 (log audit),
the severity 6 (informational) for a `succeeded` record and 5 (notice)
otherwise, `TIMESTAMP` the record's `occurredAt`, `MSGID` the OCSF class's
identifier, no structured data. The message is a UTF-8 byte order mark, then
the record as an [OCSF](https://schema.ocsf.io/) 1.10 event in JSON:

| OCSF attribute | Value |
| --- | --- |
| `class_uid`, `activity_id`, `type_uid` | From the table below; `type_uid` is `class_uid` × 100 + `activity_id` |
| `time`, `metadata.logged_time` | `occurredAt`, `recordedAt`, in milliseconds since the epoch |
| `metadata.uid`, `metadata.sequence`, `metadata.event_code` | `eventId`, `sequence`, `action` |
| `metadata.version`, `metadata.product` | `1.10.0`; `Grant` and its version |
| `metadata.correlation_uid` | `traceId` |
| `status_id`, `status_detail` | 1 (`Success`) for `succeeded`, else 2 (`Failure`) with `reason` |
| `severity_id` | 1 (`Informational`) for `succeeded`, else 2 (`Low`) |
| `actor.user.uid` | `actor`; `type_id` 3 (`System`) for `grant`, `system` and `anonymous` |
| `src_endpoint.ip`, `http_request.user_agent` | `clientAddress`, `userAgent` |
| `raw_data` | The record's canonical form with its `hash`, as the webhook's `data` |
| `user` (Authentication) | The subject who signed in or out |
| `user`, `privileges`, `resources` (User Access Management) | The `requester`, the `profile`, the database |
| `entity` (Entity Management) | The first target (`type`, `uid`) and its `name` when the details hold one; for an action without a target, `type` is the action's `<module>.<resource>` |
| `api.operation`, `http_request`, `http_response.code` (API Activity) | `method` and `route` (or `path`), the `method`, `path` and `query`, the `status` |

#### OCSF mapping

| Action | OCSF class | Activity |
| --- | --- | --- |
| `security.session.signed-in`, `security.session.sign-in-failed` | Authentication (3002) | Logon (1) |
| `security.session.signed-out` | Authentication (3002) | Logoff (2) |
| `security.session.ended` (a refresh refused) | Authentication (3002) | Logoff (2), status `Failure` |
| `security.call.refused` | API Activity (6003) | By `method`: Read (2) for `GET` and `HEAD`, Create (1) for `POST`, Update (3) for `PUT` and `PATCH`, Delete (4) for `DELETE`, Other (99) otherwise |
| `<module>.api.read` | API Activity (6003) | Read (2) |
| `access.request.submitted`, `access.request.refused`, `access.request.cancelled`, `access.request.lapsed` | User Access Management (3005) | Other (99), named after the verb (`Submitted`, `Refused`, ...) |
| `access.request.approved` | User Access Management (3005) | Assign Privileges (1) when `granted`, else Other (99) |
| `access.grant.expired`, `access.grant.relinquished`, `access.grant.revoked` | User Access Management (3005) | Revoke Privileges (2) |
| `access.kind-policy.changed` | Entity Management (3004) | Update (3) |
| `access.database-policy.changed` | Entity Management (3004) | Update (3) when `replaced`, else Create (1) |
| `access.database-policy.removed` | Entity Management (3004) | Delete (4) |
| `inventory.environment.defined`, `inventory.database.registered` | Entity Management (3004) | Create (1) |
| `inventory.environment.reclassified`, `inventory.database.edited`, `inventory.database.owners-changed`, `inventory.database.profiles-changed` | Entity Management (3004) | Update (3) |
| `inventory.database.moved` | Entity Management (3004) | Move (5) |
| `inventory.database.retired` | Entity Management (3004) | Delete (4) |
| `inventory.database.connection-checked` | Entity Management (3004) | Other (99), `Connection checked` |
| `audit.records.purged` | Entity Management (3004) | Delete (4) |
| `audit.level.set` | Entity Management (3004) | Update (3) |
| Any other action | By category: Authentication (3002) for `security`, API Activity (6003) for `read`, Entity Management (3004) otherwise | Other (99), or Read (2) for `read` |

## Session (backend for frontend)

| Method | Route | Does |
| --- | --- | --- |
| `GET` | `/bff/login?returnUrl=/` | Signs in with the OpenID Connect provider |
| `POST` | `/bff/logout` | Ends the session (needs `X-CSRF: 1`) |
| `GET` | `/bff/user` | The signed-in user (subject, name, roles, groups), or `401` |

Every 5 minutes (`Authentication:Session:RefreshInterval`), the next request
refreshes the session at the provider and takes the user's roles and groups from
the new ID token. A session lasts 12 hours from its sign-in
(`Authentication:Session:Lifetime`), and ends after 8 hours without a request.
A refused or failed refresh, or the end of its lifetime, ends the session: that
request answers `401`.

## Health

`/alive` answers while the process runs; `/health` also checks the database,
and answers `Degraded` while an audit stream has not sent a record recorded more
than `Audit:Streams:LagWarning` ago ([Streaming to a SIEM](#streaming-to-a-siem)).
