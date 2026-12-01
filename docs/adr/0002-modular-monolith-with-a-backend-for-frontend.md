# 2. A modular monolith with a backend for frontend

Date: 2026-11-30

## Status

Accepted

## Context

Grant decides who reaches production databases and records what they do, so a
flaw in it is a path to production data. It starts with one maintainer, several
business areas (the inventory of databases, access requests and approvals, the
audit trail, short-lived credentials) and a web front end. Its scope is still
being settled by a market study (milestone M00 of the [roadmap](../roadmap.md)).

## Decision

We will build one deployable ASP.NET Core host, organized as a modular monolith:
one module per business area, each owning its PostgreSQL schema and exposing a
`Contracts` project as the only thing other modules may reference, with vertical
slices inside each module and Mediator between endpoints and handlers.

The same host is the backend for the React front end: it signs users in with an
external OpenID Connect provider (authorization code with PKCE), keeps the
tokens out of scripts' reach, encrypted inside a `__Host-` HttpOnly,
SameSite=Strict session cookie that only the host can read. It never issues tokens or stores passwords.

The application ships as one container image on GHCR. Migrations run once per
release, from bundles, never at the host's startup.

## Consequences

- One process to deploy, monitor and secure; one image to scan and attest.
- Module boundaries are enforced by architecture tests, so a module can later
  become a service without untangling shared tables.
- No access token ever reaches the browser, so a script injected in the page
  cannot steal one; the price is a server-side session and same-origin hosting
  of the SPA (Vite proxies to the host in development).
- Any OIDC provider works (Keycloak locally; Entra ID, Okta, Auth0 or Zitadel in
  production), but Grant depends on one being available to sign anyone in.
- Cross-module consistency (an action and its audit record) needs a design of
  its own, decided in a later record before the Audit module lands.

## Rejected alternatives

- **Microservices from the start**: several deployments, network calls and
  distributed failures for one maintainer, before the boundaries are known.
- **A SPA holding its own tokens**: tokens in browser storage are readable by any
  script on the page.
- **Duende BFF or IdentityServer**: commercial licenses; ASP.NET Core's OpenID
  Connect and cookie handlers cover the need.
