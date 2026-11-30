"""Mirror a repository's roadmap onto GitHub, through `gh api`.

`docs/roadmap.md` and `.github/labels.json` are the reference; GitHub says the
same thing, so that issues can be filed under a milestone and its progress read
there, without a second list kept by hand. repo-init copies this file into the
repository as `.github/scripts/sync_tracking.py`, where the Tracking workflow
runs it; the skill runs the same file to plan and bootstrap.

Commands:

- milestones: one GitHub milestone per row of the roadmap's index table
  (`| M02 | Document validation | M | M01 | in progress |`), titled
  "M02 — Document validation", described by the goal of its specification
  (`docs/milestones/M02.md`, or the roadmap section), closed when the row says
  "done" and open otherwise. Never a due date. A milestone is matched by its
  identifier, or else by its name alone, which renames it to the Mxx form. A
  milestone the roadmap does not name is reported, never changed or deleted.
- labels: those `.github/labels.json` defines, created or brought back to their
  color and description; any other label is reported, never changed.
- dependencies: a line "Blocked by: #55, #56" or "Blocks: #60" in the body of
  an issue opened by the owner, a member or a collaborator is the reference
  for GitHub's "blocked by" relationships between the repository's issues:
  the missing ones are added, and one no body declares any more is removed.
- discussions: one discussion in the Ideas category for each row of the
  roadmap's "Open questions" table that has none, matched by title. An
  existing discussion is never edited, moved or closed.
- draft-roadmap: prints roadmap rows for the GitHub milestones the roadmap
  does not name yet, to adopt them; changes nothing.

Standard library only; needs an authenticated `gh` (GH_TOKEN in a workflow).

Usage:
    python3 sync_tracking.py [--root DIR] [--repo OWNER/NAME] [--apply] COMMAND...

--root defaults to the current directory, --repo to GITHUB_REPOSITORY. Nothing
changes without --apply. Exit codes: 0 nothing to change or everything applied,
1 changes pending (plan only) or a change failed, 2 the input or GitHub cannot
be read.
"""

from __future__ import annotations

import argparse
import json
import os
import re
import subprocess
import sys
import urllib.parse
from collections.abc import Callable
from dataclasses import dataclass, field
from pathlib import Path

COMMANDS = ("labels", "milestones", "dependencies", "discussions", "draft-roadmap")
ROADMAP = Path("docs/roadmap.md")
SPECIFICATIONS = Path("docs/milestones")
LABELS = Path(".github/labels.json")
BRANCH = "main"
IDEAS = "Ideas"
TIMEOUT = 120

ROADMAP_ROW = re.compile(
    r"^\| (?P<id>M\d+) \| (?P<name>.+?) \| (?P<size>S|M|L|XL) \| (?P<depends>.*?) \| "
    r"(?P<state>done|in progress|to do) \|$"
)
OPEN_QUESTION_ROW = re.compile(r"^\| (?P<subject>[^|]+?) \| (?P<trigger>[^|]+?) \|(?: [^|]*? \|)?$")
MILESTONE_ID = re.compile(r"^(M\d+)\b")
# "Blocked by: #55, #56", "**Blocks**: #60", "- **Blocked by:** #61".
DEPENDENCY_LINE = re.compile(
    r"^\s*(?:[-*]\s+)?(?:\*\*)?(?P<kind>blocked by|blocks)\s*(?::\*\*|\*\*\s*:|:)(?P<targets>.*)$",
    re.IGNORECASE,
)
ISSUE_REFERENCE = re.compile(r"(?<![\w/&])#(\d+)\b")
FENCE = re.compile(r"^\s*(```|~~~)")
TRUSTED = frozenset({"OWNER", "MEMBER", "COLLABORATOR"})
MIRRORED = (
    "Mirrored from docs/roadmap.md by the Tracking workflow: "
    "change the roadmap, not this milestone."
)

Runner = Callable[[list[str], str | None], tuple[int, str, str]]


class TrackingError(Exception):
    """The input or GitHub cannot be read: nothing sensible can be planned."""


@dataclass(frozen=True)
class Milestone:
    id: str
    name: str
    size: str
    depends: str
    state: str

    @property
    def title(self) -> str:
        return f"{self.id} — {self.name}"


@dataclass(frozen=True)
class OpenQuestion:
    subject: str
    trigger: str


