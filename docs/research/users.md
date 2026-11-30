# Users and their needs

Who reaches production databases today, how, and what hurts: the personas,
their jobs to be done, and the evidence behind each scope Grant could take on.
Slice 2 of [M00](../milestones/M00.md); the positioning ADR (slice 4) decides
from it.

## 1. Purpose and method

### Purpose

Know whom Grant serves and which of their needs are proven, so that the
positioning rests on evidence. The document does not decide; it rates.

### Sources

- **Desk research** (2026-11-30): Hacker News launches and Ask HN threads,
  GitHub issues and discussions of the tools the landscape compares (Kviklet,
  Bytebase, hoop.dev, Teleport), a public company's runbooks (GitLab),
  practitioner write-ups, review aggregators (PeerSpot, AWS Marketplace) and
  vendor-commissioned surveys. Pages were read through a fetch tool that
  summarizes them, so every finding is a paraphrase. A source marked *via
  search summary* was seen only as a search result, not opened. Every link in
  this document was read on 2026-11-30.
- **One practitioner account**: a questionnaire answered by the maintainer
  from their own practice, cited as *maintainer's account (questionnaire,
  2026-11-30)*. The respondent led backend engineering, with strong SQL
  skills, at a mid-sized, regulated financial services company in France:
  SQL Server, schemas managed by EF Core migrations, a move from on-premises
  to AWS RDS, sign-in through Active Directory. The answers are anonymized.

### What could not be read

- **Reddit**: search refused the domain and fetch refused the site, so no
  subreddit thread is cited; Hacker News stands in as the practitioner forum.
- **Stack Overflow and Server Fault**: blocked for the research agent.
- **G2 and Gartner Peer Insights**: HTTP 403; PeerSpot and AWS Marketplace
  reviews stand in.
- **No interviews**: the issue framing leaves them out of this slice.

### Evidence weight

- Most search hits on this topic are vendor blogs (hoop.dev, Bytebase,
  StrongDM, Teleport). They show how vendors frame the problem and are never
  counted as demand. Vendor surveys (CyberArk, Teleport, Redgate) are labeled.
- Few practitioners state their team size, so the segment of a source is often
  inferred from context (fintech, healthcare, SOC 2, PCI DSS) and flagged.
- The practitioner account is one person, who is also Grant's maintainer: it
  is first-hand but cannot be independent, and it describes a regulated
  mid-sized company, at the edge of the first segment. A need backed by it
  alone is marked so and stays to be confirmed by interviews.
- Each finding is tagged: **Desk** (sourced link), **Maintainer**
  (practitioner account), **Both**, or **Assumption** (no source).
- Ratings in section 4: **strong** means several independent practitioner
  sources; **moderate** means some practitioner sources plus vendor activity,
  or one first-hand account backed by indirect desk evidence; **weak** means
  mostly vendor claims or a single anecdote.

## 2. Segments

Grant targets **small and mid-sized self-hosting teams** first (roughly 10 to
200 developers, few or no dedicated DBAs) and **regulated enterprises** second.

The practices reported run from fully open to fully locked: everyone shares one
user in young companies ([HN 35187146]); a shared read-only role whose password
sits in a vault or an env file ([Serban]); a web query tool on a read-only user
or a replica ([Molly Struve], [HN 43339574]); home-built just-in-time access
through Slack or GitHub Actions ([note.com], [FollowAnalytics], [Picus]); a
broker with request, approval and expiry ([GitLab runbook]); no direct access
at all, a DBA or ops team running scripts from tickets ([Runops],
[HN 29563226]). The Infra founders sum up the same spread by size: large teams
lock developers out, small ones give everyone admin, mid-sized ones build
tooling or onboard by hand ([Infra]).

