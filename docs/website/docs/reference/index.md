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

The server's own error never reaches the browser.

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
`"source": "environment-kind"` or `"database"`.

A stored policy carries a `version`, also sent as the `ETag` header. A change
or removal of a stored policy sends it back in `If-Match`: without it the answer
is `428`, with an outdated one `412`; read the policy again, then retry. A
default policy, or a database following its kind, has no version: send no
`If-Match` to store the first one.

## People

`GET /api/identity/people` answers `[{ "subject", "name", "email" }]` by name,
`name` and `email` `null` when the provider gave none. It knows only the people
who signed in, as of their last sign-in or session refresh. `?search=` (1 to 100
characters) matches a name or an email that contains the text, or a subject that
starts with it, case aside, and answers at most 20 people. `?subject=`, repeated
up to 100 times, resolves those subjects and leaves out the unknown ones. Both
together search among the subjects; neither answers `400`.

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

`/alive` answers while the process runs; `/health` also checks the database.
