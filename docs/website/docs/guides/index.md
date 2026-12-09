# How-to guides

Recipes for a goal you already have: deploy Grant, connect an identity
provider, register a database, rotate a credential.

## Deploy the container image

Grant ships as `ghcr.io/adcodicem/grant`. Before each new version starts, run the
release's migrations bundles against Grant's PostgreSQL database with an account
that may change the schema, then start the image with:

| Variable | Value |
| --- | --- |
| `ConnectionStrings__grantdb` | Grant's PostgreSQL database (an account without DDL rights) |
| `Authentication__Oidc__Authority` | Your OpenID Connect provider's issuer URL |
| `Authentication__Oidc__ClientId` | The client registered for Grant |
| `Authentication__Oidc__ClientSecret` | Its secret, from your platform's secret store |
| `Authentication__Oidc__GroupsClaim` | The ID token claim that lists the user's groups (default `groups`) |
| `ConnectionSecrets__<name>__Hosts__0`, `__1`, ... | The servers the secret may be used against, one per entry: `host` (any port) or `host:port`, an IPv6 address in brackets (`[fd00::12]` or `[fd00::12]:5432`); or one comma-separated `ConnectionSecrets__<name>__Hosts`. Compared exactly with a database's host and port, case aside: no name is resolved, no wildcard expanded. A secret that names none is used nowhere |
| `ConnectionSecrets__<name>__Username`, `__Password` | Grant's privileged account on a governed server, for the databases whose `connectionSecret` is `<name>` |
| `ConnectionSecrets__<name>__TrustServerCertificate` | `true` to accept a certificate Grant cannot validate (a self-signed one); the connection is still encrypted; default `false` |

Set the `ConnectionSecrets__*` values from your platform's secret store, never
in a file. Grant reads them when an administrator checks a connection, and keeps
no copy. It sends a credential only to a server its secret names, always over
TLS, and on PostgreSQL signs in with SCRAM only: a server that asks for the
password in clear or hashed with MD5 gets nothing (re-hash such a role's
password with `password_encryption = scram-sha-256`).

Deploy by digest, and verify the image first
([Verifying a release](https://github.com/AdCodicem/grant/blob/main/SECURITY.md#verifying-a-release)).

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
