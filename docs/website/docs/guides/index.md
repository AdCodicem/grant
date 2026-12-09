# How-to guides

Recipes for a goal you already have: deploy Grant, connect an identity
provider, register a database, rotate a credential.

## Deploy the container image

Grant ships as `ghcr.io/adcodicem/grant`. Before each new version starts, run the
release's migrations bundles (`grant-inventory-migrations-linux-x64`,
`grant-identity-migrations-linux-x64`) against Grant's PostgreSQL database with
an account that may change the schema, then start the image with:

| Variable | Value |
| --- | --- |
| `ConnectionStrings__grantdb` | Grant's PostgreSQL database (an account without DDL rights) |
| `Authentication__Oidc__Authority` | Your OpenID Connect provider's issuer URL |
| `Authentication__Oidc__ClientId` | The client registered for Grant |
| `Authentication__Oidc__ClientSecret` | Its secret, from your platform's secret store |
| `Authentication__Oidc__GroupsClaim` | The ID token claim that lists the user's groups (default `groups`) |
| `Authentication__Oidc__AdditionalScopes__0`, `__1`, ... | Scopes requested in addition to `openid`, `profile` and `email`: `offline_access` for Entra ID, or whatever your provider needs to issue a refresh token |
| `Authentication__Session__RefreshInterval` | How often a session is refreshed at the provider, its roles and groups replaced (default `00:05:00`): a role or group removed there stops counting within this interval |
| `Authentication__Session__Lifetime` | The longest a session lasts from its sign-in, however active (default `12:00:00`) |
| `DataProtection__Certificate__Path` | The RSA certificate, with its private key, that encrypts the session keys Grant keeps in its database: a PFX file, or a PEM certificate with `__KeyPath`. Required outside `Development`: Grant does not start without it |
| `DataProtection__Certificate__KeyPath` | The certificate's PEM private key, when `__Path` is a PEM certificate |
| `DataProtection__Certificate__Password` | The PFX's password, or the PEM key's when it is encrypted |
| `ConnectionSecrets__<name>__Hosts__0`, `__1`, ... | The servers the secret may be used against, one per entry: `host` (any port) or `host:port`, an IPv6 address in brackets (`[fd00::12]` or `[fd00::12]:5432`); or one comma-separated `ConnectionSecrets__<name>__Hosts`. Compared exactly with a database's host and port, case aside: no name is resolved, no wildcard expanded. A secret that names none is used nowhere |
| `ConnectionSecrets__<name>__Username`, `__Password` | Grant's privileged account on a governed server, for the databases whose `connectionSecret` is `<name>` |
| `ConnectionSecrets__<name>__TrustServerCertificate` | `true` to accept a certificate Grant cannot validate (a self-signed one); the connection is still encrypted; default `false` |
| `Access__PendingRequestLifetime` | How long a request without a start waits for a decision before it lapses, from `00:15:00` to `30.00:00:00`; default `1.00:00:00` (24 hours) |
| `Access__SweepEnabled` | `false` to stop this replica from recording lapses and expiries in the background; reads derive them anyway; default `true`. Several replicas may sweep together |
| `Access__SweepInterval` | How often the sweep runs, from `00:00:05` to `01:00:00`; default `00:01:00` |

Set the `ConnectionSecrets__*` values from your platform's secret store, never
in a file. Grant reads them when an administrator checks a connection, and keeps
no copy. It sends a credential only to a server its secret names, always over
TLS, and on PostgreSQL signs in with SCRAM only: a server that asks for the
password in clear or hashed with MD5 gets nothing (re-hash such a role's
password with `password_encryption = scram-sha-256`).

Mount the certificate from your platform's secret store (a Kubernetes TLS secret
gives the PEM pair, `tls.crt` and `tls.key`) and give every replica the same one:
the keys that encrypt session cookies are shared through the database, so a
session survives a restart and moves between replicas. Grant checks neither the
certificate's dates nor its issuer. Replacing it ends the sessions open at that
moment, since the keys it encrypted can no longer be read: users sign in again.

Deploy by digest, and verify the image first
([Verifying a release](https://github.com/AdCodicem/grant/blob/main/SECURITY.md#verifying-a-release)).

## Connect an identity provider

Register Grant as a confidential client (authorization code with PKCE) whose
redirect URI is `https://<grant>/signin-oidc` and post-logout redirect URI
`https://<grant>/signout-callback-oidc`, then check that the provider:

- puts the `roles` claim and the groups claim (`GroupsClaim`) in the ID token;
- issues a refresh token to Grant (Entra ID only with `offline_access`, set
  through `AdditionalScopes`) and returns a new ID token when Grant refreshes
  the session;
- keeps its own session, and the refresh token, valid for
  `Authentication__Session__Lifetime` and for 8 hours without activity
  (Keycloak's *SSO Session Max* and *SSO Session Idle*, 10 hours and 30 minutes
  by default), or sessions end sooner;
- if it rotates refresh tokens and refuses a reused one, allows a short reuse
  interval (Okta's grace period, Auth0's reuse interval): requests sent at once
  may refresh with the same token.

Every `RefreshInterval`, Grant refreshes each active session at the provider's
token endpoint and replaces the user's roles and groups with those of the new ID
token. A refused or impossible refresh (no refresh token, `invalid_grant`, the
provider unreachable) ends the session: the next call answers `401` and the SPA
offers to sign in again. Each sign-in and refresh also records the person's
subject, name, email and groups in Grant's people directory.

## Register a database

As an inventory administrator (the `grant-inventory-admin` role):

1. Under **Environments**, define the environment the database belongs to and
   its kind, production or non-production, if it is not there yet.
2. Under **Databases**, choose **Register a database**: its name, engine,
   environment, hosting, host, port and catalog, the name of the secret that
   holds Grant's credential for its server, and its owners (users by their
   OpenID Connect subject, or groups), and the access profiles people may
   request on it (read, write, admin). A database without an owner cannot be
   requested.
3. Set the secret's values in Grant's configuration
   (`ConnectionSecrets__<name>__Hosts__0`, the database's `host:port`, and
   `__Username` and `__Password`), then open the database and choose **Check
   the connection**.

A database is never deleted: **Retire** keeps it, listed apart, with its
history.
