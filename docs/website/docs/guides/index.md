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
| `ConnectionSecrets__<name>__Username`, `__Password` | Grant's privileged account on a governed server, for the databases whose `connectionSecret` is `<name>` |
| `ConnectionSecrets__<name>__TrustServerCertificate` | `true` to accept a certificate Grant cannot validate (and, on PostgreSQL, a connection without TLS); default `false` |

Set the `ConnectionSecrets__*` values from your platform's secret store, never
in a file. Grant reads them when an administrator checks a connection, and keeps
no copy.

Deploy by digest, and verify the image first
([Verifying a release](https://github.com/AdCodicem/grant/blob/main/SECURITY.md#verifying-a-release)).