@dataclass(frozen=True, order=True)
class Dependency:
    """Issue `blocked` cannot close before issue `blocking` does."""

    blocked: int
    blocking: int

    def __str__(self) -> str:
        return f"#{self.blocked} blocked by #{self.blocking}"


@dataclass
class Action:
    """One change on GitHub (create, update, delete), or a line only reported (note)."""

    kind: str
    what: str
    number: int | None = None
    fields: dict = field(default_factory=dict)

    @property
    def pending(self) -> bool:
        return self.kind != "note"


# --- Reading the repository --------------------------------------------------------------------


def read_roadmap(text: str) -> list[Milestone]:
    """The rows of the roadmap's index table, in order."""
    return [
        Milestone(**row.groupdict()) for row in map(ROADMAP_ROW.match, text.splitlines()) if row
    ]


def read_goal(text: str, heading: str) -> str | None:
    """The first paragraph after a heading line, joined into one line."""
    lines = text.splitlines()
    for index, line in enumerate(lines):
        if line.strip() == heading:
            paragraph: list[str] = []
            for following in lines[index + 1 :]:
                if following.strip():
                    paragraph.append(following.strip())
                elif paragraph:
                    break
            return " ".join(paragraph) or None
    return None


def read_roadmap_goal(text: str, milestone: Milestone) -> str | None:
    """The **Goal** line of the milestone's section of the roadmap."""
    lines = text.splitlines()
    try:
        start = lines.index(f"## {milestone.title}")
    except ValueError:
        return None
    goal: list[str] = []
    for line in lines[start + 1 :]:
        if line.startswith("## "):
            break
        if line.startswith("**Goal**:"):
            goal.append(line[len("**Goal**:") :].strip())
        elif goal and line.strip() and not line.startswith("**"):
            goal.append(line.strip())
        elif goal:
            break
    if not goal:
        return None
    sentence = " ".join(goal)
    return sentence[:1].upper() + sentence[1:]


def read_open_questions(text: str) -> list[OpenQuestion]:
    """The rows of the roadmap's "Open questions" table, header and rule excluded."""
    questions = []
    inside = False
    for line in text.splitlines():
        if line.startswith("## "):
            inside = line.strip() == "## Open questions"
            continue
        row = OPEN_QUESTION_ROW.match(line) if inside else None
        if row and row["subject"] != "Subject" and not row["subject"].startswith("---"):
            questions.append(OpenQuestion(row["subject"].strip(), row["trigger"].strip()))
    return questions


def read_dependencies(number: int, body: str | None) -> list[Dependency]:
    """The dependencies an issue's body declares, outside fenced code."""
    dependencies = []
    fenced = False
    for line in (body or "").splitlines():
        if FENCE.match(line):
            fenced = not fenced
            continue
        declared = None if fenced else DEPENDENCY_LINE.match(line)
        if not declared:
            continue
        blocked_by = declared["kind"].lower() == "blocked by"
        for reference in ISSUE_REFERENCE.findall(declared["targets"]):
            other = int(reference)
            dependencies.append(
                Dependency(number, other) if blocked_by else Dependency(other, number)
            )
    return dependencies


def read_text(root: Path, path: Path) -> str:
    try:
        return (root / path).read_text(encoding="utf-8")
    except OSError as exc:
        raise TrackingError(f"{path.as_posix()}: cannot be read ({exc.strerror})") from None


# --- Deciding what to change --------------------------------------------------------------------


def anchor(heading: str) -> str:
    """The fragment GitHub gives a Markdown heading."""
    return "".join(c for c in heading.lower() if c.isalnum() or c in " -_").replace(" ", "-")


def milestone_description(
    milestone: Milestone, goal: str | None, repository: str, has_specification: bool
) -> str:
    depends = milestone.depends.strip()
    depends = "nothing" if depends in ("", "—", "-") else depends
    base = f"https://github.com/{repository}/blob/{BRANCH}/docs"
    source = (
        f"{base}/milestones/{milestone.id}.md"
        if has_specification
        else f"{base}/roadmap.md#{anchor(milestone.title)}"
    )
    parts = [goal] if goal else []
    parts.append(f"Size {milestone.size}, depends on {depends}. Specification: {source}")
    parts.append(MIRRORED)
    return "\n\n".join(parts)


