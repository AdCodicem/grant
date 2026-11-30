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
| M00 | Market study | M | — | in progress |
| M01 | Database inventory | M | M00 | to do |
| M02 | Access requests and approvals | L | M01 | to do |
| M03 | Audit trail | M | M02 | to do |
| M04 | Short-lived credentials | L | M02, M03 | to do |

A row's *Depends on* names the milestones whose deliverables it builds on. The
state is `to do`, `in progress` or `done`.

M01 to M04 follow the modules the solution starts with
([architecture](architecture.md)). They are provisional: M00 decides which
problems Grant solves first, and rewrites them, their order and their scope.

---

## M00 — Market study

**Goal**: know which problems production database governance tools solve, which
they leave open, and what Grant's first users need, so that the following
milestones and the modules' scope rest on evidence rather than on assumptions.
**Specification**: [M00](milestones/M00.md).

## M01 — Database inventory

**Goal**: every database Grant governs is registered once, with its engine,
environment, endpoint and owners, and only inventory administrators change it.
The first slices (register, read, list) exist; the specification is written
after M00.

## M02 — Access requests and approvals

**Goal**: a user requests access to a database for a reason and a duration;
someone other than the requester approves or refuses it; an approved grant
expires on its own.

## M03 — Audit trail

**Goal**: every decision and every action taken through Grant is recorded,
append-only, with its actor, time and reason, and can be exported for an
auditor.

## M04 — Short-lived credentials

**Goal**: an approved grant becomes a database account on PostgreSQL or SQL
Server, with only the granted rights, created when the grant starts and removed
when it ends.

## Open questions

Neither planned nor excluded. Each has a discussion in the Ideas category,
opened by a manual run of the Tracking workflow; real use is what moves one
into a milestone.

| Subject | What would trigger it |
|---------|-----------------------|
| A query gateway: users' SQL sessions relayed and recorded by Grant | Users or auditors need the statements run, not only who connected |
| Engines beyond PostgreSQL and SQL Server (MySQL, Oracle, MongoDB) | Users who would adopt Grant if it governed their engine |
| Break-glass access during an incident, approved after the fact | Teams for whom waiting for an approver is not acceptable on call |
