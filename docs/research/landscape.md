# Landscape of database access governance tools

Date: 2026-11-30

Deliverable of milestone M00, slice 1 ([M00](../milestones/M00.md)).

## 1. Purpose and method

**Purpose.** Know what existing tools already do about governing access to
production database servers, and what they leave open, so that Grant's
positioning (slice 4) rests on evidence. The question for each tool is the
same: who may connect to which database, with which rights, for how long,
approved by whom, and what is recorded.

**Scope.** Database features only. A tool from a wider family (PAM, identity
governance, secret management) is described only for what it does with
databases. Engines considered: PostgreSQL, SQL Server, MySQL and MariaDB,
Oracle, and their managed cloud offerings (RDS and Aurora, Azure SQL and Azure
Database for PostgreSQL and MySQL, Cloud SQL). Segments: small and mid-sized
teams that self-host first, regulated enterprises second.

**Grid.** Every tool is described on the grid of
[M00, Design](../milestones/M00.md#design): engines, access path (request,
approval, just-in-time, standing), credential model (static, dynamic,
identity-based, proxied), what is recorded, deployment, license, price for a
small team (about 20 users and 10 databases), and segment. The issue adds four
columns: statement policies, SQL editor or query gateway, schema change review,
and masking.

**Sources and dates.** Desk research only: vendor documentation, pricing pages,
license files, changelogs, GitHub repositories and issues, press releases, and a
few third-party listings. **Every link in this document was read on
2026-11-30.** Sources marked *(search excerpt)* in [section 6](#6-sources) were
read only as a search-engine excerpt, not opened, and carry less weight. The
four acquisitions in [section 5](#5-gaps) rest on such excerpts; each was
reported by several outlets in the same search, and the acquirers' own pages
confirm three of them [AP1], [C2], [CY2]. The
claims the conclusions lean on most (the four acquisitions, Bytebase's
editions, limits and license, Teleport's Community terms, Hoop.dev's free tier,
Vault's license against OpenBao, Liquibase Community's license) were re-checked
against the primary page the same day; [section 1.1](#11-corrections-made-on-re-check)
lists what that changed.

**Conventions.** A statement no page confirms is marked **Assumption**. A
question no page answered says **unknown**. Prices are those published by the
vendor unless the cell says *third party*. No price or feature is inferred.
Abbreviations in tables: PG PostgreSQL, MS SQL Server, MY MySQL and MariaDB,
OR Oracle, JIT just-in-time, CE Community Edition, EE Enterprise Edition.

**What could not be read.**

- Reddit refused automated fetches, and searches limited to it returned no
  Bytebase threads; GitHub Discussions is disabled on `bytebase/bytebase`; G2
  has too few Bytebase reviews to use [B53].
- Pricing pages: `dbeaver.com/pricing` returned 404, `formal.ai/pricing` 404,
  `opal.dev/pricing` is a demo form, Teleport's pricing guide has no rates,
  Bytebase Cloud's Pro price is not published.
- Product pages: the CyberArk SIA database page returned 404,
  `archerydms.com` returned 403, `symops.com` rendered no content, the Apono
  docs overview had no detail.
- HashiCorp's license FAQ rendered its questions without answers; the Vault
  `LICENSE` file was read instead [V3].
- No interview or survey: users' needs are slice 2 (`docs/research/users.md`).

### 1.1 Corrections made on re-check

- **Liquibase Community** may be used in production: the FSL announcement's
  FAQ says so explicitly; the restriction is on competing commercial use, such
  as offering it as a managed service [L2]. Earlier notes had reported a FAQ
  answer forbidding production use; that does not hold.
- **Vault** under BUSL-1.1 names IBM as licensor; internal production use is
  allowed, a paid offering that competes with IBM's is not, and each version
  converts to MPL-2.0 four years after publication [V3]. IBM closed the
  HashiCorp acquisition on 2025-02-27 [V4].
- **Microsoft Entra PIM**: P2 ($10 per user per month) includes only "select
  PIM capabilities"; full PIM comes with Entra ID Governance ($7, listed
  standalone) [MS5]. That Governance requires P1 is an **Assumption** the page
  does not state.
- **Cyral (Varonis)**: the Varonis page does not say the product is SaaS;
  deployment is now **unknown** [CY2].
- **Delinea and StrongDM**: announced 2026-01-15, closed 2026-03-05 [D1], [D8].
- **OpenBao** governance: the repository states community open governance with
  OpenSSF-hosted lists; it does not itself name the Linux Foundation as owner
  [OB2]. The claim is narrowed accordingly.
- **Bytebase**: the license page states a 20-user Community limit but no
  instance limit; the 10-instance limit comes from the pricing page only
  [B3], [B4]. Bytebase Cloud subscriptions are paid by card and can be canceled at
  any time, unlike self-hosted Enterprise [B3].
- Confirmed unchanged: Palo Alto Networks closed CyberArk on 2026-02-11, and
  CyberArk's platform is now marketed as Idira [C1], [C2]; 1Password announced
  Apono on 2026-06-15, terms undisclosed [AP2]; Varonis announced Cyral on
  2025-03-17 [CY1]; Teleport's Community terms [T2]; Hoop.dev's free tier
  [H3]; OpenBao's engine list and MPL-2.0 license [OB1], [OB2].

### 1.2 Changes made by the M00 review

The milestone's review ([docs/reviews/M00.md](../reviews/M00.md)) re-read
Bytebase's pricing, license and access pages [B3], [B4], [B5], [B6], [B7],
[B11], [B14], [B20], [B27] and Teleport's feature matrix [T2] on 2026-11-30;
they still say what this document cites them for. It changed:

- **Kviklet** added to [section 3.1](#31-database-devops-and-governed-sql-clients),
  the summary table and the gaps; the users research relied on it, the grid
  did not compare it [K1], [K2], [K3].
- **SQL Server coverage**: SQL Server is covered less than PostgreSQL and
  MySQL, but Oracle is the least covered engine by the summary table's own
  count; the paragraph in [section 5](#5-gaps) now says so.
- **Summary table**: "Records statements" is `Y` only where section 3 names
  statements, queries or commands (Apono, CloudDM, QueryPie and Cyral move to
  `?`), and the legend says which cells come from an **Assumption**.
- **Gaps 1, 2 and 9** and the prose of
  [section 3.3](#33-just-in-time-access-platforms) take Kviklet and CloudDM
  into account and keep the markers of the tables.

## 2. Bytebase in depth

Bytebase is the reference competitor. It presents itself as a platform for
governing how teams and AI agents access and change databases, with three
pillars (change management, access control, compliance) and an MCP server
[B1]. Version 3.25.0 was current when read [B46]. The `bytebase/bytebase` repository had
14,758 stars [B6].

### 2.1 Editions, price, limits

| | Community | Pro | Enterprise |
|---|---|---|---|
| Where | Self-hosted and Cloud [B5] | **Cloud only**; existing self-hosted Pro licenses grandfathered [B4], [B5] | Self-hosted; "coming soon" on Cloud [B5] |
| Price | Free [B2] | Not on the pricing page [B2]; per-user billing on Cloud [B8]; $20 per user per month *(third party)* [B9] | Quote only, yearly, no mid-year cancellation, 14-day trial [B3] |
| Users | Up to 20 [B3], [B4] | No cap since 3.17.0 [B48] | Custom [B3] |
| Instances | 10 [B3] | 10 *(third party)* [B9] | Custom [B3] |
| Support | GitHub issues [B3] | unknown | SLA; HA, onboarding, MSA, HIPAA BAA add-ons [B3] |

Features by edition, from the pricing page [B2], [B3]:

- **Community**: schema version control and GitOps, declarative migration,
  schema compare and sync, pre-deployment SQL review ("200+" rules), rollout
  policy, changelog, web SQL editor with query history and admin mode, data
  export, built-in users and roles, Terraform provider, SSL, SSH tunnels and
  cloud IAM authentication for Bytebase's own connection, MCP server.
- **Enterprise only**: JIT access, approval workflow, risk assessment, dynamic
  masking, data classification, SSO (OAuth2, OIDC, LDAP), audit log, 2FA and
  sign-in policies, SCIM, custom roles, user groups, external secret managers,
  environment tiers, batch query, high availability as an add-on.

**Price for a small team.** Twenty users on ten instances fit Community exactly,
but without SSO, audit, approvals or JIT; one more user or instance, or any of
those features, means a quoted Enterprise contract [B3]. The only self-serve
paid plan is Pro, on Cloud, which reaches only publicly reachable databases from
a single US region [B42], [B5].

### 2.2 License

The repository is MIT except files in directories named `enterprise` and any
code that controls feature, permission, role and plan enablement, which fall
under `LICENSE.enterprise` [B6]. That license allows development and testing,
requires an Enterprise subscription for production use, and forbids copying or
distributing; Bytebase owns modifications [B7]. **Consequence (Assumption):** a
fork cannot legally unlock JIT, approvals, SSO or audit in production, so
Bytebase is open core, not MIT, for every governance feature Grant targets.

### 2.3 Access model

- **One shared service credential.** Bytebase connects to each instance with
  one configured credential; every Bytebase user shares it, the database sees
  one connection, and Bytebase checks each statement against its own
  permissions before sending it [B10], [B11].
- **No database account and no native client.** Engineers get neither database
  credentials nor a direct session [B12]. Access is through the web SQL editor,
  the API or MCP. A request to make Bytebase a database proxy has been open
  since 2025-04 without an answer [B13]. That no wire-protocol path exists
  elsewhere in the product is an **Assumption** from the pages read.
- **Roles.** Workspace and project roles, with permissions such as
  `bb.sql.select`, `bb.sql.dml`, `bb.sql.ddl`, `bb.sql.export` and
  `bb.sql.admin`; a binding can be scoped to databases, schemas or tables and
  can expire [B10]. Direct DDL and DML in the editor is a switch, off by
  default since 3.23.1 [B50]. Custom roles are Enterprise [B2].
- **JIT (Enterprise).** Two kinds of request: a time-boxed project role, or an
  access grant to run one approved read-only statement, optionally unmasked or
  exported, for one hour to seven days; both expire automatically, and the
  audit log ties each query to the role or grant that allowed it [B14].
- **Approval (Enterprise).** Multi-stage flows chosen by conditions on
  environment, project, engine, statement type, affected rows and risk level;
  for GitOps, approval is expected in the pull request [B15]. Since 3.23.0 the
  last editor of a plan cannot approve it by default [B22].
- **Break-glass.** Admin mode lets workspace admins, DBAs or holders of
  `bb.sql.admin` run arbitrary statements in the editor; it is in Community
  [B16], [B2]. The page describes no expiry, notification or after-the-fact
  review, so it is a standing privilege (**Assumption**).
- **Community auto-approves role requests.** An open issue reports that a
  project viewer who requests a role in Community gets it at once, with no
  approver and no expiry [B36].
- **AI agents.** MCP has its own access policy, each agent its own identity,
  and since 3.24.0 agents can request and approve access [B17], [B18].

### 2.4 Statement policies and schema changes

- **SQL review**: rule categories include engine, naming, statement, table,
  schema, column and index; examples are require `WHERE` on `UPDATE` and
  `DELETE` (PG, MS, MY, OR and others), limit affected rows, backward
  incompatible change, require primary key [B19]. Policies apply per
  environment and run on plans in the console, in CI through
  `bytebase-action` and through the API [B20], [B49].
- **Not in the editor (Assumption).** The review overview does not mention the
  SQL editor [B20]; editor control rests on permissions, and writes disguised as
  reads needed DML permission only from 3.23.0 [B22]. No documented way to apply
  a rule such as "no `UPDATE` without `WHERE`" to ad hoc statements was found.
- **Risk levels** (Enterprise) are based on statement type alone and feed the
  approval conditions [B21], [B2].
- **Schema changes**: plan, review, rollout across environments; GitHub, GitLab,
  Bitbucket and Azure DevOps; declarative workflow for PostgreSQL, MySQL in beta
  [B23], [B41], [B49]. All change features have been free in Community since 3.7.1
  [B24]; approval and risk assessment remain Enterprise [B2].

### 2.5 Masking, audit, identity, secret managers

- **Masking (Enterprise)**: applied to SQL editor results by global rules,
  column settings and exemptions [B25], [B2]. It is applied in Bytebase's result
  path, not in the database, so a direct connection with the shared credential
  sees clear data (**Assumption** from the connection model). Classification is
  a JSON file the admin uploads; no automatic discovery was found [B26].
- **Audit (Enterprise)**: queries, admin statements and exports with the
  statement text but no result rows; sign-ins; IAM and resource changes; each
  record with user, IP and status; read-only API calls are not logged [B27].
  Export by API or a stdout JSON stream for a SIEM [B28]. No automatic purge
  [B27]. No integrity protection (hash chain, WORM) is documented
  (**Assumption**: absent). The audit page says Pro and Enterprise, the pricing
  page says Enterprise only; either way Community self-hosters have none
  [B27], [B2].
- **Identity (Enterprise)**: OAuth2, OIDC and LDAP, no SAML listed [B29]; SCIM
  for Entra ID and Okta syncs users and groups, not roles [B30]. Disabling
  self-signup is paywalled, which users called a core admin control [B35].
- **Secret managers (Enterprise)**: Vault, AWS Secrets Manager and GCP Secret
  Manager hold the password of Bytebase's own connection; Azure Key Vault was
  not found [B11], [B31], [B32], [B34].
- **Cloud IAM (Community)**: RDS and Aurora IAM, Cloud SQL and Spanner service
  accounts, Azure SQL with managed identity [B31], [B32], [B33]. All of them
  authenticate Bytebase's service identity; none maps an end user to their own
  database identity (**Assumption** from the setup steps, which create one
  `bytebase` database user).

### 2.6 Engines

About 28 engines, including PG, MS, MY, OR, Aurora, AlloyDB, Spanner, Snowflake,
MongoDB [B43]. Depth varies: SQL review covers MY, PG, OR, MS and a few others;
schema sync covers MY, PG, OR, MS and TiDB [B43], [B18]. The license counts
instances, not engines (**Assumption** from [B4]).

### 2.7 Complaints and direction

Complaints found, with no Reddit or substantive review-site material available:

1. Basic admin and security controls paywalled (self-signup, SSO, audit, 2FA,
   SCIM, groups) [B35], [B2], [B9].
2. Community auto-approves role requests, a path to a permanent project owner
   role [B36].
3. No native-client path [B13].
4. Read approvals came only with Enterprise JIT in 3.16.0 [B37], [B40].
5. HA is Enterprise and the Helm chart cannot run it yet [B38], [B45]; an HA
   license check misfired on cluster replicas [B51].
6. Features removed after adoption: backup and restore [B39].
7. Frequent breaking API and Terraform changes [B40], [B8], [B41]; a burden for
   small teams (**Assumption**).

Direction 2025 to 2026 [B47], [B24], [B40], [B18], [B46]: change management moved into
Community; governance (JIT query and export, export as its own permission)
stayed in Enterprise; AI and agents became the headline (MCP, agents requesting
and approving access, AI SQL review in Enterprise); enterprise operability (HA,
workload identities, SIEM stream, SOC 2); Cloud became multi-tenant with a
per-user Pro plan. A minor release ships about every two weeks.

### 2.8 Where Bytebase leaves room, and where not to compete

All points below are **Assumptions** drawn from the facts above.

Room left:

- Governance features (JIT, approvals, audit, SSO) under a permissive license,
  self-hosted, with no user or instance cap.
- Native clients (psql, SSMS, DBeaver) through per-user, time-boxed database
  identities instead of one shared credential.
- A break-glass flow that expires, notifies and is reviewed afterwards.
- Statement policies applied to ad hoc statements, not only to plans and CI.
- Tamper-evident audit evidence that links a grant to what was done with it.
- A small, stable API for teams that cannot follow biweekly breaking changes.

Not worth competing on: engine breadth (about 28 engines), schema change
management (GitOps, declarative migrations, 200-plus review rules, rollback),
both free in Community. Grant can leave schema changes to Bytebase, Atlas or
Liquibase.

## 3. The other families

The four extra columns are abbreviated in the tables: **Policies** (statement
policies), **Editor** (SQL editor or query gateway), **Schema** (schema change
review), **Masking**. Price is for about 20 users and 10 databases.

### 3.1 Database DevOps and governed SQL clients

| Tool | Engines | Access path | Credentials | Records | Policies | Editor | Schema | Masking | Deployment | License | Price | Segment | Sources |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| Bytebase | PG MS MY OR, cloud, ~28 total | Standing roles; JIT and approval EE | Shared service credential | Statements, no results (EE) | Review rules on plans and CI | Web editor, API, MCP | Yes | EE | Self-hosted; Cloud (public DBs) | MIT plus proprietary gating | Free to 20 users and 10 instances; EE quote | SMB to enterprise | [B2], [B3], [B10], [B42], [B44] |
| CloudBeaver EE | PG MS OR MariaDB, cloud | Standing group permissions | Static, SSO at app and database | Statements, rows affected | unknown | Web SQL client | No | unknown | Self-hosted, offline, AWS image | CE Apache-2.0; EE commercial | From $1,025 per year, user tier unknown | SMB to mid-market (**Assumption**) | [CB1], [CB2] |
| Atlas | PG MY; MS OR in Pro | None; roles as code (Pro) | n/a | Change history | Migration lint | No | Yes, CI lint, drift | No | CLI plus SaaS; air-gapped EE | Core Apache-2.0; Pro commercial | About $6,600 per year (estimate, **Assumption** on target mapping) | Developer teams | [AT1], [AT2] |
| Liquibase | 70+ | None | n/a | Change history, drift | Policy checks on changelogs | No | Yes, pipeline checks | No | CLI in CI | CE FSL-1.1-ALv2; Secure commercial | Quote, services package required | Enterprise | [L1], [L2] |
| Archery | Query: PG MS MY OR; review: MY OR only | Request, multi-level approval | Static, held by platform (**Assumption**) | unknown | goInception rules (MySQL) | Web query | Yes, not PG or MS | **Assumption**: topic exists | Self-hosted | Apache-2.0 | Free | SMB, Chinese-speaking (**Assumption**) | [AR1], [AR2], [AR3] |
| Yearning | PG MY (no MS, no OR) | Request, serial approval, time-bound query grants | Static, held by platform (**Assumption**) | 90-day append-only log | AI precheck, submission gate | Governed queries | Yes | Yes | Self-hosted | AGPL-3.0; commercial too | Free (AGPL) | SMB, Chinese-speaking (**Assumption**) | [Y1] |
| CloudDM | PG MS MY OR and 40 more | RBAC, tickets, temporary grants | Static (**Assumption**) | User activity | Rules warn or block | Web console | Yes, tickets | Scripted | Self-hosted | Apache-2.0 | Free | SMB (**Assumption**) | [CD1] |
| QueryPie ACP | unknown list; PG MY in MCP gateway | Request and approval | unknown | Real-time audit | unknown | unknown | unknown | Yes | Installable CE, Standard, EE | Commercial; CE 5 users | $50 per user per month, 10 minimum: about $12,000 per year | Mid-market to enterprise (**Assumption**) | [QP1], [QP2] |
| Kviklet | PG MS MY MariaDB, MongoDB | Request, approval by others, time-limited sessions; approvals by role EE | One stored credential per connection | Statements, tied to the user and the request | Review rules per connection; no statement rules on the pages read | Web editor; native clients through a proxy (EE, beta, not MS) | No | unknown | Self-hosted (Docker) | MIT; Enterprise code reserved | Free; EE €8 per user per month: €1,600 to €1,920 per year | SMB (**Assumption**) | [K1], [K2], [K3] |

- **CloudBeaver** is a web SQL client with group permissions and a query audit
  trail; no approval or expiry described [CB1].
- **Atlas** and **Liquibase** govern migrations, not access. Liquibase
  Community moved to FSL with 5.0, usable in production, not as a competing
  service, Apache-2.0 after two years [L2].
- **Archery**, **Yearning** and **CloudDM** are open source governed consoles:
  users work in the platform's editor with credentials the platform holds.
  Yearning is the closest functional match (frozen approvals, time-bound query
  grants, append-only audit, masking) but is AGPL and covers PG and MySQL only
  [Y1].
- **Kviklet** (added by the M00 review) is closer still, and permissively
  licensed: MIT except code reserved for its Enterprise edition, self-hosted,
  with requests, approval by others, time-limited sessions, OIDC and LDAP
  sign-in and a record of the statements tied to the user and the request in
  the free edition, on PostgreSQL, MySQL, MariaDB and SQL Server [K1], [K2],
  [K3]. Requests are for connections that map to one database user whose
  password Kviklet keeps: users get no database account of their own [K2].
  Enterprise, €8 per user per month (two months free when billed yearly), adds
  a proxy for the user's own client with a temporary password (PostgreSQL,
  MySQL, MariaDB, in beta), approvals by role, SAML and an MCP server for
  agents [K1], [K2].
- **DataGrip** shares data sources by exporting settings; no permissions or
  audit, so it is out of the grid [DG1].

### 3.2 Access proxies and PAM

| Tool | Engines | Access path | Credentials | Records | Policies | Editor | Schema | Masking | Deployment | License | Price | Segment | Sources |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| Teleport | PG MS MY OR, RDS, Azure SQL, Azure PG, Cloud SQL | RBAC; requests by CLI in CE, full JIT reviews EE | Short-lived certificates; auto-provisioned users (PG MY) | Connections, queries, PG playback | No blocking; object deny rules (PG) | Web sessions PG MY | No (**Assumption**) | No | Self-hosted or cloud | AGPL source; CE binaries free under 100 staff and $10M revenue | Quote; $10,744 to $141,730 per year *(third party)* | Mid-market to enterprise | [T1], [T2], [T3], [T4], [T5], [T6], [T7] |
| StrongDM (Delinea) | PG MS MY OR | JIT, approval, justification | Proxied, injected by gateways | Queries, policy decisions, sessions | Yes, Cedar, per query | Gateway, native clients | No (**Assumption**) | unknown | SaaS control plane, self-hosted gateways | Commercial | Quote; about $12,000 per year *(third party)* | Mid-market to enterprise (**Assumption**) | [D2], [D3], [D4], [D5], [D6], [D7] |
| Hoop.dev | PG MS, ClickHouse | Per-statement review in Slack; RBAC | Proxied by a sidecar | Statements, session replay | Yes, deny list | Gateway, web terminal | No | Yes, in memory | Self-hosted | MIT, free tier capped | Free capped; EE quote per environment | SMB entry, AI-agent focus | [H1], [H2], [H3] |
| JumpServer | PG MY; MS OR in EE | Standing in CE; JIT approval EE | Vaulted (**Assumption**) | Session video, commands | Command filters, SQL coverage unknown | Web terminal | No (**Assumption**) | unknown | Self-hosted | GPL-3.0 CE; EE commercial | CE free; EE quote by assets | All sizes, strong in China (**Assumption**) | [J1], [J2], [J3] |
| Formal | PG, Snowflake, 10+ | JIT, Slack approval, auto-expiry | Proxied by a connector | Every query and session | Yes, Rego | Gateway, native clients | No | Yes | Connector in VPC; control plane unknown | Commercial (**Assumption**) | unknown | Scale-ups | [F1] |
| Cyral (Varonis) | unknown list | JIT authorization policies | Federated identity | Activity monitoring | Row, column, object | No | No (**Assumption**) | Varonis, not Cyral | unknown | Commercial | unknown | Enterprise (**Assumption**) | [CY1], [CY2] |
| CyberArk SIA (Palo Alto, Idira) | RDS PG and Aurora shown; list unknown | JIT, zero standing privileges | Vaulted or ephemeral users | SQL in session audit | unknown | Native tools | No (**Assumption**) | unknown | SaaS | Commercial | unknown | Enterprise (**Assumption**) | [C1], [C2], [C3] |
| Delinea | PG MS MY OR (rotation) | Vault checkout; JIT via StrongDM | Vaulted, rotated | Launched sessions | unknown | Launchers for psql, DBeaver, SQL*Plus | No (**Assumption**) | unknown | Cloud; Secret Server on premises (**Assumption**) | Commercial | unknown | Enterprise (**Assumption**) | [D2], [DL1], [DL2] |

- **Teleport** gives the strongest native-client path: certificates through SSO
  and database users created per session [T1], [T3]. Its Community Edition is
  free only for companies under 100 employees and $10M revenue, supports GitHub
  SSO only, requests roles by CLI only, and excludes Oracle [T2].
- **StrongDM** evaluates each query against a policy before it runs [D3]; it
  became part of Delinea in March 2026 and its pricing page now leads to Delinea
  bundles [D1], [D2].
- **Hoop.dev** is MIT but its free tier allows one sidecar, one guardrail, one
  masking rule and one analyzer rule [H3].
- **JumpServer** keeps ticket approval and JIT in Enterprise [J2].
- **Formal**, **Cyral** and **CyberArk** are commercial and quote-only; Cyral
  and CyberArk now belong to Varonis and Palo Alto Networks [CY1], [C1].

### 3.3 Just-in-time access platforms

| Tool | Engines | Access path | Credentials | Records | Policies | Editor | Schema | Masking | Deployment | License | Price | Segment | Sources |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| Apono (1Password) | PG MY OR, RDS, Aurora, Cloud SQL; MS unknown | Request, approval, JIT, auto-revoke | Dynamic, mechanism unknown | Grants; statements unknown | No (**Assumption**) | No (**Assumption**) | No (**Assumption**) | No (**Assumption**) | SaaS plus connector (**Assumption**) | Commercial | Quote; now 1Password Enterprise | Enterprise | [AP1], [AP2], [AP3] |
| Opal | PG MY on RDS, Aurora, Cloud SQL, Azure SQL | Slack request, JIT, expiry | RDS IAM identity | Grants | No (**Assumption**) | No, third-party clients | No (**Assumption**) | No (**Assumption**) | SaaS (**Assumption**) | Commercial (**Assumption**) | Quote | Mid-market to enterprise (**Assumption**) | [O1], [O2], [O3] |
| C1 (ConductorOne) | PG via `baton-postgresql` | Requests and reviews | Grants existing roles | Grants | No (**Assumption**) | No (**Assumption**) | No (**Assumption**) | No (**Assumption**) | SaaS; on-premises connectors | Commercial; connector Apache-2.0 | Quote by identities | Enterprise | [CO1], [CO2] |
| P0 Security | Datastores, list unknown | JIT, optional approval | Dynamic database user, removed at expiry | Actions tied to users | Deny unauthorized actions, scope unknown | No (**Assumption**) | No (**Assumption**) | No (**Assumption**) | SaaS plus agent (**Assumption**) | Commercial (**Assumption**) | Quote; from $25 per month *(third party, unverified)* | Teams deploying AI agents | [P1], [P2], [P3] |
| Sym | None native | Slack request, approval, time-bound | Delegated to IdP or target | Approvals only | No | No | No | No | unknown | Commercial | Quote | Startups (**Assumption**) | [SY1], [SY2] |
| Indent | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a | n/a | Left the market | [I1] |
| Entitle (BeyondTrust) | PG, MS 2017 and 2019 (no provisioning), OR | Request, approval, JIT | Ephemeral PG accounts; superuser integration | Grants | No (**Assumption**) | No (**Assumption**) | No (**Assumption**) | No (**Assumption**) | SaaS (EU, US, CA) plus agent | Commercial | unknown | Enterprise (**Assumption**) | [E1], [E2] |

These platforms grant and revoke real database accounts or roles, then step
aside: none documents recording or blocking statements on the pages read,
except P0, which ties actions to users and denies unauthorized ones in a scope
the pages do not state [P1], [P2]. C1 and Entitle run as SaaS with connectors
or agents; Apono, Opal and P0 are assumed to (**Assumption**); none publishes a
price. Entitle's docs warn that a revoked PostgreSQL user keeps
implicit access through the `public` role unless default privileges are revoked
[E1]. Indent's site now presents an unrelated AI product [I1].

### 3.4 Secret managers and cloud-native identity

| Tool | Engines | Access path | Credentials | Records | Policies | Editor | Schema | Masking | Deployment | License | Price | Segment | Sources |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| Vault | PG MS MY, OR (EE), Redshift, Snowflake | Policy on a role path, no workflow | Dynamic users with lease (1 h default, 24 h max); static rotation | Issuance (**Assumption**) | No | No | No | No | Self-hosted; HCP | BUSL-1.1, internal use allowed | CE free; EE quote | All sizes (**Assumption**) | [V1], [V3] |
| OpenBao | PG MY (no MS, no OR) | Policy, no workflow | Dynamic users with lease; static rotation | Issuance (**Assumption**) | No | No | No | No | Self-hosted | MPL-2.0 | Free | All sizes (**Assumption**) | [OB1], [OB2] |
| Infisical | PG; other SQL engines (list not rendered) | Temporary access (Advanced); approvals (Enterprise); PAM requests and break-glass | Dynamic secrets (paid); PAM gateway | PAM sessions; audit 30 or 90 days | unknown | PAM web access (PG) | No (**Assumption**) | unknown | SaaS or self-hosted | MIT core plus paid features | $4,800 (PAM Pro) to $9,600 (Advanced) per year | SMB to mid-market | [IN1], [IN2], [IN3], [IN4] |
| AWS RDS IAM | PG MY MariaDB (no MS, no OR) | Standing IAM policy | 15-minute SigV4 token | No token issuance in CloudTrail | No | No | No | No | AWS | Cloud service | No separate charge (**Assumption**) | Any AWS customer | [AW1] |
| Entra auth with PIM | Azure SQL, Azure PG, Azure MySQL | Group mapping; PIM for Groups JIT with approval | Entra token (5 to 60 min) | PIM activation history | No | No | No | No | Azure | Commercial | P2 $10 per user per month: $2,400 per year | Any Azure customer | [MS1], [MS2], [MS3], [MS4], [MS5] |
| Cloud SQL IAM | PG MY on Cloud SQL | Standing IAM role, groups | 1-hour OAuth token | Data Access logs (off by default) | No | No | No | No | Google Cloud | Commercial | No separate charge (**Assumption**) | Any Google Cloud customer | [G1], [G2] |

These are credential backends, not competitors: each issues or accepts a
credential, none decides who should get it with an approval and a reason
(except Entra PIM, Azure only). How Grant could drive each instead of replacing
it (all **Assumptions** on design, built on the sourced mechanisms):

- **Vault or OpenBao**: on approval, read `database/creds/<role>` with a TTL
  equal to the grant window, show the credential once, store the lease ID with
  the grant, and revoke the lease early on cancellation [V1], [OB1]. OpenBao has
  no SQL Server or Oracle plugin [OB1]; Vault covers SQL Server in Community and
  Oracle in Enterprise [V1]. Calling Vault's API from a free MIT tool does not
  look like a paid competing offering under BUSL [V3].
- **Infisical**: same lease model through its API, but dynamic secrets need the
  Advanced plan, so Grant would inherit that cost [IN2].
- **RDS IAM**: create the database user with `rds_iam` and its grants, attach an
  IAM policy allowing `rds-db:connect` for the window, detach it at expiry; no
  password is handled, and Grant must record the grant itself because token
  issuance is not in CloudTrail [AW1].
- **Entra**: map a grant to an Entra group that is already a database
  principal, then create a time-bound PIM assignment through Microsoft Graph,
  or add the member with an expiry Grant enforces [MS1], [MS4]. Revocation lags up
  to the token lifetime (60 minutes), plus a 30-minute group sync on PostgreSQL
  [MS2].
- **Cloud SQL IAM**: add and remove the user from a group whose database role
  holds the grants; propagation takes about 15 minutes, which bounds precision
  [G1].

## 4. Summary table

Y yes, P partial or paid tier only, N no, ? unknown. Engines are limited to the
five in scope. *(3p)* marks a third-party price. "Records statements" is Y only
where section 3 names statements, queries or commands. A cell drawn from a
section 3 cell marked **Assumption** keeps its value here without the marker.

| Tool | Family | Engines | Access path | Credentials | Records statements | Blocks statements | Editor | Schema | Masking | Self-host | License | Price, 20 users | Segment | Sources |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| Bytebase | DevOps | PG MS MY OR cloud | Standing; JIT P | Shared | P | P (plans, CI) | Y (web) | Y | P | Y | MIT plus proprietary | Free capped; quote | SMB to Ent | [B2], [B3], [B10] |
| CloudBeaver EE | DevOps | PG MS MY OR cloud | Standing | Static | Y | ? | Y | N | ? | Y | Apache-2.0 / commercial | From $1,025/yr | SMB | [CB1] |
| Atlas | DevOps | PG MY; MS OR P | n/a | n/a | N | Lint | N | Y | N | CLI | Apache-2.0 / commercial | ~$6.6k/yr (est.) | All | [AT1], [AT2] |
| Liquibase | DevOps | 70+ | n/a | n/a | N | Checks | N | Y | N | CLI | FSL / commercial | Quote | Ent | [L1], [L2] |
| Archery | DevOps | MY OR; PG MS query | Request, approval | Static | ? | MY rules | Y | P | ? | Y | Apache-2.0 | Free | SMB | [AR1], [AR3] |
| Yearning | DevOps | PG MY | Request, approval, time-bound | Static | Y | Y | Y | Y | Y | Y | AGPL-3.0 | Free | SMB | [Y1] |
| CloudDM | DevOps | PG MS MY OR | Request, approval, temp | Static | ? | Y | Y | Y | P | Y | Apache-2.0 | Free | SMB | [CD1] |
| QueryPie ACP | DevOps | ? | Request, approval | ? | ? | ? | ? | ? | Y | Y | Commercial | ~$12k/yr | Mid/Ent | [QP1], [QP2] |
| Kviklet | DevOps | PG MS MY | Request, approval, time-limited | Shared per connection | Y | N | Y (web); proxy P | N | ? | Y | MIT plus reserved EE | Free; EE €1.6k to €1.9k/yr | SMB | [K1], [K2] |
| Teleport | Proxy | PG MS MY OR cloud | RBAC; JIT P | Certificates, auto users | Y | N | P | N | N | Y | AGPL, capped binaries | Quote | Mid/Ent | [T1], [T2] |
| StrongDM (Delinea) | Proxy | PG MS MY OR | JIT, approval | Proxied | Y | Y | Gateway | N | ? | Gateways | Commercial | ~$12k/yr (3p) | Mid/Ent | [D3], [D7] |
| Hoop.dev | Proxy | PG MS | Per-statement review | Proxied | Y | P (1 rule free) | Gateway | N | P (1 rule free) | Y | MIT, capped | Quote | SMB/Ent | [H1], [H3] |
| JumpServer | Proxy | PG MY; MS OR P | Standing; JIT P | Vaulted | Y (sessions) | Filters | Terminal | N | ? | Y | GPL-3.0 / commercial | Quote | All | [J1], [J2] |
| Formal | Proxy | PG | JIT, approval | Proxied | Y | Y | Gateway | N | Y | Connector | Commercial | ? | Scale-up | [F1] |
| Cyral (Varonis) | Proxy | ? | JIT policies | Federated | ? | Y | N | N | ? | ? | Commercial | ? | Ent | [CY2] |
| CyberArk SIA (Idira) | PAM | PG (RDS) | JIT, ZSP | Ephemeral or vaulted | Y | ? | Native | N | ? | N | Commercial | ? | Ent | [C2], [C3] |
| Delinea | PAM | PG MS MY OR | Checkout, JIT | Vaulted | P | ? | Launchers | N | ? | P | Commercial | ? | Ent | [D2], [DL1] |
| Apono (1Password) | JIT | PG MY OR cloud | JIT, approval | Dynamic | ? | N | N | N | N | N | Commercial | Quote | Ent | [AP1], [AP3] |
| Opal | JIT | PG MY cloud | JIT, approval | RDS IAM | N | N | N | N | N | N | Commercial | Quote | Mid/Ent | [O1] |
| C1 | JIT | PG | Request, review | Role grants | N | N | N | N | N | P | Commercial | Quote | Ent | [CO1], [CO2] |
| P0 Security | JIT | ? | JIT | Dynamic | ? | ? | N | N | N | N | Commercial | Quote | Scale-up | [P1], [P2] |
| Sym | JIT | none | JIT via IdP | Delegated | N | N | N | N | N | ? | Commercial | Quote | Startups | [SY2] |
| Entitle (BeyondTrust) | JIT | PG MS OR | JIT, approval | Dynamic (PG) | N | N | N | N | N | N | Commercial | ? | Ent | [E1], [E2] |
| Vault | Secrets | PG MS MY; OR P | Policy only | Dynamic, rotated | N | N | N | N | N | Y | BUSL-1.1 | CE free | All | [V1], [V3] |
| OpenBao | Secrets | PG MY | Policy only | Dynamic, rotated | N | N | N | N | N | Y | MPL-2.0 | Free | All | [OB1], [OB2] |
| Infisical | Secrets | PG + | Approval P | Dynamic P, PAM proxied | P | ? | P | N | ? | Y | MIT core plus paid | $4.8k to $9.6k/yr | SMB/Mid | [IN2], [IN3] |
| AWS RDS IAM | Cloud | PG MY (AWS) | Standing IAM | Token 15 min | N | N | N | N | N | N | Cloud | No charge (assumed) | AWS | [AW1] |
| Entra with PIM | Cloud | MS PG MY (Azure) | JIT group, approval | Token | N | N | N | N | N | N | Cloud | $2.4k/yr (P2) | Azure | [MS1], [MS5] |
| Cloud SQL IAM | Cloud | PG MY (GCP) | Standing IAM | Token 1 h | N | N | N | N | N | N | Cloud | No charge (assumed) | GCP | [G1] |

## 5. Gaps

What no tool covers, or covers only for a segment, a price or a license that a
small or mid-sized team that self-hosts cannot take. Each gap cites the facts
it rests on; the reading of them as gaps is an **Assumption** until slice 2
confirms the needs with users.

1. **No permissively licensed, self-hosted tool closes the whole loop.** The
   loop: a request, an approval, a time-bound grant on the database itself,
   automatic revocation, and an audit that links the approval to the statements
   run. Bytebase has every step except a grant on the database, but JIT,
   approval and audit are Enterprise, quote-only, and the gating code is
   proprietary [B2], [B3], [B7]; Community even grants requested roles without
   approval [B36]. Two free, permissively licensed consoles come closest:
   CloudDM (Apache-2.0) handles requests and temporary grants, and Kviklet (MIT)
   requests, approval, time-limited sessions and a statement record tied to the
   request, both in their own web editor through a credential they hold, so the
   grant is never on the database itself [CD1], [K1], [K2] (for CloudDM, the
   credential model is an **Assumption**). Teleport Community is free only below
   100 employees and $10M revenue, with CLI-only requests and GitHub-only SSO
   [T2]. Hoop.dev is MIT but capped at one guardrail and one masking rule [H3].
   JumpServer keeps approvals in Enterprise [J2]. Yearning has the loop as a
   console but is AGPL and covers PG and MySQL only [Y1].
2. **Native clients with a per-user database identity are commercial or
   workflow-free.** Bytebase shares one service credential and offers only its
   web editor, API and MCP [B11], [B13]. Per-user identities come from Teleport
   (capped Community), commercial proxies or JIT SaaS (StrongDM, Formal,
   Entitle, P0, Apono), or from secret managers and cloud IAM that have no
   approval workflow [T2], [D5], [F1], [E1], [P2], [V1], [AW1], [G1]. Kviklet
   Enterprise lets users keep their client through its proxy, but with a
   temporary password into Kviklet rather than a database identity, and not on
   SQL Server [K2].
3. **Access governance and statement governance live in different products.**
   JIT platforms grant and revoke but record and block nothing; proxies record
   and block but put approvals in paid tiers; Atlas and Liquibase review schema
   changes but grant nothing ([section 3.3](#33-just-in-time-access-platforms),
   [T2], [J2], [AT1], [L1]). A small team needs two or three products for the loop.
4. **Statement policies on ad hoc statements.** Bytebase applies its review
   rules to plans, CI and the API, not visibly to the editor [B20], [B22].
   Per-statement blocking exists in StrongDM, Formal and Hoop.dev [D3], [F1], [H1]:
   commercial, or one rule in the free tier.
5. **Break-glass and evidence.** Bytebase's admin mode is a standing privilege
   with no documented expiry or review [B16]; Infisical includes break-glass
   on every PAM plan, all paid [IN3], [IN2]. Yearning documents an append-only
   log [Y1]; no tool read documents a hash chain or WORM storage, and Bytebase
   documents no integrity protection [B27]. Records that tie
   an approved grant to the statements run exist in Bytebase Enterprise,
   Teleport Enterprise, StrongDM and Formal [B14], [T2], [D3], [F1], all paid.
6. **JIT vendors are SaaS, quote-only and consolidating.** StrongDM went to
   Delinea (closed 2026-03-05), CyberArk to Palo Alto Networks (2026-02-11),
   Apono to 1Password (announced 2026-06-15), Cyral to Varonis (2025-03-17),
   Entitle is part of BeyondTrust, Indent left [D1], [C1], [AP2], [CY1], [E1], [I1]. None
   publishes a price, and none offers a self-hosted control plane on the pages
   read: C1 and Entitle run as SaaS with on-premises connectors or agents
   [CO1], [E1]; for Apono, Opal and P0 this is an **Assumption**.
7. **Cloud identity is per cloud and mostly workflow-free.** RDS IAM and Cloud
   SQL IAM grant standing access [AW1], [G1]. Entra PIM adds approval and JIT for
   Azure only, at $10 per user per month for P2, with revocation lagging up to
   60 minutes plus a 30-minute PostgreSQL group sync [MS2], [MS4], [MS5]. On-premises
   servers are not covered by any of the three.
8. **Secret managers issue credentials but decide nothing.** Vault (BUSL,
   internal use allowed), OpenBao (MPL, no SQL Server or Oracle) and Infisical
   (dynamic secrets on the $40 Advanced tier, approvals in Enterprise) need a
   policy and approval layer in front [V1], [V3], [OB1], [IN2].
9. **Price floor.** Where prices are public, governed access for 20 users goes
   from about €1,600 to €1,920 a year (Kviklet Enterprise) and $2,400 (Entra
   P2, Azure only) through $4,800 to $9,600 (Infisical) to about $12,000
   (QueryPie; StrongDM per third parties) [K1], [MS5], [IN2], [QP2], [D7]; most
   vendors quote only. Below about $10,000 a year, only Kviklet Enterprise
   covers request, approval, expiry and a statement record on several engines,
   through a credential it holds; nothing priced in that range covers the loop
   with a grant on the database itself on several engines outside one cloud.
10. **Masking for a small self-hosting team.** Bytebase Enterprise only [B2];
    Hoop.dev one rule free [H3]; Yearning under AGPL [Y1]; CloudDM by script
    [CD1].

**SQL Server coverage.** SQL Server is covered less than PostgreSQL and MySQL,
and Oracle less still: of the 29 tools in the summary table, 24 list PostgreSQL,
18 MySQL, 12 SQL Server (2 more in a paid tier only) and 9 Oracle (3 more in a
paid tier only). AWS and Google Cloud IAM authentication, OpenBao and Yearning
leave both out; Hoop.dev, Kviklet and Entra cover SQL Server but not Oracle,
Apono the reverse. That Oracle's gaps matter less to the first segment, whose
only first-hand account runs SQL Server ([users](users.md)), is an
**Assumption**. RDS IAM does not support SQL Server, Cloud SQL IAM pages name
only PG and MySQL [AW1], [G1]; OpenBao and Yearning do not list it [OB1], [Y1];
Archery queries it but cannot review changes on it [AR1]; Entitle supports 2017
and 2019 without user provisioning [E2]; JumpServer and Atlas put it in paid
tiers [J2], [AT2]; Teleport needs PKINIT for self-hosted SQL Server [T1]. Native
coverage comes from Bytebase (review rules, schema sync, editor) [B19], [B43],
Azure SQL with Entra (Azure only) [MS1], Vault Community's MSSQL plugin [V1],
StrongDM, Hoop.dev and CloudDM [D3], [H1], [CD1], and Kviklet's editor, not its
proxy [K2]. No permissively licensed, self-hosted tool gives time-bound,
approved, per-user SQL Server access to native clients such as SSMS
(**Assumption** from the tables above).

**AI agents as requesters.** The field has turned to agents: Bytebase agents get
their own identity and can request and approve access over MCP [B17], [B18];
Delinea framed StrongDM as securing AI agents [D1]; 1Password bought Apono for
access governance of humans, machines and agents [AP2]; Palo Alto markets Idira
for agentic identities [C2]; Formal's connector keeps credentials from users and
agents [F1]; P0 targets teams putting agents in production [P1]; Hoop.dev now
positions itself for agent runtime control [H2]. What the pages do not show is
an agent's request reviewed by a human with the same evidence trail as a
person's, in a self-hosted, permissively licensed tool (**Assumption**: absence
in the pages read, not proof of absence). Bytebase letting agents approve access
over MCP is a design choice Grant may want to avoid (**Assumption**).

## 6. Sources

All read 2026-11-30. *(search excerpt)*: read only as a search-engine excerpt.

### Bytebase

- [B1] Bytebase home page: <https://www.bytebase.com/>
- [B2] Pricing (re-checked): <https://www.bytebase.com/pricing/>
- [B3] Pricing, Markdown (re-checked): <https://www.bytebase.com/pricing.md>
- [B4] License docs (re-checked): <https://docs.bytebase.com/administration/license>
- [B5] Self-host vs Cloud (re-checked): <https://docs.bytebase.com/get-started/self-host-vs-cloud>
- [B6] Repository and its `LICENSE` (re-checked): <https://github.com/bytebase/bytebase/blob/main/LICENSE>, <https://github.com/bytebase/bytebase>
- [B7] `LICENSE.enterprise`: <https://github.com/bytebase/bytebase/blob/main/LICENSE.enterprise>
- [B8] Changelog 3.18.0: <https://docs.bytebase.com/changelog/bytebase-3-18-0.md>
- [B9] MakerStack review (third party): <https://makerstack.co/reviews/bytebase-review/>
- [B10] Database permission overview: <https://docs.bytebase.com/security/database-permission/overview>
- [B11] Connect overview: <https://docs.bytebase.com/get-started/connect/overview>
- [B12] Blog, JIT access with AWS RDS IAM: <https://www.bytebase.com/blog/just-in-time-database-access-with-aws-rds-iam/>
- [B13] Issue #15785, Bytebase as proxy: <https://github.com/bytebase/bytebase/issues/15785>
- [B14] Just-in-time access: <https://docs.bytebase.com/security/database-permission/just-in-time>
- [B15] Custom approval: <https://docs.bytebase.com/change-database/approval>
- [B16] Admin mode: <https://docs.bytebase.com/sql-editor/admin-mode>
- [B17] MCP: <https://docs.bytebase.com/integrations/mcp>
- [B18] Changelog 3.24.0: <https://docs.bytebase.com/changelog/bytebase-3-24-0.md>
- [B19] SQL review rules: <https://docs.bytebase.com/sql-review/review-rules>
- [B20] SQL review overview: <https://docs.bytebase.com/sql-review/overview>
- [B21] Risk center: <https://docs.bytebase.com/administration/risks>
- [B22] Changelog 3.23.0: <https://docs.bytebase.com/changelog/bytebase-3-23-0.md>
- [B23] Change workflow: <https://docs.bytebase.com/change-database/change-workflow>
- [B24] Changelog 3.7.1: <https://docs.bytebase.com/changelog/bytebase-3-7-1.md>
- [B25] Data masking overview: <https://docs.bytebase.com/security/data-masking/overview>
- [B26] Data classification: <https://docs.bytebase.com/security/data-masking/data-classification>
- [B27] Audit log: <https://docs.bytebase.com/security/audit-log>
- [B28] Changelog 3.12.1: <https://docs.bytebase.com/changelog/bytebase-3-12-1.md>
- [B29] SSO overview: <https://docs.bytebase.com/administration/sso/overview>
- [B30] SCIM overview: <https://docs.bytebase.com/administration/scim/overview>
- [B31] Connect to AWS: <https://docs.bytebase.com/get-started/connect/aws>
- [B32] Connect to GCP: <https://docs.bytebase.com/get-started/connect/gcp>
- [B33] Connect to Azure: <https://docs.bytebase.com/get-started/connect/azure>
- [B34] Issue #21554, secret managers: <https://github.com/bytebase/bytebase/issues/21554>
- [B35] Issue #15997, self-signup paywall: <https://github.com/bytebase/bytebase/issues/15997>
- [B36] Issue #16915, Community auto-approval: <https://github.com/bytebase/bytebase/issues/16915>
- [B37] Issue #18347, read approvals: <https://github.com/bytebase/bytebase/issues/18347>
- [B38] Issue #19790, HA on Helm: <https://github.com/bytebase/bytebase/issues/19790>
- [B39] Issue #10765, backup removal: <https://github.com/bytebase/bytebase/issues/10765>
- [B40] Changelog 3.16.0: <https://docs.bytebase.com/changelog/bytebase-3-16-0.md>
- [B41] Changelog 3.21.0: <https://docs.bytebase.com/changelog/bytebase-3-21-0.md>
- [B42] Bytebase Cloud: <https://docs.bytebase.com/get-started/cloud>
- [B43] Supported databases: <https://docs.bytebase.com/introduction/supported-databases>
- [B44] Deploy with Docker: <https://docs.bytebase.com/get-started/self-host/deploy-with-docker>
- [B45] Deploy with Kubernetes: <https://docs.bytebase.com/get-started/self-host/deploy-with-kubernetes>
- [B46] Changelog 3.25.0: <https://docs.bytebase.com/changelog/bytebase-3-25-0>
- [B47] Docs index (changelog titles): <https://docs.bytebase.com/llms.txt>
- [B48] Changelog 3.17.0: <https://docs.bytebase.com/changelog/bytebase-3-17-0>
- [B49] SQL review in CI: <https://docs.bytebase.com/gitops/migration-based-workflow/sql-review-ci>
- [B50] Changelog 3.23.1: <https://docs.bytebase.com/changelog/bytebase-3-23-1.md>
- [B51] Issue #21918, HA license check: <https://github.com/bytebase/bytebase/issues/21918>
- [B53] Hacker News search: <https://hn.algolia.com/api/v1/search?query=bytebase&tags=story>; G2 *(search excerpt)*: <https://www.g2.com/products/bytebase/reviews>

### Database DevOps and governed SQL clients

- [CB1] CloudBeaver Enterprise: <https://dbeaver.com/cloudbeaver-enterprise/>
- [CB2] CloudBeaver repository: <https://github.com/dbeaver/cloudbeaver>
- [AT1] Atlas pricing: <https://atlasgo.io/pricing>
- [AT2] Atlas features: <https://atlasgo.io/features>
- [L1] Liquibase pricing: <https://www.liquibase.com/pricing>
- [L2] Liquibase Community and FSL (re-checked): <https://www.liquibase.com/blog/liquibase-community-for-the-future-fsl>
- [AR1] Archery repository: <https://github.com/hhyo/Archery>
- [AR2] Archery README: <https://raw.githubusercontent.com/hhyo/Archery/master/README.md>
- [AR3] Archery wiki: <https://github.com/hhyo/Archery/wiki>
- [Y1] Yearning repository: <https://github.com/cookieY/Yearning>
- [CD1] CloudDM repository: <https://github.com/clougence/open-cdm>
- [QP1] QueryPie: <https://www.querypie.com/>
- [QP2] QueryPie ACP plans: <https://www.querypie.com/en/plans/acp>
- [DG1] DataGrip data sources *(search excerpt)*: <https://www.jetbrains.com/help/datagrip/managing-data-sources.html>

### Access proxies and PAM

- [T1] Teleport database access: <https://goteleport.com/docs/enroll-resources/database-access/>
- [T2] Teleport feature matrix (re-checked): <https://goteleport.com/docs/feature-matrix/>
- [T3] Teleport database RBAC: <https://goteleport.com/docs/enroll-resources/database-access/rbac/>
- [T4] Teleport database audit *(search excerpt)*: <https://goteleport.com/docs/enroll-resources/database-access/reference/audit/>
- [T5] Teleport web UI *(search excerpt)*: <https://goteleport.com/docs/connect-your-client/web-ui>
- [T6] Teleport pricing guide: <https://goteleport.com/_uploads/Teleport_Pricing_Guide_Rev_June_16_2026_5f41774f5e.pdf>
- [T7] Vendr, Teleport *(search excerpt, third party)*: <https://www.vendr.com/marketplace/teleport>
- [D1] Delinea completes StrongDM acquisition (re-checked) *(search excerpt)*: <https://delinea.com/news/delinea-acquires-strongdm-to-secure-ai-with-continuous-authorization>
- [D2] Delinea platform bundles: <https://delinea.com/products/delinea-platform-bundles>
- [D3] StrongDM data sheet: <https://discover.strongdm.com/hubfs/UPAA/UPAA%20Tech%20Datasheet.pdf>
- [D4] Delinea StrongDM page: <https://delinea.com/strongdm>
- [D5] StrongDM data sources: <https://docs.strongdm.com/admin/resources/datasources/>
- [D6] StrongDM authorization logs *(search excerpt)*: <https://www.strongdm.com/docs/admin/logs/references/authz>
- [D7] StrongDM pricing on G2 and Vendr *(search excerpt, third party)*: <https://www.g2.com/products/strongdm/pricing>, <https://www.vendr.com/marketplace/strongdm>
- [D8] Delinea and StrongDM to unite, 2026-01-15 *(search excerpt)*: <https://delinea.com/news/delinea-strongdm-to-unite-redefine-identity-security-for-the-ai-era>
- [H1] Hoop.dev docs: <https://hoop.dev/docs>
- [H2] Hoop.dev repository: <https://github.com/hoophq/hoop>
- [H3] Hoop.dev pricing (re-checked): <https://hoop.dev/pricing>
- [J1] JumpServer: <https://www.jumpserver.com/>
- [J2] JumpServer pricing: <https://www.jumpserver.com/pricing>
- [J3] JumpServer command filters *(search excerpt; archived copy of 2024-10-14, the documentation host no longer answers)*: <https://web.archive.org/web/20241014141851/https://en-docs.jumpserver.org/guide/admin/permission/cmd_acls/>
- [F1] Formal: <https://www.formal.ai/>
- [CY1] Varonis acquires Cyral (re-checked) *(search excerpt)*: <https://www.nasdaq.com/press-release/varonis-acquires-cyral-reinvent-database-activity-monitoring-2025-03-17>
- [CY2] Varonis Cyral page (re-checked): <https://www.varonis.com/cyral>
- [C1] Palo Alto Networks completes CyberArk acquisition (re-checked) *(search excerpt)*: <https://paloaltonetworks.com/company/press/2026/palo-alto-networks-completes-acquisition-of-cyberark-to-secure-the-ai-era>
- [C2] Palo Alto Networks Idira (re-checked): <https://www.paloaltonetworks.com/idira>
- [C3] CyberArk SIA data sheet *(search excerpt; now redirects to [C2])*: <https://www.cyberark.com/resources/least-privilege/secure-infrastructure-access-data-sheet>
- [DL1] Delinea Secret Server database rotation and launchers *(search excerpt)*: <https://docs.delinea.com/online-help/integrations/community-integrations/community-launchers.htm>
- [DL2] Delinea webinar on AWS database access *(search excerpt)*: <https://delinea.com/events/webinars/zero-trust-access-for-your-aws-database-infrastructure>

### Just-in-time access platforms

- [AP1] Apono pricing, redirects to 1Password Enterprise: <https://www.apono.io/pricing/>
- [AP2] 1Password acquires Apono (re-checked) *(search excerpt)*: <https://1password.com/press/2026/june/1password-acquires-apono>
- [AP3] Apono PostgreSQL integration *(search excerpt)*: <https://www.apono.io/integrations/postgres>
- [O1] Opal PostgreSQL integration *(search excerpt; archived copy of 2024-11-08, the page is gone)*: <https://web.archive.org/web/20241108040943/https://opal.dev/integration/postgres>
- [O2] Opal pricing: a demo request, no published price (re-read on 2026-12-01; replaces a third-party page that is gone): <https://www.opal.dev/pricing>
- [O3] Opal documentation, adding RDS databases with RDS IAM database authentication for temporary access (re-read on 2026-12-01; Cloud SQL and Azure databases have pages of their own): <https://docs.opal.dev/integrations/adding-an-rds-database>
- [CO1] C1 pricing: <https://www.c1.ai/pricing/>
- [CO2] `baton-postgresql`: <https://github.com/ConductorOne/baton-postgresql>
- [P1] P0 Security: <https://p0.dev/>
- [P2] P0 ephemeral database access, summary of a 2024 blog post: <https://www.plushcap.com/content/p0-security/blog/p0-security-just-in-time-ephemeral-database-access>
- [P3] P0 on SourceForge *(search excerpt, third party)*: <https://sourceforge.net/software/product/P0-Security>
- [SY1] Sym on HashiCorp partners *(search excerpt)*: <https://www.hashicorp.com/partners/tech/sym>
- [SY2] SymOps vendor profile: <https://startwithidentity.com/vendors/pam/symops.md>
- [I1] Indent: <https://indent.com/>
- [E1] Entitle PostgreSQL integration: <https://docs.beyondtrust.com/entitle/docs/entitle-integration-postgressql>
- [E2] Entitle SQL Server integration *(search excerpt)*: <https://docs.beyondtrust.com/entitle/docs/entitle-integration-microsoft-sql-server>

### Secret managers and cloud-native identity

- [V1] Vault database secrets engine (re-checked): <https://developer.hashicorp.com/vault/docs/secrets/databases>
- [V3] Vault `LICENSE`, BUSL-1.1 (re-checked): <https://raw.githubusercontent.com/hashicorp/vault/main/LICENSE>
- [V4] IBM completes HashiCorp acquisition, 2025-02-27 *(search excerpt)*: <https://newsroom.ibm.com/2025-02-27-ibm-completes-acquisition-of-hashicorp,-creates-comprehensive,-end-to-end-hybrid-cloud-platform>
- [OB1] OpenBao database secrets engine (re-checked): <https://openbao.org/docs/secrets/databases/>
- [OB2] OpenBao repository (re-checked): <https://github.com/openbao/openbao>
- [IN1] Infisical dynamic secrets: <https://infisical.com/docs/documentation/platform/dynamic-secrets/overview>
- [IN2] Infisical pricing: <https://infisical.com/pricing>
- [IN3] Infisical PAM: <https://infisical.com/docs/documentation/platform/pam/overview>
- [IN4] Infisical PAM, connecting to an account from the browser (PostgreSQL among the engines with a table browser and SQL editor; re-read on 2026-12-01, the former web access page is gone): <https://infisical.com/docs/documentation/platform/pam/accounts/connect>
- [AW1] RDS IAM database authentication: <https://docs.aws.amazon.com/AmazonRDS/latest/UserGuide/UsingWithRDS.IAMDBAuth.html>
- [MS1] Entra authentication for Azure SQL: <https://learn.microsoft.com/azure/azure-sql/database/authentication-aad-overview>
- [MS2] Entra authentication for Azure Database for PostgreSQL: <https://learn.microsoft.com/azure/postgresql/security/security-entra-concepts>
- [MS3] Entra authentication for Azure Database for MySQL: <https://learn.microsoft.com/azure/mysql/security/security-entra-authentication>
- [MS4] PIM for Groups: <https://learn.microsoft.com/entra/id-governance/privileged-identity-management/concept-pim-for-groups>
- [MS5] Entra pricing (re-checked): <https://www.microsoft.com/en-us/security/business/microsoft-entra-pricing>
- [G1] Cloud SQL for PostgreSQL IAM authentication: <https://docs.cloud.google.com/sql/docs/postgres/iam-authentication>
- [G2] Cloud SQL for MySQL IAM authentication: <https://docs.cloud.google.com/sql/docs/mysql/iam-authentication>

### Added by the M00 review

- [K1] Kviklet home page, features and pricing: <https://kviklet.dev/>
- [K2] Kviklet repository and README: <https://github.com/kviklet/kviklet>
- [K3] Kviklet `LICENSE.md`: <https://github.com/kviklet/kviklet/blob/main/LICENSE.md>

[B1]: https://www.bytebase.com/
[B2]: https://www.bytebase.com/pricing/
[B3]: https://www.bytebase.com/pricing.md
[B4]: https://docs.bytebase.com/administration/license
[B5]: https://docs.bytebase.com/get-started/self-host-vs-cloud
[B6]: https://github.com/bytebase/bytebase/blob/main/LICENSE
[B7]: https://github.com/bytebase/bytebase/blob/main/LICENSE.enterprise
[B8]: https://docs.bytebase.com/changelog/bytebase-3-18-0.md
[B9]: https://makerstack.co/reviews/bytebase-review/
[B10]: https://docs.bytebase.com/security/database-permission/overview
[B11]: https://docs.bytebase.com/get-started/connect/overview
[B12]: https://www.bytebase.com/blog/just-in-time-database-access-with-aws-rds-iam/
[B13]: https://github.com/bytebase/bytebase/issues/15785
[B14]: https://docs.bytebase.com/security/database-permission/just-in-time
[B15]: https://docs.bytebase.com/change-database/approval
[B16]: https://docs.bytebase.com/sql-editor/admin-mode
[B17]: https://docs.bytebase.com/integrations/mcp
[B18]: https://docs.bytebase.com/changelog/bytebase-3-24-0.md
[B19]: https://docs.bytebase.com/sql-review/review-rules
[B20]: https://docs.bytebase.com/sql-review/overview
[B21]: https://docs.bytebase.com/administration/risks
[B22]: https://docs.bytebase.com/changelog/bytebase-3-23-0.md
[B23]: https://docs.bytebase.com/change-database/change-workflow
[B24]: https://docs.bytebase.com/changelog/bytebase-3-7-1.md
[B25]: https://docs.bytebase.com/security/data-masking/overview
[B26]: https://docs.bytebase.com/security/data-masking/data-classification
[B27]: https://docs.bytebase.com/security/audit-log
[B28]: https://docs.bytebase.com/changelog/bytebase-3-12-1.md
[B29]: https://docs.bytebase.com/administration/sso/overview
[B30]: https://docs.bytebase.com/administration/scim/overview
[B31]: https://docs.bytebase.com/get-started/connect/aws
[B32]: https://docs.bytebase.com/get-started/connect/gcp
[B33]: https://docs.bytebase.com/get-started/connect/azure
[B34]: https://github.com/bytebase/bytebase/issues/21554
[B35]: https://github.com/bytebase/bytebase/issues/15997
[B36]: https://github.com/bytebase/bytebase/issues/16915
[B37]: https://github.com/bytebase/bytebase/issues/18347
[B38]: https://github.com/bytebase/bytebase/issues/19790
[B39]: https://github.com/bytebase/bytebase/issues/10765
[B40]: https://docs.bytebase.com/changelog/bytebase-3-16-0.md
[B41]: https://docs.bytebase.com/changelog/bytebase-3-21-0.md
[B42]: https://docs.bytebase.com/get-started/cloud
[B43]: https://docs.bytebase.com/introduction/supported-databases
[B44]: https://docs.bytebase.com/get-started/self-host/deploy-with-docker
[B45]: https://docs.bytebase.com/get-started/self-host/deploy-with-kubernetes
[B46]: https://docs.bytebase.com/changelog/bytebase-3-25-0
[B47]: https://docs.bytebase.com/llms.txt
[B48]: https://docs.bytebase.com/changelog/bytebase-3-17-0
[B49]: https://docs.bytebase.com/gitops/migration-based-workflow/sql-review-ci
[B50]: https://docs.bytebase.com/changelog/bytebase-3-23-1.md
[B51]: https://github.com/bytebase/bytebase/issues/21918
[B53]: https://hn.algolia.com/api/v1/search?query=bytebase&tags=story
[CB1]: https://dbeaver.com/cloudbeaver-enterprise/
[CB2]: https://github.com/dbeaver/cloudbeaver
[AT1]: https://atlasgo.io/pricing
[AT2]: https://atlasgo.io/features
[L1]: https://www.liquibase.com/pricing
[L2]: https://www.liquibase.com/blog/liquibase-community-for-the-future-fsl
[AR1]: https://github.com/hhyo/Archery
[AR2]: https://raw.githubusercontent.com/hhyo/Archery/master/README.md
[AR3]: https://github.com/hhyo/Archery/wiki
[Y1]: https://github.com/cookieY/Yearning
[CD1]: https://github.com/clougence/open-cdm
[QP1]: https://www.querypie.com/
[QP2]: https://www.querypie.com/en/plans/acp
[DG1]: https://www.jetbrains.com/help/datagrip/managing-data-sources.html
[T1]: https://goteleport.com/docs/enroll-resources/database-access/
[T2]: https://goteleport.com/docs/feature-matrix/
[T3]: https://goteleport.com/docs/enroll-resources/database-access/rbac/
[T4]: https://goteleport.com/docs/enroll-resources/database-access/reference/audit/
[T5]: https://goteleport.com/docs/connect-your-client/web-ui
[T6]: https://goteleport.com/_uploads/Teleport_Pricing_Guide_Rev_June_16_2026_5f41774f5e.pdf
[T7]: https://www.vendr.com/marketplace/teleport
[D1]: https://delinea.com/news/delinea-acquires-strongdm-to-secure-ai-with-continuous-authorization
[D2]: https://delinea.com/products/delinea-platform-bundles
[D3]: https://discover.strongdm.com/hubfs/UPAA/UPAA%20Tech%20Datasheet.pdf
[D4]: https://delinea.com/strongdm
[D5]: https://docs.strongdm.com/admin/resources/datasources/
[D6]: https://www.strongdm.com/docs/admin/logs/references/authz
[D7]: https://www.g2.com/products/strongdm/pricing
[D8]: https://delinea.com/news/delinea-strongdm-to-unite-redefine-identity-security-for-the-ai-era
[H1]: https://hoop.dev/docs
[H2]: https://github.com/hoophq/hoop
[H3]: https://hoop.dev/pricing
[J1]: https://www.jumpserver.com/
[J2]: https://www.jumpserver.com/pricing
[J3]: https://web.archive.org/web/20241014141851/https://en-docs.jumpserver.org/guide/admin/permission/cmd_acls/
[F1]: https://www.formal.ai/
[CY1]: https://www.nasdaq.com/press-release/varonis-acquires-cyral-reinvent-database-activity-monitoring-2025-03-17
[CY2]: https://www.varonis.com/cyral
[C1]: https://paloaltonetworks.com/company/press/2026/palo-alto-networks-completes-acquisition-of-cyberark-to-secure-the-ai-era
[C2]: https://www.paloaltonetworks.com/idira
[C3]: https://www.cyberark.com/resources/least-privilege/secure-infrastructure-access-data-sheet
[DL1]: https://docs.delinea.com/online-help/integrations/community-integrations/community-launchers.htm
[DL2]: https://delinea.com/events/webinars/zero-trust-access-for-your-aws-database-infrastructure
[AP1]: https://www.apono.io/pricing/
[AP2]: https://1password.com/press/2026/june/1password-acquires-apono
[AP3]: https://www.apono.io/integrations/postgres
[O1]: https://web.archive.org/web/20241108040943/https://opal.dev/integration/postgres
[O2]: https://www.opal.dev/pricing
[O3]: https://docs.opal.dev/integrations/adding-an-rds-database
[CO1]: https://www.c1.ai/pricing/
[CO2]: https://github.com/ConductorOne/baton-postgresql
[P1]: https://p0.dev/
[P2]: https://www.plushcap.com/content/p0-security/blog/p0-security-just-in-time-ephemeral-database-access
[P3]: https://sourceforge.net/software/product/P0-Security
[SY1]: https://www.hashicorp.com/partners/tech/sym
[SY2]: https://startwithidentity.com/vendors/pam/symops.md
[I1]: https://indent.com/
[E1]: https://docs.beyondtrust.com/entitle/docs/entitle-integration-postgressql
[E2]: https://docs.beyondtrust.com/entitle/docs/entitle-integration-microsoft-sql-server
[V1]: https://developer.hashicorp.com/vault/docs/secrets/databases
[V3]: https://raw.githubusercontent.com/hashicorp/vault/main/LICENSE
[V4]: https://newsroom.ibm.com/2025-02-27-ibm-completes-acquisition-of-hashicorp,-creates-comprehensive,-end-to-end-hybrid-cloud-platform
[OB1]: https://openbao.org/docs/secrets/databases/
[OB2]: https://github.com/openbao/openbao
[IN1]: https://infisical.com/docs/documentation/platform/dynamic-secrets/overview
[IN2]: https://infisical.com/pricing
[IN3]: https://infisical.com/docs/documentation/platform/pam/overview
[IN4]: https://infisical.com/docs/documentation/platform/pam/accounts/connect
[AW1]: https://docs.aws.amazon.com/AmazonRDS/latest/UserGuide/UsingWithRDS.IAMDBAuth.html
[MS1]: https://learn.microsoft.com/azure/azure-sql/database/authentication-aad-overview
[MS2]: https://learn.microsoft.com/azure/postgresql/security/security-entra-concepts
[MS3]: https://learn.microsoft.com/azure/mysql/security/security-entra-authentication
[MS4]: https://learn.microsoft.com/entra/id-governance/privileged-identity-management/concept-pim-for-groups
[MS5]: https://www.microsoft.com/en-us/security/business/microsoft-entra-pricing
[G1]: https://docs.cloud.google.com/sql/docs/postgres/iam-authentication
[G2]: https://docs.cloud.google.com/sql/docs/mysql/iam-authentication
[K1]: https://kviklet.dev/
[K2]: https://github.com/kviklet/kviklet
[K3]: https://github.com/kviklet/kviklet/blob/main/LICENSE.md
