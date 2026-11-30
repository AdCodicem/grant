# Compliance drivers

What SOC 2, ISO/IEC 27001, PCI DSS and GDPR require about access to production
databases, what an auditor asks to see, and which capability of Grant could
produce that evidence. Deliverable of slice 3 of [M00](../milestones/M00.md).
Every source was read on 2026-11-30 unless stated otherwise; a statement
without a source is marked **Assumption**.

## Purpose and method

The positioning ADR (slice 4) has to decide what Grant does first. Buyers of
access governance tools buy evidence for an audit as much as security, so this
document lists the requirements that touch access to production data and asks,
for each one, whether a tool can produce what the auditor samples.

### Frameworks and how each was read

| Framework | Version | How it was read |
| --- | --- | --- |
| SOC 2 | Trust Services Criteria 2017, revised points of focus 2022 | Secondary sources. The [AICPA text][aicpa-tsc] sits behind a registration wall and was not read; criterion wording and point-of-focus titles come from the [Cloudaware control library][cw-cc6], the 2022 changes from [Barr Advisory][barr], evidence from a practitioner checklist ([Iden][iden]). |
| ISO/IEC 27001 | 27001:2022 Annex A, guidance of ISO/IEC 27002:2022 | Secondary sources. Both are paywalled ([27001][iso-27001], [27002][iso-27002]); control ids and titles are reliable, guidance comes from the [ISMS.online control explainers][isms-5-3], a paraphrase of 27002. |
| PCI DSS | v4.0.1, June 2024 | Primary text. The [PCI SSC library][pci-lib] requires accepting a license, so the identical PDF republished by [Middlebury College][pci-pdf] was read. |
| GDPR | Regulation (EU) 2016/679 | Primary text through the [gdpr-info.eu][gdpr-32] mirror of the [official text][gdpr-oj]; the CNIL logging recommendation and the EDPB pseudonymisation guidelines on their official pages. |
| DORA | Delegated Regulation (EU) 2024/1774 (ICT risk management RTS) | Primary text through the [SpringLex][dora-21] mirror of the [official text][dora-oj] (EUR-Lex refused automated fetching). |
| NIS2 | Implementing Regulation (EU) 2024/2690 | Primary text through a [UCL-hosted copy][nis2-ucl] of the [official text][nis2-oj]. |
| HIPAA | Security Rule, 45 CFR Part 164 Subpart C | Primary text through [Cornell LII][hipaa-312] (official: [eCFR][hipaa-ecfr]). |
| ANSSI | PA-022 secure administration guide; "Les essentiels" relational databases v1.0 | Primary, official ANSSI publications. PA-022 was read in its official English translation, v2.0 of 2018 ([ANSSI PA-022 EN][anssi-pa022]); see [France](#france-anssi-acpr-eba) for the version caveat. |
| ACPR, EBA | ACPR IT risk notice (2021), ACPR DORA notice (2024), EBA/GL/2019/04 as amended in 2025 | Primary, official ACPR and EBA publications. |

### Grant capabilities used in the mapping

The candidate scope of Grant, as the [issue][issue-4] frames it. Short-lived
database accounts are part of **AR** (the Credentials module would issue them).

| Code | Capability |
| --- | --- |
| **AR** | Access requests: a justification, approval by someone other than the requester, a time-bound grant that expires, a short-lived database account per person |
| **AT** | Append-only audit trail of requests, approvals, grants, revocations and sessions |
| **SP** | Statement policies, for example read-only grants or blocking `UPDATE` and `DELETE` without `WHERE` |
| **QG** | Query gateway that records every statement per person |
| **SCR** | Schema change review: DDL and data fixes reviewed and approved before they run |
| **MK** | Masking or pseudonymization of sensitive data in results |
| **BG** | Break-glass: an emergency path, approved after the fact and logged |

### Caveats

- None of the four main frameworks names databases as a control object except
  PCI DSS 7.2.6 and the ISO 27002 guidance of 5.3 and 8.32; everywhere else a
  database is in scope because it is a system component or an information
  asset holding the regulated data ([PCI DSS][pci-pdf], [ISMS.online
  5.3][isms-5-3], [ISMS.online 8.32][isms-8-32]).
- SOC 2, ISO 27001 and GDPR set no review frequency, MFA mandate or log
  retention period: the company sets them in its policy and the auditor holds
  it to them ([Barr Advisory][barr], [ISMS.online 8.15][isms-8-15],
  [GDPR Art. 32][gdpr-32]). PCI DSS is the one that fixes numbers.
- The milestone's review ([M00 review](../reviews/M00.md)) corrected the
  conclusions on time-bound grants, log protection and the CNIL
  recommendation; the tables are unchanged.
- "Evidence an auditor expects" is practice, not text: it comes from the
  practitioner sources cited, and for ISO and GDPR it is an **Assumption**
  drawn from the controls' wording.

[aicpa-tsc]: https://www.aicpa-cima.com/resources/download/2017-trust-services-criteria-with-revised-points-of-focus-2022
[cw-cc6]: https://ce.prod.cloudaware.com/frameworks/soc-2/cc6/
[barr]: https://www.barradvisory.com/resource/whats-new-with-soc-2/
[iden]: https://www.idenhq.com/checklists/soc-2-cc6/md
[iso-27001]: https://www.iso.org/standard/27001
[iso-27002]: https://www.iso.org/standard/75652.html
[pci-lib]: https://www.pcisecuritystandards.org/document_library/
[pci-pdf]: https://www.middlebury.edu/sites/default/files/2025-01/PCI-DSS-v4_0_1.pdf
[gdpr-oj]: https://eur-lex.europa.eu/eli/reg/2016/679/oj
[dora-oj]: https://eur-lex.europa.eu/eli/reg_del/2024/1774/oj
[dora-21]: https://www.springlex.eu/en/packages/dora/rts-rmf-regulation/article-21/
[nis2-oj]: https://eur-lex.europa.eu/eli/reg_impl/2024/2690/oj
[nis2-ucl]: https://homepages.ucl.ac.uk/~ucqnmve/laws/cirnis.html
[hipaa-ecfr]: https://www.ecfr.gov/current/title-45/subtitle-A/subchapter-C/part-164/subpart-C
[issue-4]: https://github.com/AdCodicem/grant/issues/4

## SOC 2

The criteria did not change in 2022, only the points of focus; the revision
widens CC6.1 to CC6.8 to all logical access, including infrastructure, system
and service accounts ([Barr Advisory][barr]). Points of focus guide the
auditor; they are not mandatory tests. A Type 2 report covers an observation
window of commonly 3 to 12 months, so the evidence has to cover that whole
window ([soc2auditors.org][soc2-window], [ComplyJet][complyjet]).

| Id | Requirement (paraphrase) | Evidence an auditor expects | Grant | Source |
| --- | --- | --- | --- | --- |
| CC6.1 | Logical access software, infrastructure and architecture protect information assets; points of focus include managing points of access, credentials for infrastructure, and restricting confidential and personal data | Inventory of systems and owners; role configuration; register of non-human accounts with owners; personal data restricted to a purpose | AR (one controlled access point, per-person short-lived accounts instead of shared ones), QG, MK | [Cloudaware CC6][cw-cc6], [Iden][iden] |
| CC6.2 | Users are registered and authorized before credentials are issued; credentials are removed once no longer valid | Population of grants each tied to a named approver; elevated access with an expiry set at approval; access review campaigns; accounts created after approval, not before | AR, AT (the population the auditor samples) | [Cloudaware CC6][cw-cc6], [Iden][iden] |
| CC6.3 | Access is granted, changed and removed by role, with least privilege and segregation of duties; roles are reviewed | Access changes and revocations with timestamps; segregation-of-duties conflicts and how they were handled; review decisions matched to revocations | AR (no self-approval, least-privilege grant types, revocation on expiry), AT | [Cloudaware CC6][cw-cc6], [Iden][iden] |
| CC7.2 | Components are monitored for anomalies that may be security events | Logging and alerting configuration; alerts reviewed; production data access monitored | AT, QG, BG (alert on each emergency use) | [Cloudaware CC7][cw-cc7] |
| CC8.1 | Changes to infrastructure, data and software are authorized, tested, approved and tracked, with a provision for emergency changes | Change tickets with approval and tester; emergency changes approved afterwards; manual data fixes under change control | SCR, SP, BG, AT | [Cloudaware CC8][cw-cc8] |

SOC 2 is the framework a small B2B SaaS meets first, and CC6.1 to CC6.3 reach
the production database whenever it holds customer data in scope.
**Assumption**: drawn from the sources above, not from a market count.

[cw-cc7]: https://ce.prod.cloudaware.com/frameworks/soc-2/cc7/
[cw-cc8]: https://ce.prod.cloudaware.com/frameworks/soc-2/cc8/
[soc2-window]: https://soc2auditors.org/insights/soc-2-observation-period-explained/
[complyjet]: https://www.complyjet.com/blog/logging-stack-soc-2-auditor

## ISO/IEC 27001:2022

A certified organization justifies each Annex A control in its Statement of
Applicability, and the auditor checks those it implements. The 27002 guidance
is advice, not obligation ([ISMS.online 8.15][isms-8-15]).

| Id | Requirement (paraphrase) | Evidence an auditor expects | Grant | Source |
| --- | --- | --- | --- | --- |
| A.5.3 Segregation of duties | Requesting, authorizing and implementing access are done by different people; application users should not administer its database; small teams compensate with monitoring and audit trails | Segregation matrix; samples where requester, approver and implementer differ | AR (approver differs from requester, enforced), AT (the compensating control) | [ISMS.online 5.3][isms-5-3] |
| A.5.18 Access rights | The owner approves access before activation; rights are recorded centrally, reviewed regularly and on role change; temporary rights are removed when no longer needed | Request and approval records; a central register of who has what; review records; leaver revocations | AR, AT | [ISMS.online 5.18][isms-5-18] |
| A.8.2 Privileged access rights | Privileged rights go through a recorded authorization, with least privilege and an expiry; separate identities for privileged work, no shared admin logins; privileged activity logged and reviewed | Privileged database accounts with owners and approvals; expiry evidence; session logs; privileged access reviews | AR, AT, QG, BG | [ISMS.online 8.2][isms-8-2] |
| A.8.3 Information access restriction | Access is restricted per user and per operation (read, write, delete, execute); access to sensitive data is logged | Read and write separated; access logs for sensitive data | AR (read-only and read-write grants), SP, QG, MK | [ISMS.online 8.3][isms-8-3] |
| A.8.5 Secure authentication | Authentication strength fits the sensitivity of the data; MFA is one option, not a mandate | Authentication configuration | Out of scope: the identity provider; Grant can require an MFA claim before activating a grant | [ISMS.online 8.5][isms-8-5] |
| A.8.11 Data masking | Sensitive data is masked or pseudonymized according to the access policy, showing each role the minimum it needs | Masking policy; masked results for non-privileged roles | MK | [ISMS.online 8.11][isms-8-11] |
| A.8.15 Logging | Logs record user, activity, time and device, cover elevated privileges and identity administration, and are protected so that no one, administrators included, can alter the logs of their own activity | Sample log entries; proof that administrators cannot edit their own logs | AT (append-only), QG | [ISMS.online 8.15][isms-8-15] |
| A.8.18 Privileged utility programs | Tools able to override controls are restricted to authorized people and every use is logged | Authorized users of admin tools; usage logs | QG (database clients through a logged gateway), AR | [ISMS.online 8.18][isms-8-18] |
| A.8.32 Change management | Changes to production, databases named, are authorized, tested and recorded, with an emergency procedure | Change records with approval and tests; emergency changes | SCR, BG, AT | [ISMS.online 8.32][isms-8-32] |

[isms-5-3]: https://www.isms.online/iso-27002/control-5-3-segregation-of-duties/
[isms-5-18]: https://www.isms.online/iso-27002/control-5-18-access-rights/
[isms-8-2]: https://www.isms.online/iso-27002/control-8-2-privileged-access-rights
[isms-8-3]: https://www.isms.online/iso-27002/control-8-3-information-access-restriction
[isms-8-5]: https://www.isms.online/iso-27002/control-8-5-secure-authentication/
[isms-8-11]: https://www.isms.online/iso-27002/control-8-11-data-masking/
[isms-8-15]: https://www.isms.online/iso-27002/control-8-15-logging/
[isms-8-18]: https://www.isms.online/iso-27002/control-8-18-use-of-privileged-utility-programs/
[isms-8-32]: https://www.isms.online/iso-27002/control-8-32-change-management/

## PCI DSS v4.0.1

PCI DSS applies only to the cardholder data environment: systems that store,
process or transmit cardholder data and those connected to them. The
requirements that were best practice until 31 March 2025 are now mandatory. It
is the only one of the four that fixes frequencies, retention and MFA. All
rows: [PCI DSS v4.0.1][pci-pdf].

| Id | Requirement (paraphrase) | Evidence an auditor (QSA) expects | Grant |
| --- | --- | --- | --- |
| 7.2.1, 7.2.2 | Access by job function and least privilege; the guidance's example is a DBA who should not hold the system administrator's privileges | Access model; role definitions; privileged users compared with roles | AR (grant types per role) |
| 7.2.3 | Privileges are approved by authorized personnel | Documented approvals compared with assigned privileges | AR, AT |
| 7.2.4 | All accounts and privileges, third parties included, are reviewed at least every six months, with management acknowledgment and remediation | Semi-annual review records with sign-off | AR (list of grants to review), AT |
| 7.2.5, 7.2.5.1 | Application and system accounts get least privilege and are reviewed at a risk-based frequency | Service account inventory and reviews | AR (partly: the database accounts Grant manages) |
| 7.2.6 | Users query stored cardholder data only through applications or programmatic methods with role-based allowed actions; only responsible administrators query it directly | Who can query cardholder data stores directly; the list of those administrators | QG, SP (allowed actions), AR (direct access for approved administrators only) |
| 7.3.1 to 7.3.3 | An access control system enforces job-function permissions and denies all by default | System settings | AR (no standing access) |
| 8.2.1 | Every user has a unique ID; actions are attributable to a person | Account lists; no shared accounts | AR (per-person short-lived accounts) |
| 8.2.2 | Shared or generic IDs only by exception: limited in time, justified, approved by management, attributable | Exception records with justification and approval | AR, BG, AT, QG |
| 8.2.4 to 8.2.6 | Account changes are approved; leavers revoked immediately; inactive accounts disabled within 90 days | Authorization records; leaver samples; inactive account reports | AR (accounts expire by design), AT |
| 8.2.7 | Third-party remote access is enabled only for the time needed and monitored | Vendor access with enable and disable times | AR, AT, QG |
| 8.4.1, 8.4.2 | MFA for all non-console access into the cardholder data environment | MFA configuration | Out of scope: the identity provider; Grant can require an MFA claim |
| 8.6.1 | Interactive use of system accounts only by exception: time-limited, justified, approved, attributable | Exception records and logs | BG, AR, AT |
| 8.6.2, 8.6.3 | No hard-coded system account passwords; rotation by risk analysis and on suspected compromise | Configuration review; rotation evidence | AR (generated short-lived credentials, partly) |
| 10.2.1.1 | Logs capture all individual user access to cardholder data | Log configuration and samples | QG |
| 10.2.1.2 | Logs capture all actions by anyone with administrative access | Logs of admin sessions | QG, AT |
| 10.2.1.5 | Logs capture changes to credentials, including account creation and privilege elevation | Account creation and elevation events | AT (every grant and account creation) |
| 10.2.2 | Each event records user, type, time, outcome, origin and resource | Sample records | AT, QG |
| 10.3.1 to 10.3.3 | Log read access restricted, logs protected from change and promptly copied to a central store | Permissions on logs; central log store | AT (append-only, export) |
| 10.4.1, 10.4.1.1 | Security events reviewed at least daily, with automated mechanisms | SIEM rules and review evidence | Out of scope: the SIEM; AT and QG feed it |
| 10.5.1 | Logs kept at least 12 months, the last 3 immediately available | Retention configuration | AT, QG (retention) |
| 3.4.1 | PAN masked when displayed, unless a business need | Masked screens and outputs | MK |
| 6.5.1, 6.5.4 | Production changes follow approved, tested procedures; production and pre-production roles separated | Change records; role separation | SCR, SP, AT |

A merchant that fully outsources payments, for example through a hosted
payment page under SAQ A, keeps no cardholder data in its databases, so 7.2.6
and 10.2.1.x do not reach them ([PCI SSC blog][pci-saqa]). The market for these
requirements is payment processors, retailers, banks and any SaaS that stores
PAN. **Assumption**: the list of segments is inferred, not counted.

[pci-saqa]: https://blog.pcisecuritystandards.org/faq-clarifies-new-saq-a-eligibility-criteria-for-e-commerce-merchants

## GDPR

GDPR is principle-based: it names no access request, approval or log retention,
and supervisory authorities fill the gap. It applies to any processing of
personal data of people in the EU, without a certification cycle; the
"auditor" is the supervisory authority after a complaint or a breach, or a
customer's security questionnaire (**Assumption** for the latter).

| Id | Requirement (paraphrase) | Evidence expected | Grant | Source |
| --- | --- | --- | --- | --- |
| Art. 5(1)(f) | Personal data is protected against unauthorized processing by appropriate measures | Access policy and its records | AR, AT | [Art. 5][gdpr-5] |
| Art. 5(2) | The controller can demonstrate compliance | Who accessed which personal data, on what basis | AT, AR (justification per access) | [Art. 5][gdpr-5] |
| Art. 25(1) | Protection by design, such as pseudonymization serving data minimization | Pseudonymized data where identity is not needed | MK | [Art. 25][gdpr-25] |
| Art. 25(2) | Protection by default: only the data each purpose needs, and personal data is not made accessible to an indefinite number of people by default | No standing broad access to production personal data | AR (no standing access), MK | [Art. 25][gdpr-25] |
| Art. 32(1), 32(2) | Security fit to the risk, including pseudonymization, ongoing confidentiality, regular testing, and the risk of unauthorized access | Risk assessment; list of measures | MK, AR, AT, SP | [Art. 32][gdpr-32] |
| Art. 32(4) | People with access process personal data only on instructions | Access tied to a documented task | AR (justification and ticket reference) | [Art. 32][gdpr-32] |
| CNIL deliberation 2021-122 | Log access, creation, change and deletion of personal data; keep logs 6 months to 1 year (longer where justified); protect them; analyze them automatically | Logging configuration; retention policy; automated analysis | QG, AT | [CNIL][cnil-log] |
| EDPB Guidelines 01/2025 | Pseudonymization as a risk-reducing measure under Art. 25 and 32 | Pseudonymization design | MK | [EDPB][edpb-pseudo] |

The CNIL recommendation is guidance from the French authority, not binding text
([CNIL][cnil-log]).

[gdpr-5]: https://gdpr-info.eu/art-5-gdpr/
[gdpr-25]: https://gdpr-info.eu/art-25-gdpr/
[gdpr-32]: https://gdpr-info.eu/art-32-gdpr/
[cnil-log]: https://cnil.fr/la-cnil-publie-une-recommandation-relative-aux-mesures-de-journalisation
[edpb-pseudo]: https://edpb.europa.eu/news/news/2025/edpb-adopts-pseudonymisation-guidelines-and-paves-way-improve-cooperation_en

## Other frameworks

Listed only where a source shows they add something the four do not.

### DORA: just-in-time privileged and emergency access, by law

Delegated Regulation (EU) 2024/1774 applies to EU financial entities since
17 January 2025 ([SpringLex Art. 21][dora-21]).

| Id | Requirement (paraphrase) | What it adds | Grant | Source |
| --- | --- | --- | --- | --- |
| Art. 21(1)(e)(ii) | Privileged, emergency and administrator access is assigned on a need-to-use or ad hoc basis for all ICT systems | The clearest legal text for just-in-time privileged access, and it names emergency access; ISO only recommends expiry, PCI only time-limits shared and system accounts | AR, BG | [Art. 21][dora-21] |
| Art. 21(1)(a) to (c) | Need-to-know and least privilege, remote and emergency access included; segregation of duties; generic accounts limited and every action attributable | Restates the four | AR, AT | [Art. 21][dora-21] |
| Art. 21(1)(e)(iv) | Access rights reviewed at least yearly, every six months for systems supporting critical or important functions | A fixed frequency outside PCI | AR, AT | [Art. 21][dora-21] |
| Art. 21(1)(f) | Strong authentication for privileged access and critical assets | MFA by law for this sector | Out of scope: the identity provider | [Art. 21][dora-21] |
| Art. 21(3) | Dedicated accounts for administrative tasks and, where feasible, automated privileged access management tools | Names the category of tool Grant belongs to | AR, AT | [Art. 21][dora-21] |
| Art. 12 | Access control and change events logged; logs protected from tampering, deletion and unauthorized access; retention set by risk | Restates ISO A.8.15 as law | AT, QG | [Art. 12][dora-12] |

[dora-12]: https://www.springlex.eu/en/packages/dora/rts-rmf-regulation/article-12/

### HIPAA: a required emergency access procedure

The Security Rule applies to US covered entities and their business
associates, so to a SaaS that handles ePHI for a healthcare customer.

| Id | Requirement (paraphrase) | What it adds | Grant | Source |
| --- | --- | --- | --- | --- |
| 164.312(a)(2)(ii) | Emergency access procedure, a required specification | The only text that makes emergency access mandatory | BG | [45 CFR 164.312][hipaa-312] |
| 164.312(a)(2)(i) | Unique user identification, required | Restates PCI 8.2.1 | AR | [45 CFR 164.312][hipaa-312] |
| 164.312(b), 164.308(a)(1)(ii)(D) | Audit controls; regular review of system activity, required | Restates the four | AT, QG | [45 CFR 164.312][hipaa-312], [164.308][hipaa-308] |
| 164.308(a)(4) | Information access management (authorization, establishment, modification), addressable | Restates the four | AR | [45 CFR 164.308][hipaa-308] |
| 164.316(b)(2)(i) | Required documentation kept six years; whether raw audit logs fall under it is a matter of interpretation | A long retention for records | AT | [45 CFR 164.316][hipaa-316] |

MFA is not yet required: the January 2025 proposed rule would mandate it, and
final action is projected for July 2027 ([McDermott Will & Emery][mwe-hipaa]).

[hipaa-312]: https://www.law.cornell.edu/cfr/text/45/164.312
[hipaa-308]: https://www.law.cornell.edu/cfr/text/45/164.308
[hipaa-316]: https://www.law.cornell.edu/cfr/text/45/164.316
[mwe-hipaa]: https://www.mcdermottlaw.com/insights/final-action-on-hipaa-security-rule-modifications-now-projected-for-july-2027/

### NIS2: nothing new for databases

Implementing Regulation (EU) 2024/2690 (cloud, data center, managed service
and similar digital providers) asks for need-to-know, least privilege,
separation of duties, third-party access limited in scope and duration, a
register of rights (11.2.2), dedicated individual admin accounts with strong
authentication and periodic reviews (11.3), and protected logs of account
changes and privileged activity (3.2) ([UCL copy][nis2-ucl]). These restate ISO
A.5.18, A.8.2 and A.8.15; NIS2 turns them into law for those providers but
asks for no new capability. For financial entities DORA is the specific law
that takes precedence over NIS2 for ICT risk management ([ACPR, DORA review,
2026-01-15][acpr-bilan]).

### France: ANSSI, ACPR, EBA

The practitioner account of the [users research](users.md) comes from a
regulated French financial company. Three French or EU sources bear on
production database access there.

**ANSSI, secure administration (PA-022).** The English v2.0 (2018) read here
is a courtesy translation; the French original prevails ([ANSSI PA-022
EN][anssi-pa022], [guide page][anssi-pa022-page]). A French v3.0 of May 2021,
adding a chapter on administration by third parties, is referenced by search
results but its official page returned no content and it was not read; its
recommendation numbers differ from those below.

| Id (v2) | Recommendation (paraphrase) | Grant |
| --- | --- | --- |
| R27, R29 | Each administrator has one or more dedicated admin accounts, separate from the user account, with different secrets, used only for administration | AR (a per-person database account distinct from the person's usual identity) |
| R30 | Individual admin accounts by default; built-in accounts (`root`, `admin`) only by exception, with their secrets known to very few people | AR, BG |
| R31, R32 | Log admin account events (sessions, account and group management); a process to manage admin accounts and privileges, controlled and reviewed regularly | AT, AR |
| R36, R38 | At least two-factor authentication for administration, centralized | Out of scope: the identity provider |
| R39, R41 | Least privilege; policies that define each admin account's rights and control access to admin tools, including allowed or forbidden actions and time windows | AR, SP |
| R25 | Prefer a protocol break (a relay in the administration zone) when traceability of admin actions is needed | QG |
| R46, R47 | A dedicated logging zone, logs collected centrally, integrity kept from creation to storage, access on need-to-know | AT (export to the central log store) |
| Section 12.1 | A bastion concentrates authentication, traceability and secret rotation; it is a critical resource, belongs in the administration zone, must never be reachable from the office network, and does not replace dedicated admin workstations | Deployment constraint for QG |

ANSSI's essentials sheet on relational databases (v1.0, December 2024) adds:
separate accounts for people and applications, the built-in admin account only
as a last resort, MFA for administrators, least privilege through roles,
logging of events and administrator access, no production data in development
environments, and views to limit access to data ([ANSSI, BDD
relationnelles][anssi-bdd]). Grant: AR, AT, MK; the rest is database
configuration.

**ACPR.** For banks, payment and investment firms, the ACPR's 2021 notice
explains the IT risk articles added to the *arrêté du 3 novembre 2014* in
February 2021, which transposed the EBA ICT guidelines ([ACPR notice,
2021-07-07][acpr-2021]). On logical security (article 270-3) it expects:
shared and generic accounts only by justified, supervised exception, traceable
to a person; control of privileged access; recording of user activity,
privileged users first; controlled grant, change and removal of rights with
defined roles; periodic recertification. Its stated good practices go further
than the four frameworks on three points: admin rights granted only while the
administrator performs an admin task, at least yearly recertification, and
monitoring of mass copy or deletion on sensitive databases and of privilege
elevation on systems and databases ([ACPR notice, 2021-07-07][acpr-2021]).
Grant: AR, AT, QG. For insurers, the ACPR's DORA notice restates DORA RTS
Art. 21 and adds nothing to it ([ACPR DORA notice, 2024-12-18][acpr-dora]).

**EBA.** Since DORA, the amended EBA/GL/2019/04 cover only the management of
relationships with payment service users for DORA entities, so they no longer
carry access control requirements for them ([EBA, 2025-02-11][eba-amend]).

**Status.** The *arrêté* was amended again on 29 July 2026 ([ACPR letter,
2026-08-26][acpr-letter]); the amended text was not read, so whether article
270-3 and the 2021 notice still apply as written is not verified.
**Assumption**: the 2021 notice remains a fair guide to what ACPR inspectors
look for, alongside DORA RTS Art. 21.

**What the French sources add.** No binding requirement beyond DORA was found.
They add expectations that shape the product: just-in-time admin rights and
monitoring of mass reads or deletions on sensitive databases (ACPR good
practice), and a deployment rule for any gateway or bastion: it lives in the
administration zone, out of reach of office workstations (ANSSI).
**Assumption**: this argues for separating Grant's request and approval plane,
used from office workstations, from any connection plane that brokers
database sessions.

[anssi-pa022]: https://messervices.cyber.gouv.fr/documents-guides/guide_anssi_secure_admin_is_pa_022_en_v2.pdf
[anssi-pa022-page]: https://messervices.cyber.gouv.fr/guides/en-recommendations-secure-administration-it-systems
[anssi-bdd]: https://messervices.cyber.gouv.fr/guides/bases-de-donnees-relationnelles
[acpr-2021]: https://acpr.banque-france.fr/system/files/import/acpr/media/2021/07/08/20210707_notice_risque_it.pdf
[acpr-dora]: https://acpr.banque-france.fr/system/files/2024-12/20241218_Notice_DORA_TIC.pdf
[acpr-bilan]: https://acpr.banque-france.fr/system/files/2026-01/20260115_presentation_bilan_dora.pdf
[acpr-letter]: https://acpr.banque-france.fr/system/files/2026-08/20260826_LettreAFECEI_RCI2026.pdf
[eba-amend]: https://eba.europa.eu/publications-and-media/press-releases/eba-amends-its-guidelines-ict-and-security-risk-management-measures-context-dora-application

## Requirement-to-capability matrix

**P**: Grant could produce the primary evidence; **s**: supporting evidence;
blank: not relevant. Requirements left to the identity provider or the SIEM
(MFA, daily log review) are not rows. Sources are those of the sections above.

| Framework | Requirement | AR | AT | SP | QG | SCR | MK | BG |
| --- | --- | :-: | :-: | :-: | :-: | :-: | :-: | :-: |
| SOC 2 | CC6.1 logical access, credentials, personal data | P | s | | s | | s | |
| SOC 2 | CC6.2 authorize before access, remove when invalid | P | P | | | | | |
| SOC 2 | CC6.3 roles, least privilege, segregation of duties | P | s | | | | | |
| SOC 2 | CC7.2 monitoring of anomalies | | P | | P | | | s |
| SOC 2 | CC8.1 change management, emergency changes | | s | s | | P | | s |
| ISO 27001 | A.5.3 segregation of duties | P | s | | | | | |
| ISO 27001 | A.5.18 access rights | P | P | | | | | |
| ISO 27001 | A.8.2 privileged access | P | P | | s | | | s |
| ISO 27001 | A.8.3 information access restriction | s | | P | s | | s | |
| ISO 27001 | A.8.11 data masking | | | | | | P | |
| ISO 27001 | A.8.15 logging, admins cannot alter their own logs | | P | | P | | | |
| ISO 27001 | A.8.18 privileged utility programs | s | s | | P | | | |
| ISO 27001 | A.8.32 change management | | s | | | P | | s |
| PCI DSS | 7.2.1 to 7.2.3 least privilege, approval | P | P | | | | | |
| PCI DSS | 7.2.4 six-monthly review with sign-off | P | P | | | | | |
| PCI DSS | 7.2.6 no direct queries on cardholder data except administrators | s | | P | P | | | |
| PCI DSS | 7.3 deny by default | P | | | | | | |
| PCI DSS | 8.2.1, 8.2.2 unique IDs, shared IDs by time-limited exception | P | s | | s | | | P |
| PCI DSS | 8.2.4 to 8.2.7 lifecycle, revocation, 90 days, vendor access | P | P | | | | | |
| PCI DSS | 8.6.1 interactive use of system accounts by exception | s | s | | s | | | P |
| PCI DSS | 10.2.1.1, 10.2.1.2 user access to cardholder data, admin actions | | s | | P | | | |
| PCI DSS | 10.2.1.5, 10.2.2 account creation and elevation, event fields | | P | | s | | | |
| PCI DSS | 10.3 log protection | | P | | s | | | |
| PCI DSS | 10.5.1 retention 12 months, 3 online | | P | | P | | | |
| PCI DSS | 3.4.1 PAN masked when displayed | | | | | | P | |
| PCI DSS | 6.5.1, 6.5.4 production change control | | s | s | | P | | |
| GDPR | Art. 5(1)(f), 5(2) confidentiality, accountability | P | P | | s | | | |
| GDPR | Art. 25 by design and by default | P | | | | | P | |
| GDPR | Art. 32 security of processing, on instructions | P | s | s | | | P | |
| GDPR | CNIL logging recommendation | | P | | P | | | |
| DORA | RTS Art. 21 ad hoc privileged and emergency access, reviews, PAM | P | P | | | | | P |
| DORA | RTS Art. 12 tamper-protected logging | | P | | P | | | |
| HIPAA | 164.312(a)(2)(ii) emergency access | | s | | | | | P |
| HIPAA | 164.312(a)(2)(i), 164.308(a)(4) unique IDs, authorization | P | s | | | | | |
| HIPAA | 164.312(b), 164.308(a)(1)(ii)(D) audit controls, activity review | | P | | P | | | |
| ANSSI | PA-022 dedicated individual admin accounts, account review | P | P | | | | | s |
| ANSSI | PA-022 rights and allowed actions per admin tool | P | | s | | | | |
| ANSSI | PA-022 protocol break for traceability, bastion | | s | | P | | | |
| ACPR | 2021 notice: admin rights only during admin tasks, recertification | P | P | | | | | |
| ACPR | 2021 notice: monitoring of mass copy or deletion, privilege elevation | | s | | P | | | |

Rows where the capability produces primary evidence, out of 40: AR 19, AT 18,
QG 11, MK 4, BG 4, SCR 3, SP 2.

## Conclusions

### What every framework requires

- **Access requests with approval by someone else, removal of access once it
  is no longer needed (AR), and a record of them (AT).** This is what
  auditors sample in SOC 2 CC6.2 and CC6.3, ISO A.5.18 and A.8.2, PCI DSS 7.2
  and 8.2, GDPR Art. 25(2), DORA RTS Art. 21 and the ACPR notice. It is the
  evidence Grant should produce first. A time-bound grant is one way to
  remove access: DORA RTS Art. 21(1)(e)(ii) requires it for privileged and
  emergency access, ISO 27002 recommends expiry, and PCI DSS time-limits
  shared, system and vendor accounts (8.2.2, 8.2.7, 8.6.1). The record must be
  protected from alteration under ISO A.8.15, PCI DSS 10.3 and DORA RTS
  Art. 12; the SOC 2 and GDPR rows ask for the record, not for its protection.
- **Attributable, per-person access.** Every text forbids or limits shared
  accounts (PCI 8.2.1, ISO A.8.2, DORA Art. 21(1)(c), ANSSI R30, ACPR notice).
  Short-lived per-person database accounts meet that and make the engine's own
  logs attributable. **Assumption**: with per-person accounts, native database
  auditing can supply statement logs without a gateway; this is a design
  inference, not a sourced claim.

### What only regulated buyers require

- **Statement-level records of data access (QG).** PCI DSS 10.2.1.1, 10.2.1.2
  and 7.2.6, DORA Art. 12, HIPAA 164.312(b) and the ACPR's monitoring of mass
  reads and privilege elevation ask for what was done, not only who was let in.
  SOC 2 does not name it. Under ANSSI, a gateway has to sit in the
  administration zone, which constrains how Grant is deployed. The CNIL
  recommends logging access to personal data to any controller in France
  ([CNIL][cnil-log]): guidance, not a requirement, but it reaches unregulated
  French companies too.
- **Fixed numbers**: six-monthly reviews (PCI 7.2.4, DORA for critical
  systems), 90-day inactivity (PCI 8.2.6), 12-month retention (PCI 10.5.1),
  six-year documentation (HIPAA). Grant's reviews and retention must be
  configurable to meet them.
- **Emergency access (BG)**: required by HIPAA, named by DORA Art. 21, an
  exception path in PCI 8.2.2 and 8.6.1.
- **Just-in-time privileged access by law**: DORA Art. 21(1)(e)(ii) and the
  ACPR's good practice. For a regulated French financial company, the
  strongest driver.

### Nice-to-have

- **Statement policies (SP)**: no framework requires them; they support PCI
  7.2.6's allowed actions, ISO A.8.3's per-operation rights and ANSSI R41.
- **Schema change review (SCR)**: change control is required (SOC 2 CC8.1, ISO
  A.8.32, PCI 6.5.1), but **Assumption**: a CI/CD pipeline usually meets it
  already, leaving only manual production changes for Grant.
- **Masking (MK)**: named by PCI 3.4.1 (PAN), ISO A.8.11 and GDPR Art. 25 and
  32, but often met in the application or the database itself
  (**Assumption**).

### What stays out of Grant's scope

- **Authentication and MFA** (PCI 8.4, DORA Art. 21(1)(f), ANSSI R36): the
  OpenID Connect provider's job; Grant can require an MFA claim before it
  activates a grant.
- **Daily log review and alerting** (PCI 10.4): the SIEM's job; Grant exports
  AT and QG records to it.
- **Joiner and leaver processes**: the identity provider and HR systems;
  Grant revokes what it granted. **Assumption**.
- **Admin workstations, network zoning and the logging zone** (ANSSI R8 to
  R24, R46): infrastructure, not an application.
- **Database hardening, encryption and backups** (ANSSI essentials sheet):
  configuration of the engine.
