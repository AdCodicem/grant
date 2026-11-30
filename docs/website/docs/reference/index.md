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
| `POST` | `/api/inventory/databases` | `grant-inventory-admin` role | Registers a database |
| `GET` | `/api/inventory/databases` | signed in | Lists databases, by name; `?environment=` filters |
| `GET` | `/api/inventory/databases/{id}` | signed in | Reads one database |

## Session (backend for frontend)

| Method | Route | Does |
| --- | --- | --- |
| `GET` | `/bff/login?returnUrl=/` | Signs in with the OpenID Connect provider |
| `POST` | `/bff/logout` | Ends the session (needs `X-CSRF: 1`) |
| `GET` | `/bff/user` | The signed-in user, or `401` |

## Health

`/alive` answers while the process runs; `/health` also checks the database.
