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
| `POST` | `/api/inventory/databases/{id}/retire` | `grant-inventory-admin` role | Retires a database |

Enumerations travel as lowercase names:

| Field | Values |
| --- | --- |
| `engine` | `postgresql`, `sqlserver` |
| `kind`, `environmentKind` | `production`, `non-production` |
| `hosting` | `self-managed`, `amazon-rds`, `azure`, `cloud-sql` |

An environment's slug is free (`production`, `staging-eu`); its kind is what
approval rules and policies key on. A database belongs to a defined
environment and takes its kind from it: reclassifying an environment
reclassifies its databases.

A database's owners are users, by their OpenID Connect subject (`sub`), and
groups, as the identity provider's groups claim names them:
`"owners": { "users": ["8b5e3d6a-..."], "groups": ["sales-dba"] }`. Registration
sets them (empty lists for none yet); at most 50 of each. Owners approve
requests for the database; a database without an owner cannot be requested.

A database is edited or retired, never deleted. A retired database is listed
apart, accepts no change (`409`) and no new request, and frees its endpoint: the
same host, port and catalog can be registered again. Inventory administrators
see every database; other users see the databases they could request, governed
and owned, and get a `404` for the others. A change that races another answers
`409`: read the database again, then retry.

## Session (backend for frontend)

| Method | Route | Does |
| --- | --- | --- |
| `GET` | `/bff/login?returnUrl=/` | Signs in with the OpenID Connect provider |
| `POST` | `/bff/logout` | Ends the session (needs `X-CSRF: 1`) |
| `GET` | `/bff/user` | The signed-in user (subject, name, roles, groups), or `401` |

## Health

`/alive` answers while the process runs; `/health` also checks the database.
