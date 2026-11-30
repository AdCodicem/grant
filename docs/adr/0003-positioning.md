# 3. Positioning: the whole access loop, self-hosted, on two paths

Date: 2026-11-30

## Status

Accepted

Corrected on 2026-11-30 by the milestone's adversarial review
([M00 review](../reviews/M00.md)): the context, the consequences and the
reasons given for the rejected alternatives now match the research; the
decision is unchanged.

## Context

The market study (milestone M00) compared the tools that govern access to
database servers ([landscape](../research/landscape.md)), the people who
request, approve, run and check that access ([users](../research/users.md)),
and what SOC 2, ISO 27001, PCI DSS and GDPR require of it
([compliance](../research/compliance.md)). What it found:

- **No self-hosted, permissively licensed tool covers the whole loop**:
  request, approval by someone else, a time-bound grant on the database
  itself, automatic revocation, and an audit that ties the approval to the
  statements run. Just-in-time platforms grant and revoke but are SaaS (an
  assumption for some of them) and, on the pages read, record nothing inside
  the session; proxies record and block statements but keep approvals in their
  enterprise tiers. Free, permissively licensed consoles come closest: CloudDM
  (Apache-2.0) and Kviklet (MIT) cover requests, approval, time-limited access
  and, for Kviklet, a statement record tied to the request, but in their own
  web editor and through a credential they hold, so no requester gets a
  database account of their own
  ([landscape, Gaps](../research/landscape.md#5-gaps)). That account, used
  from the requester's own client, is what sets Grant apart.
- **Bytebase, the reference competitor, covers almost every candidate scope**
  (web SQL editor, just-in-time access, approvals, SQL review rules, schema
  changes, masking), but it reaches databases through one shared service
  credential: users get no database account and cannot use their own clients.
  Self-hosters choose between a Community edition capped at 20 users and 10
  instances and an Enterprise edition, on quote, that holds just-in-time
  access, approvals, SSO, the audit log and masking; the code that enforces
  the plans is not MIT-licensed
  ([landscape, Bytebase](../research/landscape.md#2-bytebase-in-depth)).
- **SQL Server is covered less than PostgreSQL and MySQL, and Oracle less
  still**: AWS and Google Cloud IAM authentication, OpenBao and Yearning leave
  both out, and no permissively licensed, self-hosted tool gives approved,
  per-user SQL Server access to native clients such as SSMS (an assumption the
  landscape marks as such) ([landscape, Gaps](../research/landscape.md#5-gaps)).
  The only first-hand account runs SQL Server ([users](../research/users.md)).
- **What users ask for most**: one identity per person instead of shared
  credentials, a searchable record of who ran which statement, time-bound
  access approved lightly, and open source without an SSO paywall. Guardrails
  against dangerous statements are rated as strongly, from incidents in
  production, but free substitutes exist (pg-safeupdate, MySQL safe-updates)
  and parsing statements is best effort
  ([users, 4.2](../research/users.md#42-statement-policies-strong)). The
  maintainer's own account adds a bastion with two seats and a ticket queue,
  rules changed without notice, and agents that should act with a subset of
  their user's rights ([users](../research/users.md)).
- **What every framework requires**: access approved by someone other than the
  requester, removed when it is no longer needed, and a record of each
  request, approval and grant, protected from alteration where ISO A.8.15,
  PCI DSS 10.3 and DORA apply. Recording each user's statements is required
  only by regulated buyers (PCI DSS requirement 10, DORA, HIPAA); the CNIL
  recommends it to companies in France. No framework names statement
  policies; masking is named by PCI DSS 3.4.1 for card numbers, by ISO 27001
  A.8.11 according to the access policy and by GDPR as pseudonymization, and
  is often met in the application or the database (an assumption)
  ([compliance, Conclusions](../research/compliance.md#conclusions)). Schema
  changes are change control, which migrations reviewed in pull requests
  already serve ([users, 4.4](../research/users.md#44-schema-change-review-weak)).
  With one database account per person, the engine's own audit can tie
  statements to that person without a gateway (an assumption the compliance
  research marks as such).
- **Break-glass and backends**: once standing access goes, people need an
  emergency path ([users, 4.6](../research/users.md#46-break-glass-access-moderate));
  HIPAA requires an emergency access procedure, DORA names emergency access,
  and PCI DSS allows shared or system accounts only by a time-limited exception
  ([compliance](../research/compliance.md#what-only-regulated-buyers-require)).
  Secret managers and cloud identity issue or accept credentials but decide
  nothing, and revoke with a lag (up to 60 minutes for Entra tokens): they are
  backends Grant can drive, not competitors
  ([landscape, 3.4](../research/landscape.md#34-secret-managers-and-cloud-native-identity));
  operators ask for AWS Secrets Manager and IAM authentication
  ([users, 3.3](../research/users.md#33-operators-dbas-sres-platform-engineers)).
- **Segment**: the study was framed with the maintainer for small and
  mid-sized self-hosting teams first, regulated enterprises second. The
  research supports the first segment's demand (priced out of Teleport and
  StrongDM, wanting open source and SSO without a sales call), but who decides
  there is an assumption, and the only first-hand account and the strongest
  legal drivers (DORA, PCI DSS, the ACPR) are regulated
  ([users, Segments](../research/users.md#2-segments)).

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
then Oracle, on-premises or as managed cloud services. PostgreSQL because most
practitioner sources run it and 24 of the 29 compared tools support it (an
assumption on demand,
[users, open question 6](../research/users.md#6-open-questions)); SQL Server
for the reasons above. Any OpenID Connect provider signs users in (Entra ID
and Keycloak are the targets tested first).

**What comes first.** The native loop: inventory, requests and approvals, the
audit trail and short-lived accounts, closed by the engines' statement audit,
which ties what was run to the grant. Then break-glass access, then statement
policies, the editor and agents, then secret managers and cloud identity as
backends, then more engines ([roadmap](../roadmap.md)).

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

- Once the engines' statement audit ships (M05), Grant closes the whole loop,
  which no permissively licensed, self-hosted tool does. Before that, it
  already gives what free tools offer only in a browser console (Kviklet,
  CloudDM, Yearning) or under Teleport Community's size cap: an approved,
  time-bound database account of one's own, used from one's own client, on
  SQL Server as on PostgreSQL.
- Developers in small teams often have broad access today and may resist
  anything slower than the shared password they use (an assumption of the
  users research): light approval rules are what keeps them, and whether they
  accept the wait is open
  ([users, open questions 1 and 4](../research/users.md#6-open-questions)).
- Grant needs a privileged account on every server it governs, and a
  compromise of Grant reaches them all: the security assessment must treat
  that credential as Grant's crown jewel before M04 ships.
- On the native path, a dangerous statement is recorded, not prevented; the
  protection is the narrower right, the expiry and the governed path for
  risky writes. The documentation must say so plainly.
- Statement policies need a parser per SQL dialect, a significant piece of
  work and a source of false positives; the policies milestone starts with an
  inventory of rules and of parsers.
- The French administration guidance (ANSSI PA-022, read in its 2018 English
  version; the 2021 French version was not read) puts any relay that carries
  administration sessions in an administration zone, out of reach of office
  workstations ([compliance, France](../research/compliance.md#france-anssi-acpr-eba)).
  The compliance research infers from it, as an assumption, that the editor
  and MCP path must be deployable apart from the request and approval
  screens, which the Console milestone (M08) settles.
- The engines' native audit differs per engine and per cloud (pgaudit on RDS,
  SQL Server Audit to files or CloudWatch): collecting it is a milestone of its
  own.
- Grant becomes a SQL client for its editor, which `CLAUDE.md` said it was
  not; `CLAUDE.md` and `docs/architecture.md` are updated with this record.
- The modules change: Inventory, Access, Audit and Credentials stay; a
  Policies module and a Console module (the editor and the MCP server) come
  with their milestones.

## Rejected alternatives

- **A wire-protocol proxy for every client**: it would enforce policies
  everywhere, but means parsing the PostgreSQL and TDS protocols, terminating
  TLS and sitting in the path of every connection, which operators fear as a
  single point of failure and a lock-in
  ([users, 3.3](../research/users.md#33-operators-dbas-sres-platform-engineers),
  [4.3](../research/users.md#43-sql-editor-or-query-gateway-moderate)); whether
  teams would accept a tool in the data path stays open
  ([users, open question 7](../research/users.md#6-open-questions)).
- **A web editor only, like Bytebase**: simpler, but it competes with Bytebase
  where Bytebase is strongest and drops the native clients users prefer.
- **Editor and policies first**: it would address dangerous statements sooner,
  but delays the access requests, approvals, expiry and record of grants that
  every framework requires, and the per-person database account that no
  permissively licensed, self-hosted tool provides.
