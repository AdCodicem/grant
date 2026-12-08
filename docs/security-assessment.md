# Security assessment

The most likely and most damaging security problems for this project, and
what addresses each. Reviewed at each minor release and whenever a new kind of
component or external interface is added. Last review: 2026-12-08 (each
secret bound to its servers, every PostgreSQL check encrypted and SCRAM only,
closing the M01 review's #54 and #55).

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
| 10 | Audit trail tampering or loss | Low, high | Append-only audit records, written before the action they describe completes; the audit store is not writable through the application's normal paths |
| 11 | Account takeover of a Grant user, or a forged approval | Medium, high | Authentication delegated to an identity provider with multi-factor authentication; approvals bound to an identity other than the requester's; anti-forgery and secure cookies on the web front end |

## Attack surface and critical paths

Every way untrusted input reaches code that runs with someone's privileges.

| Entry point | Input | Runs with | Critical path and protection |
| --- | --- | --- | --- |
| HTTP API and React front end | Requests, tokens, request and approval payloads, SQL text submitted by users | Grant's service identity | Authentication on every endpoint, server-side authorization, input validation, CodeQL and the .NET security analyzers |
| Connections to target databases (Inventory's connection check, M01) | The host, port and catalog an inventory administrator registered; the server's answers and errors | Grant's privileged credential for that server | Administrators only (`inventory.write`); connection strings built by the drivers' builders, never by concatenation; the credential only for a host and port its secret names (`secret-not-allowed` otherwise, the credential unread), compared exactly, with no name resolved ([#54](https://github.com/AdCodicem/grant/issues/54)); always TLS, validated unless the secret trusts the server, on both engines ([#55](https://github.com/AdCodicem/grant/issues/55)); on PostgreSQL SCRAM only, with channel binding where the server offers it, so no server gets the password itself; no pooling, 10-second timeouts; the browser gets an outcome and the server's version, never the server's error, which goes to the logs; the check opens no connection unless a secret names the host, but an entry without a port lets an administrator probe every port of that host: name ports, and restrict Grant's egress to the database networks. Whoever controls a server a secret names, or its name in DNS, still receives the credential: SQL Server's login only obfuscates it inside the TLS session, and a trusted certificate is not validated |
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
- The application's own controls (rows 7 to 11) are design goals while the
  application is being built; each is reviewed again when the component that
  implements it lands, with `/security:harden`.