def wanted_milestones(root: Path, repository: str) -> list[tuple[Milestone, str]]:
    roadmap = read_text(root, ROADMAP)
    wanted = []
    for milestone in read_roadmap(roadmap):
        specification = root / SPECIFICATIONS / f"{milestone.id}.md"
        goal = None
        if specification.is_file():
            goal = read_goal(specification.read_text(encoding="utf-8"), "## Goal")
        goal = goal or read_roadmap_goal(roadmap, milestone)
        description = milestone_description(milestone, goal, repository, specification.is_file())
        wanted.append((milestone, description))
    if not wanted:
        raise TrackingError("docs/roadmap.md: no row in the milestone table; its format changed")
    return wanted


def milestone_id(title: str) -> str | None:
    """The identifier a title starts with: "M02" for "M02 — Document validation"."""
    match = MILESTONE_ID.match(title)
    return match[1] if match else None


def plan_milestones(wanted: list[tuple[Milestone, str]], existing: list[dict]) -> list[Action]:
    """What makes GitHub's milestones match the roadmap; the others are reported only."""
    by_id: dict[str, list[dict]] = {}
    by_name: dict[str, list[dict]] = {}
    for milestone in existing:
        ident = milestone_id(milestone["title"])
        if ident:
            by_id.setdefault(ident, []).append(milestone)
        else:
            by_name.setdefault(milestone["title"].strip().casefold(), []).append(milestone)

    actions = []
    for milestone, description in wanted:
        state = "closed" if milestone.state == "done" else "open"
        matches = by_id.pop(milestone.id, []) or by_name.pop(milestone.name.casefold(), [])
        if len(matches) > 1:
            numbers = ", ".join(f"#{match['number']}" for match in matches)
            raise TrackingError(
                f"{milestone.id}: several GitHub milestones claim it ({numbers}); keep one by hand"
            )
        if not matches:
            fields = {"title": milestone.title, "description": description, "state": state}
            actions.append(Action("create", milestone.title, fields=fields))
            continue
        current = matches[0]
        changes = {}
        if current["title"] != milestone.title:
            changes["title"] = milestone.title
        if (current.get("description") or "") != description:
            changes["description"] = description
        if current["state"] != state:
            changes["state"] = state
        if changes:
            what = milestone.title
            if "title" in changes:
                what = f"{current['title']} -> {milestone.title} (rename)"
            actions.append(Action("update", what, number=current["number"], fields=changes))

    for leftovers in [*by_id.values(), *by_name.values()]:
        for milestone in leftovers:
            actions.append(
                Action(
                    "note",
                    f'milestone #{milestone["number"]} "{milestone["title"]}" is not in the '
                    "roadmap: left as it is (draft-roadmap prints a row to adopt it)",
                )
            )
    return actions


def plan_labels(wanted: list[dict], existing: list[dict]) -> list[Action]:
    """What gives each label of labels.json its color and description; others are reported."""
    by_name = {label["name"].casefold(): label for label in existing}
    actions = []
    for label in wanted:
        current = by_name.pop(label["name"].casefold(), None)
        if current is None:
            actions.append(Action("create", label["name"], fields=dict(label)))
            continue
        changes = {}
        if current["name"] != label["name"]:
            changes["new_name"] = label["name"]
        if current["color"].casefold() != label["color"].casefold():
            changes["color"] = label["color"]
        if (current.get("description") or "") != label["description"]:
            changes["description"] = label["description"]
        if changes:
            actions.append(Action("update", current["name"], fields=changes))
    if by_name:
        names = ", ".join(sorted(label["name"] for label in by_name.values()))
        actions.append(Action("note", f"labels not in labels.json, left as they are: {names}"))
    return actions


def discussion_body(question: OpenQuestion, repository: str) -> str:
    roadmap = f"https://github.com/{repository}/blob/{BRANCH}/docs/roadmap.md#open-questions"
    return (
        f"An [open question of the roadmap]({roadmap}): neither planned nor excluded.\n\n"
        f"**What would trigger it**: {question.trigger}.\n\n"
        "If you need it, say so here, with the task that asks for it; an upvote counts too. "
        "Real use is what moves an open question into a milestone. When it does, an issue is "
        "opened under that milestone and linked from here, and the roadmap names the milestone."
    )


def plan_discussions(
    questions: list[OpenQuestion], existing_titles: set[str], repository: str
) -> list[Action]:
    known = {title.casefold() for title in existing_titles}
    return [
        Action(
            "create",
            question.subject,
            fields={"title": question.subject, "body": discussion_body(question, repository)},
        )
        for question in questions
        if question.subject.casefold() not in known
    ]


