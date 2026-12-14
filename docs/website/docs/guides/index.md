# How-to guides

Recipes for a goal you already have: deploy Grant, connect an identity
provider, register a database, request access, approve a request, rotate a
credential.

## Deploy the container image

Grant ships as `ghcr.io/adcodicem/grant`. Before each new version starts, run the
release's migrations bundles (`grant-inventory-migrations-linux-x64`,
`grant-access-migrations-linux-x64`, `grant-identity-migrations-linux-x64`, `grant-audit-migrations-linux-x64`) against Grant's PostgreSQL database with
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
| `ForwardedHeaders__KnownProxies__0`, `__1`, ... | The addresses of the reverse proxies whose `X-Forwarded-For` and `X-Forwarded-Proto` Grant trusts, one per entry, such as `10.0.0.10` or `fd00::10`. None by default: the headers are ignored, whoever sends them. Grant does not start with a value that is not an IP address |
| `ForwardedHeaders__KnownNetworks__0`, `__1`, ... | The networks of those proxies, in CIDR notation, such as `10.0.0.0/8`, with no host bits set (`10.0.0.1/8` is refused at startup). None by default |
| `RateLimiting__Anonymous__PermitLimit` | How many calls a client that is not signed in may make from one address in a window, to `/api`, `/bff` and the OpenID Connect callbacks, from 1 to 1000000; default `100`. A call past it answers `429` with `Retry-After`; signed-in users are not limited. The address is the connection's, or the one a trusted proxy forwarded: behind a proxy not listed in `ForwardedHeaders`, every client shares the proxy's address, and behind a NAT every user's sign-in counts against it, so raise it there |
| `RateLimiting__Anonymous__Window` | The window, from `00:00:01` to `01:00:00`; default `00:01:00` |
| `DataProtection__Certificate__Path` | The RSA certificate, with its private key, that encrypts the session keys Grant keeps in its database: a PFX file, or a PEM certificate with `__KeyPath`. Required outside `Development`: Grant does not start without it |
| `DataProtection__Certificate__KeyPath` | The certificate's PEM private key, when `__Path` is a PEM certificate |
| `DataProtection__Certificate__Password` | The PFX's password, or the PEM key's when it is encrypted |
| `ConnectionSecrets__<name>__Hosts__0`, `__1`, ... | The servers the secret may be used against, one per entry: `host` (any port) or `host:port`, an IPv6 address in brackets (`[fd00::12]` or `[fd00::12]:5432`); or one comma-separated `ConnectionSecrets__<name>__Hosts`. Compared exactly with a database's host and port, case aside: no name is resolved, no wildcard expanded. A secret that names none is used nowhere |
| `ConnectionSecrets__<name>__Username`, `__Password` | Grant's privileged account on a governed server, for the databases whose `connectionSecret` is `<name>` |
| `ConnectionSecrets__<name>__TrustServerCertificate` | `true` to accept a certificate Grant cannot validate (a self-signed one); the connection is still encrypted; default `false` |
| `Access__PendingRequestLifetime` | How long a request without a start waits for a decision before it lapses, from `00:15:00` to `30.00:00:00`; default `1.00:00:00` (24 hours) |
| `Access__SweepEnabled` | `false` to stop this replica from recording lapses and expiries in the background; reads derive them anyway; default `true`. Several replicas may sweep together |
| `Access__SweepInterval` | How often the sweep runs, from `00:00:05` to `01:00:00`; default `00:01:00` |
| `Notifications__BaseUrl` | Grant's public address, such as `https://grant.example.com`, for the links in emails and webhook messages; none without it |
| `Notifications__Email__Host` | Your SMTP server; email is off without it |
| `Notifications__Email__Port` | Its port; default `587` |
| `Notifications__Email__Security` | `StartTls` (default, required), `Tls` (TLS from the start, usually port 465), or `None` for a relay on the same host or network that accepts nothing else and asks for no account (Grant refuses to start with a username and `None`) |
| `Notifications__Email__Username`, `__Password` | The account Grant signs in with, if the server asks for one; the password from your platform's secret store |
| `Notifications__Email__From` | The address the emails come from; required with `__Host` |
| `Notifications__Email__FromName` | The name they come from; default `Grant` |
| `Notifications__Webhook__Url` | Your webhook endpoint, an `https` address; webhooks are off without it. A receiver that checks no signature, such as a chat workflow, trusts whoever knows its address: set it from your platform's secret store too. Grant never logs it, but traces exported over OTLP record the address of outgoing calls |
| `Notifications__Webhook__Secret` | The signing secret, `whsec_` then 24 to 64 random bytes in base64 (`echo "whsec_$(openssl rand -base64 32)"`), from your platform's secret store; required with `__Url` |
| `Notifications__DispatchEnabled` | `false` to stop this replica from sending notifications; default `true`. Several replicas may send together |
| `Notifications__DispatchInterval` | How often the dispatcher looks for notifications to send, from `00:00:01` to `00:10:00`; default `00:00:10` |
| `Notifications__MaxAttempts` | How many attempts a message gets before it is given up, from 1 to 30; default `10` (about 18 hours) |
| `Notifications__Retention` | How long a notification is kept once sent, from `1.00:00:00` to `365.00:00:00`; default `7.00:00:00` |
| `Audit__Level` | `Changes` to record changes and security events only, `Reads` to record every read of the API too; default `Reads`. The audit trail's own reads are recorded at both levels |
| `Audit__Retention` | How long an audit record is kept, from `90.00:00:00` to `36500.00:00:00`; default `396.00:00:00` (13 months, PCI DSS asks 12) |
| `Audit__PurgeEnabled` | `false` to stop this replica from purging the records past retention; default `true`. Several replicas may purge together |
| `Audit__PurgeInterval` | How often the purge runs, from `00:01:00` to `7.00:00:00`; default `1.00:00:00` |
| `Audit__CountInterval` | How long each replica counts the calls refused to clients that are not signed in (`401`) and those the rate limiter refused (`429`) before it records one `security.call.refused` per address and reason, with the count, from `00:00:10` to `01:00:00`; default `00:01:00` |
| `Audit__CountFlushEnabled` | `false` to record those counts only when the replica stops; default `true`. For tests: leave it on in production |
| `Audit__Streams__Webhook__Url` | Your SIEM's webhook endpoint, an `https` address; the audit trail's webhook stream is off without it. Each record is posted once recorded, signed as the notifications are ([Streaming to a SIEM](../reference/index.md#streaming-to-a-siem)). Grant never logs it |
| `Audit__Streams__Webhook__Secret` | Its signing secret, `whsec_` then 24 to 64 random bytes in base64, from your platform's secret store; required with `__Url`. Use another secret than the notifications' |
| `Audit__Streams__Syslog__Host` | Your Syslog collector's host name or address; the Syslog stream, RFC 5424 messages carrying OCSF 1.10 events, is off without it |
| `Audit__Streams__Syslog__Port` | Its port; default `6514` (Syslog over TLS) |
| `Audit__Streams__Syslog__Transport` | `Tls` (default, RFC 5425: the collector's certificate is validated against `__Host`) or `Tcp`, the records in clear, only for a collector on the same host or a protected network that accepts nothing else |
| `Audit__Streams__Syslog__CertificateAuthorityPath` | A PEM file of the certificate authorities that may issue the collector's certificate, for a private authority; the system's trust store without it |
| `Audit__Streams__Syslog__ClientCertificatePath` | The certificate Grant presents to a collector that asks for one (mutual TLS): a PFX file, or a PEM certificate with `__ClientCertificateKeyPath`; mounted from your platform's secret store |
| `Audit__Streams__Syslog__ClientCertificateKeyPath` | The client certificate's PEM private key |
| `Audit__Streams__Syslog__ClientCertificatePassword` | The PFX's password, or the PEM key's when it is encrypted, from your platform's secret store |
| `Audit__Streams__Syslog__Hostname` | The `HOSTNAME` field of the messages, printable ASCII without spaces; default the machine's name |
| `Audit__Streams__SendEnabled` | `false` to stop this replica from sending the streams; default `true`. Several replicas may send: one at a time sends a stream, in order |
| `Audit__Streams__Interval` | How often a stream looks for records to send, from `00:00:01` to `00:10:00`; default `00:00:05`. A failing stream waits twice as long after each failure, up to five minutes |
| `Audit__Streams__BatchSize` | How many records one run of a stream sends at most, from 1 to 1000; default `100` |
| `Audit__Streams__LagWarning` | How far behind a stream may fall before the readiness check (`/health`) reports `Degraded`, from `00:01:00` to `7.00:00:00`; default `00:15:00`. A record is never skipped, and the purge keeps every record a configured stream has not sent: a stream that stays down holds the purge back |
| `Outbox__RelayEnabled` | `false` to stop this replica from relaying the events that modules publish to each other; default `true`. Several replicas may relay: one at a time relays a module's events, in order |
| `Outbox__RelayInterval` | How often the relay looks for events, from `00:00:00.100` to `00:01:00`; default `00:00:01` |
| `Outbox__BatchSize` | How many events one run relays at most, from 1 to 1000; default `100` |
| `Outbox__StuckAfter` | How long an event may wait before the readiness check (`/health`) reports `Degraded`, from `00:00:10` to `1.00:00:00`; default `00:05:00`. An event is never given up: one that keeps failing holds the events behind it until it passes |
| `Outbox__Retention` | How long a relayed event is kept, from `01:00:00` to `365.00:00:00`; default `7.00:00:00` |

The image listens on plain HTTP (port 8080): put it behind a reverse proxy or
ingress that terminates TLS, and name that proxy in `ForwardedHeaders__KnownProxies`
or `ForwardedHeaders__KnownNetworks`. Grant then takes the client's address and
scheme from the `X-Forwarded-For` and `X-Forwarded-Proto` headers of a call that
comes from it, so the audit trail records the client's address rather than the
proxy's, the sign-in redirects to `https`, and the session cookie is marked
`Secure`. It walks back through every trusted proxy of a chain and stops at the
first address that is not one: name only the proxies that overwrite or append
to `X-Forwarded-For`, and keep the range narrow, since any host in it can write
the address that ends up in the evidence. Leave
`ASPNETCORE_FORWARDEDHEADERS_ENABLED` unset: Grant ignores the trust it would
grant to every sender, and these settings decide.

Set the `ConnectionSecrets__*` values from your platform's secret store, never
in a file. Grant reads them when an administrator checks a connection, and keeps
no copy. It sends a credential only to a server its secret names, always over
TLS, and on PostgreSQL signs in with SCRAM only: a server that asks for the
password in clear or hashed with MD5 gets nothing (re-hash such a role's
password with `password_encryption = scram-sha-256`).

Grant emails the people a request, a grant or a policy change concerns, with
the address their last sign-in gave: someone who never signed in gets no email.
It posts every event to the webhook endpoint, signed as
[Standard Webhooks](https://www.standardwebhooks.com/) defines it, so a Slack
or Microsoft Teams workflow, or any script, can take it from there; check the
signature and the timestamp before acting on a message
([Notifications](../reference/index.md#notifications)). A message that fails is
retried, further apart each time, then given up and logged.

Stream the audit trail to your SIEM, with a webhook, a Syslog collector or
both: a copy kept outside Grant is the evidence that survives someone who could
rewrite Grant's database. Each stream sends every record in order and is never
given up: one that fails retries, and holds back the retention purge, until its
receiver takes the record. The webhook stream is at least once; Syslog has no
acknowledgment, so records written to a collector that then fails can be
missing from its copy, a gap the SIEM sees in `metadata.sequence`: prefer the
webhook where every record must arrive. Check a webhook's signature as a notification's;
over Syslog, each message carries an OCSF event whose `raw_data` holds the
record and its hash
([Streaming to a SIEM](../reference/index.md#streaming-to-a-siem)).

Run the host under its own database role, not the one that owns the schemas
and runs the migrations: the audit trail's triggers refuse any change of a
record, but the owner can set them aside. After the migrations, as the owner
(here `grant_owner`, the host's role `grant_app`):

```sql
GRANT USAGE ON SCHEMA inventory, access, identity, audit TO grant_app;
GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA inventory, access, identity TO grant_app;
GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA inventory, access, identity TO grant_app;
GRANT SELECT, INSERT ON audit.records TO grant_app;
GRANT SELECT ON audit.anchor TO grant_app;
GRANT SELECT, INSERT, UPDATE ON audit.stream_cursors TO grant_app;
GRANT EXECUTE ON FUNCTION audit.purge_before(timestamp with time zone, bigint) TO grant_app;
ALTER DEFAULT PRIVILEGES FOR ROLE grant_owner IN SCHEMA inventory, access, identity
    GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO grant_app;
```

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
- defines the roles Grant reads: `grant-inventory-admin` (inventory
  administrators) and `grant-auditor` (auditors, who read and export the whole
  audit trail and change nothing);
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
subject, name, email and groups in Grant's people directory. The directory keeps
the claims the provider issued last, by the ID token's `iat`, whatever the order
in which sign-ins and refreshes reach Grant.

## Register a database

As an inventory administrator (the `grant-inventory-admin` role):

1. Under **Environments**, define the environment the database belongs to and
   its kind, production or non-production, if it is not there yet.
2. Under **Databases**, choose **Register a database**: its name, engine,
   environment, hosting, host, port and catalog, the name of the secret that
   holds Grant's credential for its server, and its owners (users, found by
   name or email among the people who signed in, or typed by their OpenID
   Connect subject; or groups), and the access profiles people may request on
   it (read, write, admin). A database without an owner cannot be requested.
3. Set the secret's values in Grant's configuration
   (`ConnectionSecrets__<name>__Hosts__0`, the database's `host:port`, and
   `__Username` and `__Password`), then open the database and choose **Check
   the connection**.

A database is never deleted: **Retire** keeps it, listed apart, with its
history.

## Request access

1. Under **Databases**, open the database and choose **Request access**.
2. Choose a profile among those it offers, a duration in hours or days, a start
   (when approved, or a date and time up to 30 days ahead), and the reason (a
   ticket, an incident). The form shows the policy that will decide the
   request: how many owners approve it, the longest duration it allows, and
   whether it approves your choice at once. It never approves alone the
   requests of the database's owners or of inventory administrators, who may
   change it: another owner decides them.
3. Choose **Submit the request**. Grant shows the request: active at once when
   its policy approved it, pending otherwise, until an owner decides it or it
   lapses after 24 hours.

**My access** lists your requests and grants. Cancel a pending request, or
relinquish a grant you no longer need; a grant also ends on its own at the end
of its window. You have one pending, scheduled or active request per database
at a time.

## Approve a request

As an owner of the database (a user it names, or a member of a group it names):

1. **Approvals** lists the requests that wait for your decision, oldest first;
   the navigation counts them. Your own requests are never among them.
2. Choose **Review** to read the request: who asks, which profile, for how
   long, why, and the policy that judges it.
3. Choose **Approve**, with an optional comment, or **Refuse**, with a comment
   the requester reads. With a policy that asks two approvals, the request
   becomes a grant at the second owner's approval.

On the database's page, owners and inventory administrators see its open
grants and revoke one with a reason, and change its approval policy (approvals,
longest duration, what it approves alone) or remove it to follow its
environment kind's again. Inventory administrators change the kinds' policies
under **Policies**. A change applies to the requests submitted afterwards.

## Read the audit trail

Every signed-in user reads the audit trail within their scope: auditors (the
`grant-auditor` role) and inventory administrators read every record; a
database's owners read the records about it; everyone reads their own actions.

1. Under **Audit trail**, filter the records by period (the first and last
   days, both included, in your time zone), actor, database, action, category
   and outcome; the filters stay in the page's address, to bookmark or share.
   The records come newest first: **Load more** reads older ones.
2. Choose an action to read its record: what it concerns, the fields it
   changed, its details, where the call came from (address, user agent,
   trace), and its place in the chain (its hash and the previous record's).
3. Choose **Export as JSON Lines** (each record as recorded, with its hashes)
   or **Export as CSV** to download every record that matches the filters,
   oldest first.

Auditors and inventory administrators also choose **Check the integrity**:
Grant recomputes the chain from its anchor to its newest record and says
whether it is intact or where it breaks.

A database's **History** tab lists the records about it, and **My activity**,
next to your name, lists your own actions, with the same filters and exports.
