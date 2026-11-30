# 3. Positioning: the whole access loop, self-hosted, on two paths

Date: 2026-11-30

## Status

Accepted

## Context

The market study (milestone M00) compared the tools that govern access to
database servers ([landscape](../research/landscape.md)), the people who
request, approve, run and check that access ([users](../research/users.md)),
and what SOC 2, ISO 27001, PCI DSS and GDPR require of it
([compliance](../research/compliance.md)). What it found:

- **No self-hosted, permissively licensed tool covers the whole loop**:
  request, approval by someone else, a time-bound grant on the database
  itself, automatic revocation, and an audit that ties the approval to the
  statements run. Just-in-time platforms grant and revoke but are SaaS and
  record nothing inside the session; proxies record and block statements but
  keep approvals in their enterprise tiers; the open-source SQL consoles hold
  static credentials ([landscape, Gaps](../research/landscape.md#5-gaps)).
- **Bytebase, the closest competitor, covers almost every candidate scope**
  (web SQL editor, just-in-time access, approvals, SQL review rules, schema
  changes, masking), but it reaches databases through one shared service
  credential: users get no database account and cannot use their own clients.
  Self-hosters choose between a Community edition capped at 20 users and 10
  instances and an Enterprise edition, on quote, that holds just-in-time
  access, approvals, SSO, the audit log and masking; the code that enforces
  the plans is not MIT-licensed
  ([landscape, Bytebase](../research/landscape.md#2-bytebase-in-depth)).
- **SQL Server is the least covered engine**: cloud IAM authentication,
  OpenBao and several consoles leave it out
  ([landscape](../research/landscape.md#5-gaps)).
- **What users ask for most**: one identity per person instead of shared
  credentials, a searchable record of who ran which statement, time-bound
  access approved lightly, and open source without an SSO paywall. The
  maintainer's own account adds a bastion with two seats and a ticket queue,
  rules changed without notice, dangerous statements run in production, and
  agents that should act with a subset of their user's rights
  ([users](../research/users.md)).
- **What every framework requires**: access approved by someone other than the
  requester, removed when it is no longer needed, and an append-only record of
  privileged activity. Recording each user's statements is required only by
  regulated buyers (PCI DSS requirement 10); no framework names statement
  policies, masking is named only for card numbers and as pseudonymization,
  and schema changes are change control that CI already covers
  ([compliance, Conclusions](../research/compliance.md#conclusions)). With
  one database account per person, the engine's own audit can tie statements
  to that person without a gateway (an assumption the compliance research
  marks as such).

The maintainer settled four choices on 2026-11-30: two access paths rather than
a protocol proxy or a web editor alone; native access before the editor;
schema change review excluded and masking left open; secret managers and cloud
identity as backends after Grant's own accounts, and Oracle at the end.

## Decision

**Who Grant is for.** Small and mid-sized teams (roughly 10 to 200 developers,
few or no DBAs) that self-host and must give developers production access they
can justify to an auditor; regulated enterprises second, for whom it adds the
statement record and the engines they run.

**What Grant does.** It runs the whole access loop on the database servers it
governs, on two paths:

1. **Native access.** An approved request becomes a database account of the
   requester's own, with only the granted rights, created when the grant
   starts and dropped when it ends. People keep psql, SSMS, DBeaver or their
   IDE. What they run is recorded by the engine's own audit (pgaudit, SQL
   Server Audit), which Grant collects and ties to the grant; nothing is
   blocked on this path.
2. **Governed statements.** A web SQL editor and an MCP server for AI agents
   run statements through Grant, which checks them against statement
   policies (no `UPDATE` or `DELETE` without `WHERE`, no DDL outside
   migrations, read-only by default, and the rules the policy inventory
   adds) before they reach the database, and records each one. A
   database owner may reserve risky rights, such as writes in production, to
   this path. An agent acts with a subset of its user's rights, for a time.

Approval is light where risk is low: rules per database and environment can
approve a request on their own (read-only outside production, for example),
and every rule change is announced to the people it affects.

**What it supports.** PostgreSQL and SQL Server first, then MySQL and MariaDB,
then Oracle, on-premises or as managed cloud services. Any OpenID Connect
provider signs users in (Entra ID and Keycloak are the targets tested first).

**What comes first.** The native loop: inventory, requests and approvals, the
audit trail, short-lived accounts. Then the engines' statement audit and
break-glass access, then statement policies, the editor and agents, then
secret managers and cloud identity as backends, then more engines
([roadmap](../roadmap.md)).

**What Grant leaves to others.**

- Schema change review: migrations reviewed in pull requests (EF Core,
  Flyway, Liquibase, Atlas, Bytebase) already do it; Grant only enforces "no
  DDL outside migrations" as a policy.
- Being a wire-protocol proxy: native clients connect to the database
  directly; a proxy stays an open question.
- Storing secrets: Grant hands a generated password to its user once and
  keeps no copy; its own privileged credentials come from configuration, then
  from a secret manager.
- Signing users in: an external OpenID Connect provider does it, with its MFA.
- Data masking: an open question until regulated users ask for it.

## Consequences

- Grant's first release solves a whole problem that no free tool solves, on
  the engine others neglect, without asking users to change clients.
- Grant needs a privileged account on every server it governs, and a
  compromise of Grant reaches them all: the security assessment must treat
  that credential as Grant's crown jewel before M04 ships.
- On the native path, a dangerous statement is recorded, not prevented; the
  protection is the narrower right, the expiry and the governed path for
  risky writes. The documentation must say so plainly.
- Statement policies need a parser per SQL dialect, a significant piece of
  work and a source of false positives; the policies milestone starts with an
  inventory of rules and of parsers.
- The French administration guidance (ANSSI) puts any relay that carries
  administration sessions in an administration zone, out of reach of office
  workstations ([compliance, France](../research/compliance.md#france-anssi-acpr-eba)):
  the editor and MCP path must be deployable apart from the request and
  approval screens, which the Console milestone (M08) settles.
- The engines' native audit differs per engine and per cloud (pgaudit on RDS,
  SQL Server Audit to files or CloudWatch): collecting it is a milestone of its
  own.
- Grant becomes a SQL client for its editor, which `CLAUDE.md` and the
  architecture said it was not; both are updated with this record.
- The modules change: Inventory, Access, Audit and Credentials stay; a
  Policies module and a Console module (the editor and the MCP server) come
  with their milestones.

## Rejected alternatives

- **A wire-protocol proxy for every client**: it would enforce policies
  everywhere, but means parsing the PostgreSQL and TDS protocols, terminating
  TLS and sitting in the path of every connection, before any user has asked
  for more than recording.
- **A web editor only, like Bytebase**: simpler, but it competes with Bytebase
  where Bytebase is strongest and drops the native clients users prefer.
- **Editor and policies first**: it would address dangerous statements sooner,
  but delays the loop that no free tool covers and that every framework
  requires.
