# Security assessment

The most likely and most damaging security problems for this project, and
what addresses each. Reviewed at each minor release and whenever a new kind of
component or external interface is added. Last review: 2026-12-10 (on
2026-12-09, sessions refreshed at the identity provider every five minutes and
ended when it refuses, a 12-hour session lifetime, the session keys kept in Grant's database
encrypted with a certificate, the people directory; #56, #57; then the
notifications: email over the organization's SMTP server and signed webhooks to
the operator's endpoint, sent from an outbox; #19; then the M02 review, #84;
then, on 2026-12-10, the audit trail's hash chain, its append-only table and
its retention purge, M03, #100; then its reading and exports, scoped to each
reader, #103; then its streams to a SIEM, a signed webhook and Syslog over
TLS, #104; then the policy changes caused by the inventory, announced from its
events and deduplicated by Access, #94; then the M03 review: the client's
address and scheme taken from the configured reverse proxies only, an update
of an audit record refused even under the purge's flag, and Syslog's delivery
stated as it is, #123; then the clients that are not signed in limited per
address and their refusals counted, one record per address and minute, and
the wait for the audit chain's lock bounded, #106).

## What is at stake

Grant stands between people and production databases: it holds or brokers
the credentials that reach them, decides who may connect, with which rights
and for how long, and records what was done. An attacker who compromises
Grant, or bypasses its decisions, gains access to production data, possibly
write access, and can hide it by tampering with the audit trail. The
repository's own supply chain matters as much: a tampered image deployed next
to production databases is a direct path to them.

## Threats

| # | Threat | Likelihood, impact | Controls |
| --- | --- | --- | --- |
| 1 | A malicious change reaches `main` (compromised account) | Low, high | Rulesets (pull requests only, required checks, no force push or deletion); multi-factor authentication; CODEOWNERS on `.github/`; DCO sign-off |
| 2 | Supply chain: a compromised action, tool or dependency | Medium, high | Actions pinned by full SHA (enforced by policy), lock files, Renovate's three-day release age, least-privilege tokens, no secret where third-party code runs; zizmor and CodeQL on workflows |
| 3 | A tampered release | Low, high | Builds without credentials, digests checked before publishing, artifact attestations, approval in the `release` environment, immutable releases, trusted publishing |
| 4 | Leaked credentials | Low, high | Secrets only in environments limited to `main`; gitleaks; secret scanning with push protection |
| 5 | Workflow injection through pull request metadata | Low, high | No `pull_request_target`; untrusted values through `env:` only; zizmor |
| 6 | A vulnerability reported but left unfixed | Low, medium | Private vulnerability reporting, 14-day first answer, 90-day coordinated disclosure (SECURITY.md) |
| 7 | Database credentials leak from Grant (configuration, logs, memory dumps, backups) | Medium, high | Credentials never stored in the repository or in images; Grant's database stores only the name of the secret, never its value; the value is read from configuration (the deployment's secret store) when a check needs it, never returned by the API, and `ConnectionCredential.ToString` hides it; drivers' exceptions are logged, never connection strings; integration tests show no credential in Grant's database, in an API response or in a log; short-lived credentials preferred over stored passwords; each secret names the servers it may be used against, and the store gives its credential for those only, without reading it for another ([#54](https://github.com/AdCodicem/grant/issues/54)) |
| 8 | Authorization bypass: a user obtains access that was not approved, or keeps it past its expiry | Medium, high | Deny by default; every grant checked server-side with an expiry; tests for each authorization rule; CodeQL and the .NET security analyzers |
| 9 | SQL injection or privilege escalation through queries Grant runs or relays | Medium, high | Parameterized queries only; Grant's own database accounts hold the least privilege; statements relayed on a user's behalf run under that user's granted rights, never Grant's |
| 10 | Audit trail tampering or loss | Low, high | A change and its event are written in one transaction to the module's outbox, relayed at least once and recorded once (ADR 5); records form a SHA-256 hash chain appended under one lock, so the sequence has no gap; triggers refuse every update of a record and every truncate, whatever the session, and every delete but the retention purge's, which runs in a `SECURITY DEFINER` function that refuses to delete the 90 days before the newest record, whoever calls it, keeps the last purged record as the chain's anchor and logs the purge in an insert-only table; `GET /api/audit/integrity` recomputes the chain and names the first broken record; the deployment guide shows how to run the host under a role granted only `INSERT` and `SELECT` on the records; each record is copied to the operator's SIEM, in order, by a signed webhook (at least once: a record counts as sent once the endpoint answers `2xx`) or Syslog over TLS (no acknowledgment: a record counts as sent once written to the connection, so a collector that fails can lose what it had not read, residual risk below), each stream with its own cursor, and the purge never deletes a record a configured stream has not sent, so a copy outside Grant's database survives a rewrite of the chain; the trail is read and exported only within the reader's scope (auditors and inventory administrators every record, owners their databases', everyone their own actions), every read of it is itself recorded, and the CSV export defuses spreadsheet formulas |
| 11 | Account takeover of a Grant user, a forged approval, or a role kept after the provider removed it | Medium, high | Authentication delegated to an identity provider with multi-factor authentication; approvals bound to an identity other than the requester's; no policy approves alone a request from someone who may change it (an owner of the database or an inventory administrator), so no one approves their own access by writing a policy ([#93](https://github.com/AdCodicem/grant/issues/93)); anti-forgery and secure cookies on the web front end; every five minutes (`Authentication:Session:RefreshInterval`) the session is refreshed at the provider and its roles and groups replaced, so a removed role or group, or a disabled account, stops counting within that interval; a refused or failed refresh ends the session (fail closed), and a session lasts 12 hours at most however active ([#56](https://github.com/AdCodicem/grant/issues/56)); the cookie, which carries the provider's tokens, is encrypted with Data Protection keys kept in the `identity` schema, themselves encrypted at rest with an RSA certificate the platform provides, without which Grant does not start outside development: a copy of the database or of its backups does not decrypt sessions ([#57](https://github.com/AdCodicem/grant/issues/57)) |
| 12 | Notifications leak, spoof or are forged: a request's reason or a comment reaches the wrong people, a receiver acts on a forged webhook, or a name turns into markup in an email | Low, medium | Recipients come from the database's owners and the people directory only, never from a request; the requester never hears of their own submission, no one of what they did; emails are plain text, so no name, reason or comment becomes markup (a mail reader may still show a URL in a reason or a comment as a link: a residual risk, below); webhooks go only to the endpoint the operator configured, over HTTPS, without following redirects, signed with HMAC-SHA256 under the operator's secret (Standard Webhooks), with a timestamp that receivers check against replays and an identifier that lets them drop duplicates; the SMTP password and the webhook secret come from the platform's secret store, are never logged and never reach the outbox; the webhook URL, a receiver's only credential when it checks no signature, is never logged either (traces exported over OTLP record the address of outgoing calls); SMTP credentials are refused without TLS; a delivery's last error keeps the exception's message, never the message's content |
| 13 | A caller forges the client address in the audit trail, or a scheme that changes the sign-in redirect or the cookie's `Secure` flag | Medium, medium | `X-Forwarded-For` and `X-Forwarded-Proto` are honored only from the proxies and networks the operator lists in `ForwardedHeaders` (none by default), validated at startup, and replace whatever `ASPNETCORE_FORWARDEDHEADERS_ENABLED` would trust; the chain is walked back only while the sender is a trusted proxy, so an address a caller writes itself ahead of the proxy's is never the one recorded; integration tests show a forwarded address from an unknown sender ignored ([#123](https://github.com/AdCodicem/grant/issues/123)) |
| 14 | Audit trail exhaustion, denial of service through refused calls: a client that is not signed in repeats calls that are refused, or forged sign-in callbacks, so that each takes a pooled connection and waits on the chain's single lock, exhausting PostgreSQL's connections for every user and filling the trail with records kept 13 months | Medium, medium | Clients that are not signed in are limited per address (`RateLimiting:Anonymous`, 100 calls a minute by default, validated at startup) on `/api`, `/bff` and the OpenID Connect callbacks, before authorization runs: past the limit they get `429`; signed-in users are not limited; a refused call from a client that is not signed in (`401`) and a call the limiter refused (`429`) touch no database: each replica counts them in memory and records one `security.call.refused` per address and reason every `Audit:CountInterval` (a minute), with the count, and past 10,000 addresses one record for the others, so appends stay bounded whatever the number of calls or addresses; an append waits 15 seconds at most for the chain's lock (`lock_timeout`), then fails, so a burst cannot hold connections indefinitely; a signed-in user's refusals are still recorded one by one; integration tests show a burst answered `429` past the limit, two counted records, and a signed-in user served during it ([#106](https://github.com/AdCodicem/grant/issues/106)) |

## Attack surface and critical paths

Every way untrusted input reaches code that runs with someone's privileges.

| Entry point | Input | Runs with | Critical path and protection |
| --- | --- | --- | --- |
| HTTP API and React front end | Requests, tokens, request and approval payloads, SQL text submitted by users | Grant's service identity | Authentication on every endpoint, server-side authorization, input validation, CodeQL and the .NET security analyzers |
| Reverse proxy headers (M03 review) | `X-Forwarded-For` and `X-Forwarded-Proto` on any call | The audit's client address, the sign-in redirect's scheme, the session cookie's `Secure` flag | Read first in the pipeline, and only from a sender listed in `ForwardedHeaders:KnownProxies` or `ForwardedHeaders:KnownNetworks`, empty by default, each value validated at startup; walked back through trusted proxies only, so the recorded address is the first one no trusted proxy vouches for ([#123](https://github.com/AdCodicem/grant/issues/123)) |
| Connections to target databases (Inventory's connection check, M01) | The host, port and catalog an inventory administrator registered; the server's answers and errors | Grant's privileged credential for that server | Administrators only (`inventory.write`); connection strings built by the drivers' builders, never by concatenation; the credential only for a host and port its secret names (`secret-not-allowed` otherwise, the credential unread), compared exactly, with no name resolved ([#54](https://github.com/AdCodicem/grant/issues/54)); always TLS, validated unless the secret trusts the server, on both engines ([#55](https://github.com/AdCodicem/grant/issues/55)); on PostgreSQL SCRAM only, with channel binding where the server offers it, so no server gets the password itself; no pooling, 10-second timeouts; the browser gets an outcome and the server's version, never the server's error, which goes to the logs; the check opens no connection unless a secret names the host, but an entry without a port lets an administrator probe every port of that host: name ports, and restrict Grant's egress to the database networks. Whoever controls a server a secret names, or its name in DNS, still receives the credential: SQL Server's login only obfuscates it inside the TLS session, and a trusted certificate is not validated |
| Session refresh at the identity provider (M02) | The provider's token and userinfo answers, its discovery document and signing keys | The client's secret and each user's refresh token | Only the configured authority's endpoints, over the authentication handler's HTTP client; the new ID token validated as at sign-in (issuer, audience, lifetime from `TimeProvider`, the signature when it has one: it comes straight from the provider over TLS) and its subject, like the userinfo answer's, must be the session's own, or the session ends; no `scope` sent, so a refresh never widens the grant; any failure ends the session; tokens never logged |
| Notification dispatcher (M02) | The outbox, written by Grant in the transaction of each change; the SMTP server's and the webhook endpoint's answers | Grant's service identity, the SMTP account, the webhook secret | Only the server and the endpoint the operator configured, validated at startup (an HTTPS endpoint, a `whsec_` secret of 24 to 64 bytes, a sender address); STARTTLS required by default and certificates validated; answers read only for their status; the policy changes the inventory causes reach the outbox through Inventory's events, each recorded in `access.processed_events` in the transaction of its notification, so a second delivery announces nothing; each delivery leased against its row version, so two replicas do not send it at once; retried with growing waits, then given up and logged after `Notifications:MaxAttempts`; sent notifications deleted after `Notifications:Retention` |
| Audit streams to a SIEM (M03) | The audit records, written by Grant; the webhook endpoint's status, the Syslog collector's TLS handshake | Grant's service identity, the stream's webhook secret, the Syslog client certificate | Only the endpoint and the collector the operator configured, validated at startup (an HTTPS endpoint and a `whsec_` secret of 24 to 64 bytes; a port, a transport, certificate paths only with TLS); TLS by default with the collector's certificate validated against its host name, plain TCP only when the operator sets it; webhook redirects not followed; answers read only for their status, nothing read from the collector; one replica sends a stream at a time, under an advisory lock; a failure logs the exception's type and message, never the record, the URL or a secret; a stream behind by more than `Audit:Streams:LagWarning` shows on the readiness check, and holds back the purge rather than lose a record |
| Container image (`container.yml`) | Base images and packages | The build job, with no write token | Base images pinned by digest, Grype scan blocking critical and high findings, provenance, SBOM and attestation |
| Pull requests (`ci.yml`, `lint.yml`, `codeql.yml`) | Untrusted code, titles, branch names | A read-only token, no secret | No `pull_request_target`; untrusted values through `env:` only; zizmor, CodeQL and dependency review; `gate` required before merge |
| Weekly link check (`links.yml`) | The external pages the documents cite | A read-only token (`contents: read`), no secret | Schedule and manual dispatch only; lychee reads pages and runs nothing from them; a failure only notifies the maintainer |
| Release (`release.yml`) | A dispatch on `main` | The release App and registries' OIDC, after approval | Builds in a credential-free job; digests checked; approval in `release`; attestations; immutable releases |
| Renovate | Package registries' metadata | The Renovate App | Three-day release age, required checks before its merges, dependency review |

## Residual risks

- A solo maintainer reviews their own changes: the required checks are the
  only second opinion until a second maintainer joins.
- A secret goes to every server its `Hosts` entries name: whoever can answer
  for one of those names (its DNS records, an address on its network, or, with
  `TrustServerCertificate`, the path to it) can receive the credential. Bind a
  secret to the names of its own servers only, validate certificates in
  production, and restrict Grant's egress to the database networks.
- A PostgreSQL server Grant connects to (one a secret names, or, with
  `TrustServerCertificate`, whoever is on the path to it) chooses SCRAM's
  iteration count, and the key derivation cannot be interrupted: a huge count
  holds a CPU core of Grant's host past the check's timeout. Validate
  certificates in production.
- A role or group removed at the provider still counts for up to
  `Authentication:Session:RefreshInterval` (five minutes by default), and a
  session ended at the provider lasts as long in Grant. A provider that refuses
  a reused refresh token without a grace period can end a session when two
  requests refresh it at once.
- Every signed-in user can read the people directory (names, emails and
  subjects of the people who signed in), so that screens show and pick people
  by name.
- In development, without `DataProtection:Certificate:Path`, the session keys
  are stored in Grant's database in clear.
- A requester writes their reason, and an owner their comment, freely: a mail
  reader may show a URL in them as a link, in an email that comes from Grant.
- Traces exported over OTLP record the address of every outgoing call, the
  webhook URL included: protect the trace backend as the secret store when the
  receiver checks no signature.
- A database superuser, or a host running under the schema's owner, can set
  the audit trail's triggers aside and rewrite the chain from any record on:
  the integrity check then still passes. Copies streamed to a SIEM as records
  are written (`Audit:Streams`) are the evidence that survives it, once the
  operator configures a stream; signed
  checkpoints kept outside Grant are left for later. Run the host under its own
  role, as the deployment guide shows.
- Syslog has no acknowledgment, so its stream is not at least once: a record
  counts as sent once written to the connection, which only means the
  operating system took it. A collector that stops reading, then fails or
  drops the connection, loses everything it had not read, up to a whole run
  (`Audit:Streams:BatchSize`, 100 records by default), and Grant's cursor has
  already moved past it: the records stay in Grant's trail, but the SIEM's copy
  has a gap, which shows in `metadata.sequence`. The webhook stream, answered
  per record, is at least once. Over plain TCP, which the
  operator must choose, the records cross the network in clear. A stream that
  stays down holds back the retention purge, so the trail grows past
  `Audit:Retention` until it catches up.
- The host's role may call the purge with any cutoff: the database keeps the
  90 days before the newest record whatever it asks, and logs the purge, but a
  compromised host can still erase older records early. A record the host
  dates in the future moves that floor: it stays in the trail, as evidence.
- Any host within a trusted proxy network (`ForwardedHeaders:KnownNetworks`)
  can write the client address the audit trail records, and the scheme Grant
  believes: list the proxies themselves, or the narrowest network that holds
  them.
- A reclassified environment, or a database moved to an environment of
  another kind, is announced as a policy change from the inventory's events,
  within seconds of the change: Access reads which databases follow their
  kind's policy when it hears of it, so a database moved out of an environment
  before its reclassification is relayed is not counted among its databases
  (#94).
- The rate limiter keys on the client address: clients behind one NAT, or
  behind a proxy not listed in `ForwardedHeaders`, share one budget, and an
  attacker with many addresses gets one budget each. Its windows run on the
  system clock. A signed-in user is not limited, and each of their refusals
  (`403`) is still appended one by one. Counted refusals live in the replica's
  memory until written: a replica that crashes loses up to one interval of
  them, and a counted call is served even when the trail cannot be written.
- The application's own controls (rows 7 to 11) are design goals while the
  application is being built; each is reviewed again when the component that
  implements it lands, with `/security:harden`.