| | Small and mid-sized teams | Regulated enterprises |
|---|---|---|
| Default today | Broad or shared access, a read replica behind Metabase or Blazer, transactions and care ([HN 35187146], [HN 43339574], [Molly Struve]) | No direct access: tickets, a DBA or ops team, change boards, a broker ([Runops], [HN 29563226], [GitLab runbook]); a bastion plus a service-desk ticket (maintainer's account (questionnaire, 2026-11-30)) |
| Trigger to change | Headcount growth, a first SOC 2, an offboarding, an incident ([Stackify], via search summary; [Serban]) | Audit findings, a new CISO, ISO 27001 or PCI DSS work ([Runops] comments; maintainer's account (questionnaire, 2026-11-30)) |
| Main pain | Shared credentials, no attribution, fat-finger writes ([Serban], [HN 29022813]) | Gatekeeper throughput, slow requests, audit evidence ([Runops]; maintainer's account (questionnaire, 2026-11-30)) |
| Buying behavior | Priced out of Teleport and StrongDM; want open source, self-hosted, SSO without a sales call ([Infra], [HN 41873439]) | Pay per seat, weigh vendor trust, wary of handing core operations to a vendor ([Runops] comments) |
| Who decides | **Assumption:** the CTO or first security hire preparing SOC 2 | A CISO setting directives (maintainer's account (questionnaire, 2026-11-30)) |

**What differs, in short.** Small teams need to *add* control without slowing
anyone down; regulated enterprises need to *remove* friction from controls they
already have. The same product can serve both only if its defaults are light
and its rules can be tightened.

## 3. Personas

Each item is tagged with what backs it. "Segments" closes each persona with
where the two segments differ.

### 3.1 Requesters: developers, analysts, support

**Jobs to be done**

- **Both.** Investigate a production bug with ad-hoc reads, often complex SQL,
  then leave ([GitLab runbook]; maintainer's account (questionnaire,
  2026-11-30)).
- **Both.** Fix data no feature covers: a one-off or bulk UPDATE or DELETE,
  less often than reads ([HN 29563226]; maintainer's account (questionnaire,
  2026-11-30)).
- **Desk.** Answer a business question or look up a customer; in small
  companies non-engineers learn SQL and query production, or engineers do it
  on the side ([HN 35187146], [HN 43339574]).
- **Desk.** Ship schema changes as migrations reviewed in pull requests
  ([HN 40036536]).

**What they use today**

- **Desk.** Shared read-only credentials, a bastion or SSH tunnel, an env file
  ([Serban]); their own client (DataGrip, DBeaver), which StrongDM reviewers
  value keeping ([PeerSpot StrongDM]).
- **Both.** Asking a privileged colleague to run it: an SRE at GitLab
  ([GitLab runbook]); a DBA or an IT request (maintainer's account
  (questionnaire, 2026-11-30)).
- **Maintainer.** A Windows bastion running SSMS plus a service-desk ticket
  that must be justified (maintainer's account (questionnaire, 2026-11-30)).
- **Desk.** Self-discipline on writes: open a transaction, write the WHERE
  first, check the row count ([HN 29022813], [HN 24910528]).

**Pains**

- **Both.** Waiting. A fintech infra team spent about 80% of its time running
  others' scripts ([Runops]); 24-hour access requests ([HN 29563226]); slow
  ticket answers (maintainer's account (questionnaire, 2026-11-30)).
- **Maintainer.** Complex connection: a bastion capped at two concurrent
  sessions, so developers disconnect each other, and a slow, unstable sign-in
  through the password manager (maintainer's account (questionnaire,
  2026-11-30)).
- **Maintainer.** Rules that change with security directives without the team
  being told (maintainer's account (questionnaire, 2026-11-30)).
- **Both.** Fear of the fat-finger: UPDATE without WHERE, about monthly in one
  organization ([HN 29022813]); UPDATE without WHERE, unintended triggers and
  table locks did run in production (maintainer's account (questionnaire,
  2026-11-30)).
- **Desk.** Repeated manual account setup ([note.com], vendor-told).
- **Desk.** Friction drives bypass: 63% say employees bypass controls to move
  faster ([CyberArk survey], vendor-commissioned, not database-specific).

**What would make them adopt**

- **Both.** Speed and simplicity: less friction to request rights, simple
  statements approved automatically (maintainer's account (questionnaire,
  2026-11-30)); approval in the chat tool they already use ([GitLab runbook],
  [note.com], [FollowAnalytics]).
- **Both.** Keep their own client, no local credentials or VPN ([Runops],
  [PeerSpot StrongDM], [hoop#2192]); a web editor is acceptable only with
  advanced autocompletion, formatting and syntax highlighting (maintainer's
  account (questionnaire, 2026-11-30)).
- **Maintainer.** Fewer constraints outside production (maintainer's account
  (questionnaire, 2026-11-30)).
- **Assumption.** Requesters do not buy; they resist anything slower than the
  shared password they have today.

**Segments.** Small teams' requesters have access already and would lose
convenience; regulated requesters lack access and would gain speed
(**Assumption**, from the segment table above).

### 3.2 Approvers: team leads, database owners

**Jobs to be done**

- **Desk.** Decide fast whether a request is justified, scoped and time-bound:
  GitLab approvers check the linked issue and the roles asked for, identity
  being already verified by the identity provider ([GitLab approval]).
- **Desk.** Split who approves what: managers approve read-only, SREs or DBREs
  read-write, some managers single-customer writes but not bulk ones
  ([GitLab approval]); data owners grant up to 90 days, two hours for
  sensitive data, at Grab per a former engineer ([HN 35187146]).

**What they use today**

- **Desk.** A Slack channel with a bot, forwarded to a managers' channel when
  the manager is away ([GitLab approval]); pull request review of migrations
  and fix scripts, sometimes two approvers ([HN 29563226]); change advisory
  boards in regulated shops ([HN 29563226]).
- **Maintainer.** A few people hold all rights; everyone else goes through the
  DBA or an IT request (maintainer's account (questionnaire, 2026-11-30)).

**Pains**

- **Both.** The approver is a bottleneck: a few holders of all rights carry
  every request, and out-of-hours emergencies only they can handle
  (maintainer's account (questionnaire, 2026-11-30)); the Runops gatekeeper
  queue ([Runops]).
- **Desk.** Approving a session hides what will run: a governed Bytebase user
  asked to approve a read and see its result ([bytebase#18347]); an approval
  that ignores environment scope ([bytebase#21545]).
- **Desk.** The approver does not bear the consequences of a risky fix
  ([HN 29563226]).
- **Desk.** Missing basics: request expiry, a comment on rejection
  ([kviklet#495], [kviklet#506]).

**What would make them adopt**

- **Desk.** Four-eyes review modeled on pull requests, Kviklet's whole pitch
  ([Kviklet]).
- **Both.** Fewer requests to look at: low-risk statements approved by rule
  (maintainer's account (questionnaire, 2026-11-30)), approvers split by risk
  ([GitLab approval]).
- **Assumption.** Small-team approvers are not budget holders; they follow
  what the CTO or security lead picks.

**Segments.** In small teams the approver is a peer or lead and approval must
take minutes; in regulated ones it is a DBA, a database owner or IT, with
separation of duties to show (**Desk**: [GitLab approval], [HN 29563226];
**Maintainer**).

### 3.3 Operators: DBAs, SREs, platform engineers

**Jobs to be done**

- **Desk.** Grant and revoke without manual onboarding and offboarding
  ([Infra]); rotate shared credentials when someone leaves ([Serban]).
- **Both.** Keep emergency access available: a superuser role reserved for
  incidents at GitLab ([GitLab runbook], [GitLab approval]); out-of-hours fixes
  only by those holding all rights (maintainer's account (questionnaire,
  2026-11-30)).
- **Desk.** Protect the database from heavy statements: a read-only replica
  with a 15 s timeout at GitLab ([GitLab handbook], via search summary); a
  query-time cap asked of Kviklet ([kviklet#597]).

**What they use today**

- **Desk.** Running others' scripts ([Runops]); home-built JIT tools later
  replaced for their upkeep ([note.com], vendor-told); database roles plus
  pgaudit ([HN 35187146]); Vault dynamic credentials, Dex ([Infra] comments).
- **Maintainer.** A Windows bastion, Active Directory, on-premises servers and
  AWS RDS; secrets moving to AWS Secrets Manager; Entra ID or Keycloak as the
  target identity provider (maintainer's account (questionnaire,
  2026-11-30)).
- **Maintainer.** Bytebase was recommended by a DevOps colleague but not
  adopted (maintainer's account (questionnaire, 2026-11-30)).

**Pains**

- **Desk.** Toil and home-built tooling to maintain ([Runops], [note.com]).
- **Desk.** Commercial brokers are complex: self-hosted Teleport setup and RBAC
  hard, one setup per database type ([PeerSpot Teleport], [AWS Teleport]); a
  StrongDM desktop client on every machine ([AWS StrongDM]).
- **Desk.** The access tool must not be a single point of failure during an
  incident; proxies raise lock-out and exit concerns ([Infra], [JumpWire]).
- **Maintainer.** A bastion capped at two concurrent sessions (maintainer's
  account (questionnaire, 2026-11-30)).

**What would make them adopt**

- **Desk.** Open source likely to stay open, self-hosted inside their network,
  SSO without a sales call ([Infra], [HN 41873439], [Inquery]).
- **Desk.** Configuration as code: env vars, a config file, Terraform
  ([kviklet#483], [kviklet#484], [JumpWire]).
- **Both.** Integration with what they run: AWS Secrets Manager and IAM
  authentication ([kviklet#508], [kviklet#507]); Active Directory today,
  Entra ID or Keycloak tomorrow (maintainer's account (questionnaire,
  2026-11-30)).

**Segments.** Small teams have no DBA: the operator is a developer or one SRE,
so install and upkeep must be light (**Desk**: [Infra]). Regulated teams have
DBAs and a service desk, and need the tool to fit identity and secret
infrastructure already in place (**Maintainer**).

### 3.4 Checkers: security, compliance, auditors

**Jobs to be done**

- **Both.** Answer who ran what, on which record, when, for SOC 2, ISO 27001
  or a regulator ([Serban]); know who did what (maintainer's account
  (questionnaire, 2026-11-30)).
- **Both.** Restrict access to production data, and write access further,
  under ISO 27001 and the ANSSI recommendations (maintainer's account
  (questionnaire, 2026-11-30), observed from the engineering side); show
  separation of duties ([SQLServerCentral 2004], [tek-tips], both dated).

**What they use today**

- **Desk.** pgaudit on a shared role, which names the role, not the person
  ([Serban]); Teleport or StrongDM session recordings, praised for SOC 2 and
  ISO audits ([PeerSpot StrongDM]); heavy, auditable ticket workflows
  ([HN 29563226]); strong monitoring where the team is too small to separate
  roles ([SQLServerCentral SOX], via search summary).

**Pains**

- **Desk.** Shared roles break attribution; offboarding blurs past activity
  ([Serban], whose author sells a competing product).
- **Desk.** Session recordings are hard to search or share ([Serban],
  [PeerSpot Teleport]); generic TCP sessions record metadata only
  ([AWS StrongDM]); audit lost with a deleted connection ([kviklet#592]).
- **Desk.** Standing access is the norm: 91% say at least half of privileged
  access is always on, 1% run full JIT ([CyberArk survey],
  vendor-commissioned).
- **Desk.** Audit pressure in finance: 81% of finance organizations audited in
  the past year ([Redgate finance], vendor).

**What would make them adopt**

- **Desk.** Per-person identity and a searchable, statement-level trail usable
  as evidence ([PeerSpot StrongDM], [Serban]).
- **Assumption.** In small teams the checker is the CTO or first security hire,
  who holds the budget and the audit deadline.

**Segments.** Small teams want evidence for a first SOC 2 at low cost;
regulated enterprises want enforcement of directives that change over time,
and a trail that shows them applied (**Desk**: [Serban], [Redgate finance];
**Maintainer**). Slice 3 (`compliance.md`) covers what the standards require.

### 3.5 AI agents acting for a user

A new requester in 2026: a coding or operations agent that runs SQL on a
person's behalf.

**Jobs to be done**

- **Both.** Run diagnostic reads, and DML or DDL under policy, for the person
  who delegated it (maintainer's account (questionnaire, 2026-11-30); agents
  given an identity and a safety layer by [rmBug] and [Faz]).

**What they use today**

- **Desk.** Kviklet's enterprise tier lets agents act through an MCP server
  under the user's permissions and reviews ([Kviklet]); Bytebase has an open
  issue to give the operating agent a real identity ([bytebase#21164]).
- **Assumption.** Elsewhere, agents reuse the developer's own credentials or
  connection string, so the trail cannot tell them apart.

**Pains**

- **Desk.** Over-privilege: 70% of leaders see AI systems with more access than
  a human in the same role ([Teleport AI report], vendor, via search summary).
- **Desk.** Practitioners call production write access for agents reckless
  and ask for read-only, reviewed changes, isolated copies and a clear owner
  ([HN 47911512]).

**What would make them adopt**

- **Maintainer.** A person delegates a subset of their own rights to their
  agent, for a session or longer, and Grant enforces the policies (maintainer's
  account (questionnaire, 2026-11-30)).
- **Assumption.** Every agent action recorded under both the agent and the
  person who delegated, so accountability stays with a human.

**Segments.** **Assumption:** small teams adopt agents first and with fewer
rules; regulated enterprises will require the delegation to be approved and
bounded like any other access. AI use in database management rose from 15% to
44% in a year ([Redgate 2026], vendor).

## 4. Evidence for each candidate scope

| Scope | Rating | Reason |
|---|---|---|
| Access requests and expiry | Strong | Several independent practices (GitLab, Grab, note.com, FollowAnalytics, Picus, Inquery's interviews) plus the maintainer's slow tickets; vendor surveys show standing access is still the norm |
| Statement policies | Strong | Many first-person incidents and explicit asks for guardrails; the maintainer names the rules wanted; enforcement by parsing is best-effort and free substitutes exist |
| SQL editor or query gateway | Moderate | Web query tools are used and statement capture serves audit, but engineers pull toward their own clients |
| Schema change review | Weak | The need is real but already served by migrations reviewed in pull requests |
| Sensitive data masking | Weak | Moderate in regulated contexts and for support staff, absent from the maintainer's answers, and covered by free database features |
| Break-glass access | Moderate | Becomes necessary once standing access goes; one public practice and a first-hand failure mode, mostly vendor content otherwise |
| AI agent delegation | Weak | Emerging: vendor launches and surveys, one first-hand wish, practitioners wary |
| Auto-approval of low-risk statements | Moderate | Indirect desk evidence (approvers split by risk, friction drives bypass) plus an explicit first-hand ask |
| Lighter rules outside production | Weak | One first-hand ask and one indirect signal; nothing else found |

Not a candidate but the ground under all of them: **per-person identity and an
attributable audit trail** is the strongest need found, in both segments
([Serban], [PeerSpot StrongDM], [Infra], [note.com]; maintainer's account
(questionnaire, 2026-11-30)).

### 4.1 Access requests and expiry: strong

- **Desk.** Time-bound access with approval is practiced: 12 h expiry and
  manager approval at GitLab ([GitLab runbook]); up to 90 days, two hours for
  sensitive data, at Grab ([HN 35187146]); Slack-driven temporary users
  ([note.com], [FollowAnalytics], [Picus]); temporary access common among
  engineers Inquery interviewed ([Inquery]).
- **Desk.** Users of existing tools ask for request expiry ([kviklet#495]).
- **Desk.** Only 1% run full JIT; 66% say access reviews delay projects
  ([CyberArk survey], vendor-commissioned).
- **Maintainer.** Tickets are slow and must be justified; rules change without
  notice (maintainer's account (questionnaire, 2026-11-30)).

### 4.2 Statement policies: strong

- **Desk.** UPDATE without WHERE is a shared experience; commenters rely on
  MySQL safe-updates, pg-safeupdate or client refusals, and some want WHERE
  mandatory by configuration ([HN 29022813], [HN 24910528]); pg-safeupdate is
  packaged for current PostgreSQL ([pg-safeupdate], [Supabase pg-safeupdate],
  via search summary).
- **Desk.** A Kviklet user asks for warnings on writes to given tables, with
  acknowledgment recorded; the maintainer floated a pre-execute webhook (warn,
  acknowledge, require approval, deny), likely paid, and the requester cannot
  pay for enterprise ([kviklet#609]).
- **Desk.** Statement timeouts and query caps ([GitLab handbook], via search
  summary; [kviklet#597]); an extra approval for unsafe migrations such as DROP
  TABLE ([HN 19880334], via search summary).
- **Maintainer.** Wanted: no UPDATE or DELETE without WHERE, no DDL outside
  migrations, read-only by default, guards against triggers and locks; these
  are examples, and a full inventory of such rules is needed (maintainer's
  account (questionnaire, 2026-11-30)).
- **Against.** Kviklet's maintainer calls statement parsing brittle, fit for
  avoiding mistakes rather than compliance, with database roles as the real
  enforcement ([kviklet#609]); a read-only user is not automatically safe
  ([HN 47911512]); client settings and extensions are free.

### 4.3 SQL editor or query gateway: moderate

- **Desk.** Web query tools on read-only users already serve ad-hoc reads
  ([Molly Struve], [HN 43339574], [PostHog handbook], via search summary);
  note.com moved to a web SQL editor ([note.com], vendor-told); Kviklet runs
  reviewed statements in a web UI with credentials hidden ([Kviklet]).
- **Desk.** Statement-level capture beats session recordings for audit
  ([Serban], [AWS StrongDM]); approve-a-read-then-see-the-result is asked for
  ([bytebase#18347]).
- **Against.** Engineers value their own clients ([PeerSpot StrongDM]);
  hoop.dev users ask for native-client credentials, even native-only
  ([hoop#2192], [hoop#2193]); a web query tool on production data is itself a
  target ([HN 49206130]); proxies raise single-point-of-failure concerns
  ([JumpWire]).
- **Maintainer.** Ideally their own IDE; a web editor only with advanced
  autocompletion, formatting and syntax highlighting (maintainer's account
  (questionnaire, 2026-11-30)).

### 4.4 Schema change review: weak

- **Desk.** Schema changes overwhelmingly go through migrations reviewed in
  pull requests (Flyway, Liquibase, EF Core, Rails); larger shops add DBA
  review ([HN 40036536], [HN 19880334], via search summary); migration
  linters exist ([Squawk], via search summary).
- **Against.** Nobody in the 2024 thread complained of a missing tool; pains
  were rollbacks and discipline ([HN 40036536]).
- **Maintainer.** Schemas are managed by EF Core migrations; the ask is to
  block DDL outside them, a statement policy, not a review UI (maintainer's
  account (questionnaire, 2026-11-30)).

### 4.5 Sensitive data masking: weak

- **Desk.** Masking came before wider access at DEV ([Molly Struve]) and was a
  requirement at note.com ([note.com], vendor-told); StrongDM reviewers miss
  column restrictions ([AWS StrongDM]); support sees more financial data than
  needed ([rmBug]); vendors charge for it ([HN 41873439], [Bytebase pricing]).
- **Against.** Writing masked values back over real data worries users
  ([hoop.dev HN]); views, PostgreSQL Anonymizer, SQL Server dynamic data
  masking and sanitized copies are free ([Molly Struve] comments,
  [HN 49534574]).
- **Maintainer.** Not raised (maintainer's account (questionnaire,
  2026-11-30)).

### 4.6 Break-glass access: moderate

- **Desk.** GitLab keeps an incident superuser role and an urgent on-call path
  ([GitLab approval]); emergency access with manager sign-off ([HN 29563226]);
  operators fear the access tool failing mid-incident ([Infra]).
- **Maintainer.** Out-of-hours emergencies can only be handled by the few with
  all rights (maintainer's account (questionnaire, 2026-11-30)).
- **Against.** Nearly every search hit on database break-glass is hoop.dev
  marketing; no postmortem was found; an Ask HN on debugging without data did
  not raise it ([HN 49534574]).
- **Assumption.** Break-glass is the condition for removing standing access,
  not a separate pull.

### 4.7 AI agent delegation: weak

- **Desk.** Launches give agents an identity and guardrails ([rmBug], [Faz]);
  Kviklet and Bytebase move toward agent identity ([Kviklet],
  [bytebase#21164]); vendor surveys report over-privileged AI and rising use
  ([Teleport AI report], [Redgate 2026]).
- **Against.** The one practitioner thread read is mostly wary of agents
  writing to production ([HN 47911512]).
- **Maintainer.** Very useful if agents could run DDL or DML under policies,
  with a delegated subset of the user's rights (maintainer's account
  (questionnaire, 2026-11-30)).

### 4.8 Auto-approval of low-risk statements: moderate

- **Desk.** Approval is already tiered by risk at GitLab ([GitLab approval]);
  Bytebase's editor runs reads without approval while writes go through review
  ([bytebase#18347]); Kviklet's proposed policy levels run from warn to deny
  ([kviklet#609]); gatekeeper queues and review delays push people to bypass
  ([Runops], [CyberArk survey]).
- **Maintainer.** Simple statements approved automatically would drive
  adoption (maintainer's account (questionnaire, 2026-11-30)).
- **Open.** What counts as low risk is not settled by any source; it depends
  on the statement policies of 4.2.

### 4.9 Lighter rules outside production: weak

- **Maintainer.** Fewer constraints outside production would drive adoption
  (maintainer's account (questionnaire, 2026-11-30)).
- **Desk.** Indirect: Bytebase users rely on environment-scoped approval
  rules ([bytebase#21545]); teams debug on sanitized non-production copies
  ([HN 49534574]).
- **Assumption.** Teams expect policies per environment; whether Grant should
  govern non-production databases at all is open.

## 5. Recurring complaints about existing tools

| Complaint | Evidence |
|---|---|
| Too expensive for small teams | Teleport and StrongDM out of reach, Teleport Enterprise worth less than the time it saves ([Infra], [HN 41873439]) |
| Sales-led, opaque or per-seat pricing | Contact-sales quotes from $24,000 ([HN 30791233]); per-seat StrongDM and Teleport ([AWS StrongDM], [AWS Teleport]); $395 per database judged steep ([JumpWire]); Bytebase Enterprise on request ([Bytebase pricing]) |
| License change and lock-in | Teleport Community Edition limited to small companies from v16, strongly disliked ([teleport#39158]); wish for an option that stays open ([HN 41873439]) |
| SSO behind the paywall | OIDC with Keycloak enterprise-only in Teleport ([teleport#39158]); Bytebase Community without OIDC ([Bytebase pricing]); Kviklet's SAML and role sync paid ([Kviklet]); top-tier SSO common across SaaS ([SSO tax report], via search summary) |
| Audit, approval and JIT behind the paywall | Bytebase Community lacks audit log, approval, JIT and masking, tier inferred from the pricing table ([Bytebase pricing]); Kviklet's role-based approval and policy hooks paid ([Kviklet], [kviklet#609]) |
| Complex setup and RBAC | Self-hosted Teleport hard to set up, per-database setup ([PeerSpot Teleport], [AWS Teleport]); heavy StrongDM onboarding ([PeerSpot StrongDM]) |
| Clients and proxies to deploy | A StrongDM desktop client per machine ([AWS StrongDM]); `tsh` builds to maintain ([HN 41873439]); a proxy as single point of failure ([JumpWire]) |
| Session-only or weak audit | Recordings hard to search, not downloadable; metadata-only TCP sessions ([Serban], [PeerSpot Teleport], [AWS StrongDM]) |
| Unclear positioning | A CTO could not tell what an access gateway does ([hoop.dev HN]) |
| Home-grown bastions | Two concurrent sessions, slow and unstable sign-in, slow tickets, rules changed without notice (maintainer's account (questionnaire, 2026-11-30)) |

## 6. Open questions

To verify with practitioner interviews in a later milestone:

1. How many small and mid-sized teams have removed standing access, and how
   long an approval they accept before reverting to a shared password? No
   survey measures this for databases.
2. Is per-person, short-lived access through the user's own client enough, or
   do checkers require statement-level capture that only an editor or a
   gateway gives?
3. Which statement rules matter most? The maintainer's list is a start; a full
   inventory (writes without WHERE, DDL outside migrations, triggers, locks,
   timeouts, sensitive tables) needs more voices, per engine.
4. What may be approved automatically, and who answers for an auto-approved
   statement that goes wrong?
5. Who approves in a team with no DBA, and how out-of-hours emergencies should
   work: who may break glass, who is told, what is reviewed afterward.
6. Which engines come first: the only first-hand account is SQL Server, while
   PostgreSQL leads developer surveys ([Stack Overflow 2025], not opened,
   figure from secondary sources).
7. Would teams put an access tool in the data path, given the
   single-point-of-failure objection, or only in the control path?
8. Do small teams need masking at all, or only regulated ones with support
   staff?
9. Would teams let agents write to production under delegated rights, and for
   how long should a delegation last?
10. Should Grant govern non-production databases, with lighter rules, or leave
    them alone?
11. Which integrations are needed on day one: Active Directory, Entra ID,
    Keycloak, AWS Secrets Manager, IAM database authentication?
12. Does the desk picture hold on the sources that could not be read (Reddit,
    Stack Overflow, G2, Gartner)?

<!-- Link targets, all read on 2026-11-30. -->

[AWS StrongDM]: https://aws.amazon.com/marketplace/reviews/reviews-list/prodview-57vja26o4xz66?rating=3
[AWS Teleport]: https://aws.amazon.com/marketplace/reviews/reviews-list/prodview-fnmgbsyr3kwko?page=6
[bytebase#18347]: https://github.com/bytebase/bytebase/issues/18347
[bytebase#21164]: https://github.com/bytebase/bytebase/issues/21164
[bytebase#21545]: https://github.com/bytebase/bytebase/issues/21545
[Bytebase pricing]: https://www.bytebase.com/pricing
[CyberArk survey]: https://itwire.com/guest-articles/guest-research/new-study-only-1-of-organisations-have-fully-adopted-just-in-time-privileged-access-as-ai-driven-identities-rapidly-increase.html
[Faz]: https://news.ycombinator.com/item?id=48008603
[FollowAnalytics]: https://medium.com/followanalytics/improving-database-security-at-followanalytics-with-aws-iam-database-authentication-and-consoleme-d00ea8a6edef
[GitLab approval]: https://runbooks.gitlab.com/teleport/teleport_approval_workflow/
[GitLab handbook]: https://handbook.gitlab.com/handbook/engineering/infrastructure/core-platform/data_stores/database/doc/gitlab-com-database/
[GitLab runbook]: https://runbooks.gitlab.com/teleport/Connect_to_Database_Console_via_Teleport/
[HN 19880334]: https://news.ycombinator.com/item?id=19880334
[HN 24910528]: https://news.ycombinator.com/item?id=24910528
[HN 29022813]: https://news.ycombinator.com/item?id=29022813
[HN 29563226]: https://news.ycombinator.com/item?id=29563226
[HN 30791233]: https://news.ycombinator.com/item?id=30791233
[HN 35187146]: https://news.ycombinator.com/item?id=35187146
[HN 40036536]: https://news.ycombinator.com/item?id=40036536
[HN 41873439]: https://news.ycombinator.com/item?id=41873439
[HN 43339574]: https://news.ycombinator.com/item?id=43339574
[HN 47911512]: https://news.ycombinator.com/item?id=47911512
[HN 49206130]: https://news.ycombinator.com/item?id=49206130
[HN 49534574]: https://news.ycombinator.com/item?id=49534574
[hoop#2192]: https://github.com/hoophq/hoop/issues/2192
[hoop#2193]: https://github.com/hoophq/hoop/issues/2193
[hoop.dev HN]: https://news.ycombinator.com/item?id=40978034
[Infra]: https://news.ycombinator.com/item?id=31410688
[Inquery]: https://news.ycombinator.com/item?id=35082508
[JumpWire]: https://news.ycombinator.com/item?id=33818183
[Kviklet]: https://github.com/kviklet/kviklet
[kviklet#483]: https://github.com/kviklet/kviklet/issues/483
[kviklet#484]: https://github.com/kviklet/kviklet/issues/484
[kviklet#495]: https://github.com/kviklet/kviklet/issues/495
[kviklet#506]: https://github.com/kviklet/kviklet/issues/506
[kviklet#507]: https://github.com/kviklet/kviklet/issues/507
[kviklet#508]: https://github.com/kviklet/kviklet/issues/508
[kviklet#592]: https://github.com/kviklet/kviklet/issues/592
[kviklet#597]: https://github.com/kviklet/kviklet/issues/597
[kviklet#609]: https://github.com/kviklet/kviklet/issues/609
[Molly Struve]: https://dev.to/molly/how-to-give-engineers-filtered-database-access-8b6
[note.com]: https://dev.to/bytebase/how-notecom-implements-just-in-time-jit-database-access-control-with-bytebase-55nk
[PeerSpot StrongDM]: https://www.peerspot.com/products/strongdm-pros-and-cons
[PeerSpot Teleport]: https://www.peerspot.com/products/teleport-pros-and-cons
[pg-safeupdate]: https://github.com/eradman/pg-safeupdate
[Picus]: https://medium.com/picus-security-engineering/providing-least-privilege-access-for-aws-aurora-postgres-database-with-chatops-83a5f99ee824
[PostHog handbook]: https://posthog.com/handbook/scaled-customer-success/data
[Redgate 2026]: https://www.red-gate.com/our-company/newsroom/press-releases/redgate-unveils-2026-state-of-the-database-landscape-report-organizations-are-moving-faster-with-data-and-ai-than-they-can-safely-control/
[Redgate finance]: https://www.red-gate.com/our-company/newsroom/press-releases/81-of-finance-organizations-hit-by-audits-in-12-months-as-hybrid-database-complexity-reaches-a-breaking-point/
[rmBug]: https://news.ycombinator.com/item?id=47597648
[Runops]: https://news.ycombinator.com/item?id=26385434
[Serban]: https://dev.to/alex_serban/if-someone-asked-you-who-accessed-your-production-database-last-tuesday-could-you-answer-1nip
[SQLServerCentral 2004]: https://www.sqlservercentral.com/forums/topic/no-dbas-allowed-access-to-production-db-servers/page/2
[SQLServerCentral SOX]: https://www.sqlservercentral.com/blogs/sox-in-the-city-preparations-for-audit
[Squawk]: https://pypi.org/project/squawk-cli
[SSO tax report]: https://dev.to/topickz/the-sso-tax-report-2026-dfk
[Stack Overflow 2025]: https://survey.stackoverflow.co/2025/technology/
[Stackify]: https://stackify.com/production-access/
[Supabase pg-safeupdate]: https://supabase.com/docs/guides/database/extensions/pg-safeupdate
[tek-tips]: https://www.tek-tips.com/threads/segregation-of-duties-and-making-auditors-happy.1207046
[Teleport AI report]: https://www.infoq.com/news/2026/03/teleport-ai-report
[teleport#39158]: https://github.com/gravitational/teleport/discussions/39158
