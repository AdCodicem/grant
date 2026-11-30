# Milestone review

Every milestone ends with an adversarial review: its last slice, an issue
labeled `slice` and `review`, blocked by every other issue filed under the
milestone. Its purpose is to find what the sessions that built the milestone
could not see, before the next milestone builds on it.

## Who runs it

Someone, or an agent session, that worked on none of the milestone, once every
other issue filed under it is closed.

## How

1. **Two passes.** Read the code, the tests and the specification first; only
   then the issues, commits and notes that justify them, so that the
   justification does not frame the reading.
2. **Axes.** The consistency of the decisions taken across the milestone and
   with earlier ones; the code against the specification and its exit
   criteria; the architecture's invariants; the public API and its
   documentation; security against the threat model, when there is one.
3. **Refutation.** Every finding is put to a second reviewer (or agent) that
   tries to refute it. What survives is triaged and shown to the maintainer.

## What closes it

- `docs/reviews/<milestone>.md`, recording every finding, its refutation and
  its outcome.
- The trivial findings fixed in the review's pull request. Every other finding
  is filed as an issue labeled `review`: under the milestone when it is an
  inconsistency or a broken invariant (the milestone then waits on it), under
  the milestone that pays it otherwise, and put to the maintainer when it
  would reopen a settled choice.
