# Roadmap

An index of milestones. It places a piece of work in the whole; the detailed
specification of each milestone lives in `docs/milestones/`.

> **An intention, not a promise.** This roadmap says what the project means to
> build and in what order. A milestone may be delayed, reshaped, split,
> reordered or dropped; the only features that exist are those a release has
> shipped.

GitHub mirrors this table: the Tracking workflow (`.github/workflows/tracking.yml`)
keeps one milestone per row, titled `M00 — Name`, described by the goal of its
specification, and closed when the row says `done`. Change this file, never the
milestones. A milestone is a scope, not a version: semantic-release numbers the
releases from the commits, whatever milestone they belong to.

A milestone closes when its exit criteria are verified by tests and its last
slice, the adversarial review (`docs/milestone-review.md`), is done.

Indicative size: **S** ≈ one session, **M** ≈ two or three, **L** ≈ a handful,
**XL** ≈ a program of work to split into smaller milestones.

| # | Milestone | Size | Depends on | State |
|---|-----------|------|------------|-------|
| M00 | Market study | M | — | done |
| M01 | Database inventory | M | M00 | done |
| M02 | Access requests and approvals | L | M01 | done |
| M03 | Audit trail | L | M02 | in progress |
| M04 | Short-lived database accounts | L | M02, M03 | to do |
| M05 | Statement audit from the engines | M | M04 | to do |
| M06 | Break-glass access | S | M04 | to do |
| M07 | Statement policies | L | M03 | to do |
| M08 | Governed SQL editor | L | M04, M07 | to do |
| M09 | AI agents through MCP | L | M08 | to do |
| M10 | Secret managers and cloud identity | M | M04 | to do |
| M11 | MySQL and MariaDB | M | M05, M07 | to do |
| M12 | Oracle | L | M11 | to do |

A row's *Depends on* names the milestones whose deliverables it builds on. The
state is `to do`, `in progress` or `done`.

The order follows the positioning ([ADR 3](adr/0003-positioning.md)): the
native access loop first, requests, approvals and short-lived accounts of the
requester's own (M01 to M04), closed by the statement record collected from
the engines (M05), which together no self-hosted, permissively licensed tool
covers; then break-glass access (M06); then the governed path for statements
(M07 to M09); then backends and engines (M10 to M12). Only the next milestone has a specification; the others have a
goal and a few framing issues, and are specified when they come next.

---

## M00 — Market study

**Goal**: know which problems production database governance tools solve, which
they leave open, and what Grant's first users need, so that the following
milestones and the modules' scope rest on evidence rather than on assumptions.
**Specification**: [M00](milestones/M00.md).

## M01 — Database inventory

**Goal**: every PostgreSQL and SQL Server database Grant governs is registered
once, with its environment, endpoint, owners and the reference to Grant's
connection, and only inventory administrators change it.
**Specification**: [M01](milestones/M01.md).

## M02 — Access requests and approvals

**Goal**: a user requests an access profile on a database for a reason and a
duration; an owner other than the requester approves or refuses it, or a rule
approves it when the risk is low; an approved grant expires on its own, and
people hear of every decision and rule change that affects them.
**Specification**: [M02](milestones/M02.md).

## M03 — Audit trail

**Goal**: every decision and every action taken through Grant is recorded,
append-only and tamper-evident, with its actor, time and reason, kept as long
as configured, and can be exported for an auditor.
**Specification**: [M03](milestones/M03.md).

## M04 — Short-lived database accounts

**Goal**: an approved grant becomes a database account of the requester's own
on PostgreSQL or SQL Server, with only the granted rights, created when the
grant starts and dropped, with its sessions, when it ends; the user connects
with their own client.

## M05 — Statement audit from the engines

**Goal**: the statements run through a Grant account are collected from the
engine's own audit (pgaudit, SQL Server Audit, on-premises and on managed
services) and tied to the grant and the person in the audit trail.

## M06 — Break-glass access

**Goal**: during an incident, an authorized person grants themselves access
without waiting for an approver; the access is short, announced at once, and
reviewed after the fact.

## M07 — Statement policies

**Goal**: database owners state which statements are allowed on a database
(no `UPDATE` or `DELETE` without `WHERE`, no DDL outside migrations,
read-only by default, and the rules the inventory of risks adds), and Grant
evaluates a PostgreSQL or T-SQL statement against them and classifies its risk.

## M08 — Governed SQL editor

**Goal**: a user runs statements on a database they hold a grant for from
Grant's web editor, with completion, formatting and highlighting; each
statement is checked against the policies before it runs and recorded with
its outcome, and owners can reserve risky rights to this path.

## M09 — AI agents through MCP

**Goal**: a user delegates to an AI agent a subset of their own rights, for a
time; the agent reaches databases only through Grant's MCP server, under the
same policies and the same record as the editor.

## M10 — Secret managers and cloud identity

**Goal**: Grant reads its own privileged credentials from a secret manager
(AWS Secrets Manager, OpenBao or Vault, Azure Key Vault) and, where the
platform offers it, grants access through cloud identity (RDS IAM, Microsoft
Entra) instead of passwords.

## M11 — MySQL and MariaDB

**Goal**: the inventory, short-lived accounts, the statement audit and the
policies work on MySQL and MariaDB as they do on PostgreSQL and SQL Server.

## M12 — Oracle

**Goal**: the inventory, short-lived accounts, the statement audit and the
policies work on Oracle Database, for the regulated enterprises that run it.

## Open questions

Neither planned nor excluded. Each has a discussion in the Ideas category,
opened by a manual run of the Tracking workflow; real use is what moves one
into a milestone.

| Subject | What would trigger it |
|---------|-----------------------|
| A wire-protocol proxy, so that native clients go through the statement policies too | Users who need policies enforced in psql, SSMS or DBeaver, not only in Grant's editor |
| Sensitive data classification and masking | Regulated or certified users who must mask card or personal data in what Grant shows (PCI DSS 3.4.1, ISO 27001 A.8.11) |
| Engines beyond the relational ones (MongoDB, Redis) | Users who would adopt Grant if it governed their engine |
