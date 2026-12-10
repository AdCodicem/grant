# Architecture

The map of the system: who uses it, what it talks to, what it depends on. The
layout of the code and its dependency rules are in
[docs/architecture.md](docs/architecture.md); the reasons behind the current
shape are in the [decision records](docs/adr/).

## Overview

Grant governs access to production databases. One container image runs one
ASP.NET Core host that serves the React single-page application, signs users in
with an external OpenID Connect provider (backend for frontend: the browser
holds a session cookie, never a token), and exposes an HTTP API under `/api`.
The host is a modular monolith: Identity (the people who signed in and the keys
that encrypt their sessions), Inventory (the governed databases), Access
(requests, approvals, time-bound grants), Audit (the record of every decision
and action) and Credentials (short-lived accounts on the governed databases),
each owning one schema in Grant's PostgreSQL database; Policies and Console
(the governed SQL editor and the MCP server) are planned
([ADR 3](docs/adr/0003-positioning.md)).

## Actors and actions

| Actor | Can do | Through |
| --- | --- | --- |
| Anonymous visitor | Load the SPA's static files, start a sign-in, read `/alive` and `/health` | The host, no session |
| Signed-in user | Read the inventory, find people who signed in by name or email; request access, cancel a request, relinquish a grant, see their requests and grants | The SPA and `/api`, with the session cookie |
| Inventory administrator (`grant-inventory-admin` role) | Define environments; register, change and retire databases; check Grant's connection to them, which uses Grant's privileged credential; change the environment kinds' approval policies | `/api/inventory`, `/api/access/policies`, `X-CSRF` header on writes |
| Auditor (`grant-auditor` role) | Read and export every audit record, check the trail's integrity; change nothing | `/api/audit` |
| Database owner (a user or group a database names) | Give the database its own approval policy, or remove it | `/api/access/databases/{id}/policy`, `X-CSRF` header on writes |
| Approver (an owner of the database, by name or group) | Approve or refuse another user's request; revoke a grant | `/api/access/requests`, `/api/access/approvals`, `X-CSRF` header on writes |
| Operator | Deploy the image, run the migrations bundles, configure the provider, the SMTP server, the webhook endpoint, the audit streams and their secrets | The container platform |
| Webhook receiver (the operator's automation: a Slack or Teams workflow, a script) | Receive every request, grant and policy event, signed | Its HTTPS endpoint, which Grant calls |
| SIEM (the operator's security monitoring) | Receive every audit record, in order: signed webhooks, at least once; or Syslog messages carrying OCSF events, without acknowledgment, so records written to a connection the collector drops can be lost | Its HTTPS endpoint or its Syslog collector, which Grant calls |
| Reverse proxy or ingress (the operator's, terminating TLS) | Forward browsers' calls to the host over HTTP, stating the client's address and scheme in `X-Forwarded-For` and `X-Forwarded-Proto`, which the host believes only from the proxies and networks listed in `ForwardedHeaders` (none by default) | The host's HTTP port |
| Maintainer | Merge, release, manage settings and Apps | GitHub ([GOVERNANCE.md](GOVERNANCE.md)) |

## External interfaces

| Interface | Direction | Protocol, authentication |
| --- | --- | --- |
| Browser to host | Inbound | HTTPS; `__Host-` session cookie (HttpOnly, Secure, SameSite=Strict); `X-CSRF: 1` on state-changing calls; a client that is not signed in is limited per address on `/api`, `/bff` and the OpenID Connect callbacks (`RateLimiting:Anonymous`, `429` past it), and its refusals are counted, one audit record per address and minute |
| Reverse proxy to host | Inbound | HTTP to port 8080 behind the operator's TLS-terminating proxy; `X-Forwarded-For` and `X-Forwarded-Proto` read first in the pipeline, only from `ForwardedHeaders:KnownProxies` and `ForwardedHeaders:KnownNetworks` (validated at startup, empty by default, so the headers are ignored), for the audit's client address, the sign-in redirect's scheme and the cookie's `Secure` flag |
| Host to the OpenID Connect provider | Outbound | HTTPS; authorization code with PKCE, client secret from the platform's secret store; every five minutes of an active session, a `refresh_token` grant at the token endpoint and a call to the userinfo endpoint with the new access token, whose answers replace the user's roles and groups; a refused or failed refresh ends the session |
| Host to Grant's PostgreSQL | Outbound | Npgsql; an account without DDL rights; migrations run separately with a schema-owner account (one bundle per module with a schema); the Data Protection keys that encrypt session cookies, encrypted with the certificate the platform mounts (`DataProtection:Certificate:*`) |
| Inventory's connection check to governed databases | Outbound, on an administrator's request | Npgsql and Microsoft.Data.SqlClient to the host, port and catalog registered; Grant's privileged account on the server, read from the secret the database names (configuration `ConnectionSecrets:<name>` until M10), only for a host and port the secret names; always TLS, with certificate validation unless the secret trusts the server; SCRAM only on PostgreSQL; no pooling, 10-second timeouts; only an outcome and the server's version reach the browser |
| Modules to governed databases (planned): Credentials' accounts (M04), Audit's collection of the engines' audit (M05), Console's statements (M08) | Outbound | The same drivers and privileged account, which creates least-privilege accounts per grant; the engines' audit may also come from a cloud log service (M05) |
| Notifications by email | Outbound, from the background dispatcher | SMTP to the organization's server (`Notifications:Email:*`), STARTTLS required unless the operator sets `Tls` or, for a local relay, `None`; certificate validated; optional account whose password comes from the platform's secret store; one plain-text email per recipient, addressed from the people directory |
| Notifications by webhook | Outbound, from the background dispatcher | HTTPS POST to the one endpoint the operator configures (`Notifications:Webhook:Url`), signed per Standard Webhooks (`webhook-id`, `webhook-timestamp`, `webhook-signature`: HMAC-SHA256 with the operator's `whsec_` secret); redirects not followed; 10-second timeout; URL and requests never logged; retried with backoff, the same `webhook-id` on every attempt |
| Audit stream by webhook | Outbound, from the background stream service | HTTPS POST of each audit record to the one endpoint the operator configures (`Audit:Streams:Webhook:Url`), signed per Standard Webhooks with the operator's `whsec_` secret, as the notifications are; `webhook-id` the record's event identifier; body the record's canonical form and hash; redirects not followed; 10-second timeout; URL never logged; retried with growing waits, never given up; the cursor in `audit.stream_cursors` moves past a record once the endpoint answers `2xx` |
| Audit stream by Syslog | Outbound, from the background stream service | TCP to the one collector the operator configures (`Audit:Streams:Syslog:*`), TLS (RFC 5425) unless the operator sets `Tcp`; the collector's certificate validated against its host name, by the system's or the operator's authorities; optional client certificate from the platform's secret store; RFC 5424 messages framed by octet counting, each carrying an audit record as an OCSF 1.10 event; 10-second timeouts; retried with growing waits, never given up; no acknowledgment: the cursor moves past a record once it is written to the connection, so records a collector had not read when it failed are lost from its copy (a gap in `metadata.sequence`) |
| Telemetry | Outbound | OTLP to the platform's collector (`OTEL_EXPORTER_OTLP_ENDPOINT`) |
| Health probes | Inbound | `/alive` (liveness), `/health` (readiness), status text only |

## Related repositories

| Repository | Role |
| --- | --- |
| [AdCodicem/renovate-config](https://github.com/AdCodicem/renovate-config) | Shared Renovate preset this repository extends |
| AdCodicem/renovate (private) | The Renovate runner that opens dependency updates |

## Dependencies

- **Package managers and lock files**: NuGet with central package management
  (`Directory.Packages.props`, exact versions, NuGet audit at every severity);
  pnpm for the SPA (`src/web/pnpm-lock.yaml`); npm for the release tooling and
  the documentation site (`package-lock.json`). Base images are pinned by digest.
- **Database drivers**: Npgsql (PostgreSQL License) for Grant's own store and
  the governed PostgreSQL servers, Microsoft.Data.SqlClient (MIT) for the
  governed SQL Server and Azure SQL servers.
- **Session keys**: Microsoft.AspNetCore.DataProtection.EntityFrameworkCore
  (MIT) keeps the Data Protection key ring in the `identity` schema.
- **Email**: MailKit and MimeKit.Core (MIT) send the notification emails over
  SMTP.
- **Licenses**: permissive only in what ships (MIT, Apache-2.0, BSD, ISC,
  PostgreSQL); `.github/dependency-review-config.yml` holds the allow list.
  Commercial or relicensed packages (MediatR 13+, AutoMapper 15+,
  FluentAssertions 8+, Duende) are not used.
- **Updates**: Renovate, after a three-day release age; non-majors merge once
  the checks pass, majors wait for the maintainer. Dependabot keeps the alerts.
- **Vulnerabilities**: NuGet audit fails the build, dependency review blocks a
  pull request that adds a vulnerable dependency, Grype blocks an image with a
  critical or high finding.

## Key decisions

Significant, hard-to-reverse decisions are recorded in [`docs/adr/`](docs/adr/).
This file describes the current shape; the records explain how it got here.