def wanted_dependencies(issues: list[dict]) -> tuple[set[Dependency], list[str]]:
    """The dependencies trusted bodies declare, and each declaration left aside with its reason.
    `issues` is the REST listing: pull requests are in it, and skipped."""
    numbers = {issue["number"] for issue in issues if "pull_request" not in issue}
    wanted: set[Dependency] = set()
    ignored: list[str] = []
    for issue in issues:
        if "pull_request" in issue:
            continue
        number = issue["number"]
        declared = read_dependencies(number, issue.get("body"))
        if declared and issue.get("author_association") not in TRUSTED:
            ignored.append(f"#{number}: opened by a non-collaborator; its lines do not count")
            continue
        for dependency in declared:
            other = dependency.blocking if dependency.blocked == number else dependency.blocked
            if other == number:
                ignored.append(f"#{number}: names itself")
            elif other not in numbers:
                ignored.append(f"#{number}: #{other} is not an issue of this repository")
            else:
                wanted.add(dependency)
    return wanted, ignored


def plan_dependencies(wanted: set[Dependency], existing: set[Dependency]) -> list[Action]:
    actions = [
        Action("create", str(d), number=d.blocked, fields={"blocking": d.blocking})
        for d in sorted(wanted - existing)
    ]
    actions += [
        Action("delete", str(d), number=d.blocked, fields={"blocking": d.blocking})
        for d in sorted(existing - wanted)
    ]
    return actions


def draft_rows(roadmap: list[Milestone], existing: list[dict]) -> list[str]:
    """Roadmap rows for the GitHub milestones the roadmap does not name, in creation order."""
    ids = {m.id for m in roadmap}
    names = {m.name.casefold() for m in roadmap}
    numbers = [int(m.id[1:]) for m in roadmap]
    width = max([2, *(len(m.id) - 1 for m in roadmap)])
    following = max(numbers) + 1 if numbers else 0
    rows = []
    for milestone in sorted(existing, key=lambda m: m["number"]):
        title = milestone["title"].strip()
        if milestone_id(title) in ids or title.casefold() in names:
            continue
        ident = milestone_id(title)
        name = title
        if ident and title[len(ident) :].lstrip().startswith(("—", "-", ":")):
            name = title[len(ident) :].lstrip()[1:].strip()
        else:
            ident = None
        if ident is None:
            ident = f"M{following:0{width}d}"
            following += 1
        if milestone["state"] == "closed":
            state = "done"
        elif milestone.get("closed_issues"):
            state = "in progress"
        else:
            state = "to do"
        rows.append(f"| {ident} | {name.replace('|', '/')} | M | — | {state} |")
    return rows


# --- Talking to GitHub --------------------------------------------------------------------------


def run_gh(args: list[str], stdin: str | None) -> tuple[int, str, str]:
    try:
        # gh speaks UTF-8 whatever the locale; titles carry an em dash.
        completed = subprocess.run(
            ["gh", *args],
            input=stdin,
            capture_output=True,
            text=True,
            encoding="utf-8",
            errors="replace",
            timeout=TIMEOUT,
        )
    except (OSError, subprocess.SubprocessError) as exc:
        return 127, "", str(exc)
    return completed.returncode, completed.stdout, completed.stderr


class GitHub:
    """A thin `gh api` client: reads raise TrackingError, writes return an error or None."""

    def __init__(self, repository: str, runner: Runner = run_gh) -> None:
        self.repository = repository
        self.runner = runner

    def _json(self, args: list[str], stdin: str | None = None) -> object:
        code, out, err = self.runner(["api", *args], stdin)
        if code != 0:
            raise TrackingError(f"gh api {' '.join(args)}: {(err or out).strip()}")
        try:
            return json.loads(out) if out.strip() else None
        except json.JSONDecodeError as exc:
            raise TrackingError(f"gh api {' '.join(args)}: not JSON ({exc})") from None

    def list(self, path: str) -> list[dict]:
        pages = self._json(["--paginate", "--slurp", f"repos/{self.repository}/{path}"])
        return [item for page in pages or [] for item in page]

    def graphql(self, query: str, variables: dict) -> dict:
        result = self._json(
            ["graphql", "--input", "-"], json.dumps({"query": query, "variables": variables})
        )
        if not isinstance(result, dict) or result.get("errors") or "data" not in result:
            raise TrackingError(f"GraphQL: {json.dumps(result)}")
        return result["data"]

    def write(self, method: str, path: str, body: dict | None = None) -> tuple[object, str | None]:
        args = ["--method", method, f"repos/{self.repository}/{path}"]
        stdin = None
        if body is not None:
            args += ["--input", "-"]
            stdin = json.dumps(body)
        try:
            return self._json(args, stdin), None
        except TrackingError as exc:
            return None, str(exc)


DISCUSSION_CONTEXT = """
query($owner: String!, $name: String!, $after: String) {
  repository(owner: $owner, name: $name) {
    id
    discussionCategories(first: 50) { nodes { id name } }
    discussions(first: 100, after: $after) {
      nodes { title }
      pageInfo { hasNextPage endCursor }
    }
  }
}"""

CREATE_DISCUSSION = """
mutation($repository: ID!, $category: ID!, $title: String!, $body: String!) {
  createDiscussion(input: {repositoryId: $repository, categoryId: $category,
                           title: $title, body: $body}) {
    discussion { number url }
  }
}"""


# --- The commands -------------------------------------------------------------------------------


@dataclass
class Report:
    lines: list[str] = field(default_factory=list)
    pending: int = 0
    failed: int = 0

    def say(self, line: str) -> None:
        print(line)
        self.lines.append(f"- {line}")


def carry_out(
    report: Report,
    subject: str,
    actions: list[Action],
    apply: bool,
    write: Callable[[Action], str | None],
) -> None:
    for action in actions:
        if not action.pending:
            report.say(action.what)
            continue
        detail = f" ({', '.join(sorted(action.fields))})" if action.fields else ""
        if subject == "dependency":
            detail = ""
        report.say(f"{subject} {action.kind}: {action.what}{detail}")
        if not apply:
            report.pending += 1
            continue
        error = write(action)
        if error:
            report.failed += 1
            report.say(f"  failed: {error}")


def sync_labels(github: GitHub, root: Path, apply: bool, report: Report) -> None:
    try:
        wanted = json.loads(read_text(root, LABELS))
    except json.JSONDecodeError as exc:
        raise TrackingError(f".github/labels.json: not JSON ({exc})") from None
    actions = plan_labels(wanted, github.list("labels?per_page=100"))

    def write(action: Action) -> str | None:
        if action.kind == "create":
            return github.write("POST", "labels", action.fields)[1]
        name = urllib.parse.quote(action.what, safe="")
        return github.write("PATCH", f"labels/{name}", action.fields)[1]

    carry_out(report, "label", actions, apply, write)
    if not any(action.pending for action in actions):
        report.say(f"labels: all {len(wanted)} match .github/labels.json")


def sync_milestones(github: GitHub, root: Path, apply: bool, report: Report) -> None:
    wanted = wanted_milestones(root, github.repository)
    actions = plan_milestones(wanted, github.list("milestones?state=all&per_page=100"))

    def write(action: Action) -> str | None:
        if action.kind == "create":
            return github.write("POST", "milestones", action.fields)[1]
        return github.write("PATCH", f"milestones/{action.number}", action.fields)[1]

    carry_out(report, "milestone", actions, apply, write)
    if not any(action.pending for action in actions):
        report.say(f"milestones: all {len(wanted)} match the roadmap")


def sync_discussions(github: GitHub, root: Path, apply: bool, report: Report) -> None:
    questions = read_open_questions(read_text(root, ROADMAP))
    if not questions:
        report.say("discussions: the roadmap has no open question")
        return
    owner, name = github.repository.split("/", 1)
    titles: set[str] = set()
    repository_id = category_id = None
    after = None
    while True:
        variables = {"owner": owner, "name": name, "after": after}
        data = github.graphql(DISCUSSION_CONTEXT, variables)["repository"]
        repository_id = data["id"]
        categories = {n["name"].casefold(): n["id"] for n in data["discussionCategories"]["nodes"]}
        category_id = categories.get(IDEAS.casefold())
        titles.update(node["title"] for node in data["discussions"]["nodes"])
        if not data["discussions"]["pageInfo"]["hasNextPage"]:
            break
        after = data["discussions"]["pageInfo"]["endCursor"]
    if category_id is None:
        raise TrackingError(f"no discussion category named {IDEAS}: enable Discussions first")

    def write(action: Action) -> str | None:
        variables = {"repository": repository_id, "category": category_id, **action.fields}
        try:
            created = github.graphql(CREATE_DISCUSSION, variables)
        except TrackingError as exc:
            return str(exc)
        discussion = created["createDiscussion"]["discussion"]
        report.say(f"  opened as #{discussion['number']}: {discussion['url']}")
        return None

    actions = plan_discussions(questions, titles, github.repository)
    carry_out(report, "discussion", actions, apply, write)
    if not actions:
        report.say(f"discussions: all {len(questions)} open questions have one")


def existing_dependencies(github: GitHub, issues: list[dict]) -> set[Dependency]:
    """The relationships GitHub holds between the repository's issues. The listing's summary
    says which issues have any, so only those are asked."""
    own = f"/repos/{github.repository}".casefold()
    existing = set()
    for issue in issues:
        if "pull_request" in issue:
            continue
        summary = issue.get("issue_dependencies_summary")
        if summary is not None and not summary.get("total_blocked_by"):
            continue
        path = f"issues/{issue['number']}/dependencies/blocked_by?per_page=100"
        for blocking in github.list(path):
            if (blocking.get("repository_url") or "").casefold().endswith(own):
                existing.add(Dependency(issue["number"], blocking["number"]))
    return existing


def sync_dependencies(github: GitHub, root: Path, apply: bool, report: Report) -> None:
    issues = github.list("issues?state=all&per_page=100")
    wanted, ignored = wanted_dependencies(issues)
    for reason in ignored:
        report.say(f"dependency ignored: {reason}")
    identifiers = {issue["number"]: issue["id"] for issue in issues}
    actions = plan_dependencies(wanted, existing_dependencies(github, issues))

    def write(action: Action) -> str | None:
        blocking = identifiers[action.fields["blocking"]]
        path = f"issues/{action.number}/dependencies/blocked_by"
        if action.kind == "create":
            return github.write("POST", path, {"issue_id": blocking})[1]
        return github.write("DELETE", f"{path}/{blocking}")[1]

    carry_out(report, "dependency", actions, apply, write)
    if not actions:
        report.say(f"dependencies: all {len(wanted)} the issues declare are on GitHub, no other")


def draft_roadmap(github: GitHub, root: Path, apply: bool, report: Report) -> None:
    path = root / ROADMAP
    roadmap = read_roadmap(path.read_text(encoding="utf-8")) if path.is_file() else []
    rows = draft_rows(roadmap, github.list("milestones?state=all&per_page=100"))
    if not rows:
        report.say("draft-roadmap: every GitHub milestone is in the roadmap")
        return
    report.say(
        "draft-roadmap: rows for the milestones the roadmap does not name; review the size "
        "and the dependencies, add them to the table, then sync milestones (it renames each "
        "one to its Mxx title):"
    )
    for row in rows:
        report.say(row)


HANDLERS: dict[str, Callable[[GitHub, Path, bool, Report], None]] = {
    "labels": sync_labels,
    "milestones": sync_milestones,
    "dependencies": sync_dependencies,
    "discussions": sync_discussions,
    "draft-roadmap": draft_roadmap,
}


def main(argv: list[str] | None = None, runner: Runner = run_gh) -> int:
    parser = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    parser.add_argument("commands", nargs="+", choices=COMMANDS, metavar="COMMAND")
    parser.add_argument("--root", type=Path, default=Path.cwd())
    parser.add_argument("--repo", default=os.environ.get("GITHUB_REPOSITORY"))
    parser.add_argument("--apply", action="store_true", help="change GitHub; plan only without it")
    args = parser.parse_args(argv)
    for stream in (sys.stdout, sys.stderr):
        if hasattr(stream, "reconfigure"):  # a Windows console is not UTF-8
            stream.reconfigure(errors="backslashreplace")
    if not args.repo or "/" not in args.repo:
        print("--repo OWNER/NAME is required (or GITHUB_REPOSITORY)", file=sys.stderr)
        return 2

    github = GitHub(args.repo, runner)
    report = Report(lines=[f"## Tracking{'' if args.apply else ' (plan)'}", ""])
    try:
        for command in dict.fromkeys(args.commands):
            HANDLERS[command](github, args.root, args.apply, report)
    except TrackingError as exc:
        print(f"error: {exc}", file=sys.stderr)
        return 2
    finally:
        summary = os.environ.get("GITHUB_STEP_SUMMARY")
        if summary:
            with Path(summary).open("a", encoding="utf-8") as output:
                output.write("\n".join(report.lines) + "\n")
    if report.failed:
        return 1
    if report.pending:
        print(f"\n{report.pending} change(s) pending; run again with --apply to make them.")
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
