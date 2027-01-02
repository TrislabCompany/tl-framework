# Generated from `tl-product-ideas` (.factory/lane_lib.py), do not edit here.
"""Which approved task a pull request belongs to, and what that lets it change (ADR-038, docs/v3/quality-gates.md section 4).

Outside the repositories where a person approves, the approved task takes the place of a person's approval, so code
establishes it and not the verifier: from the branch, the title and the line `Task:` of the pull request, and from the
task as it is on `main` of the headquarters, read through GitHub. Whatever cannot be read raises, and then there is no
verdict. Nothing that the pull request says about its own approval counts.
"""
import re

import gates_lib
import github_lib as G
import plan_schema_lib as PS

NUMBER = r"\d+(?:\.\d+){3}(?![\d.]*\d)"
BRANCH = re.compile(rf"^({NUMBER})")
SCOPE = re.compile(r"^\s*[A-Za-z]+\(([^)]*)\)")  # feat(0.1.2.3): what
LINE = re.compile(rf"^Task: ({NUMBER})[ \t]*\r?$", re.M)  # the line that `session` writes; a link to a task names none
DATE = re.compile(r"\d{4}-\d\d-\d\d")
# The labels of a small change of the spec, and the files that each is meant for.
LABELS = {"test-fixup": ("tests/acceptance/**",), "paths-widen": ("docs/plan/**",),
          "additive-contract": ("docs/plan/contracts/**",)}


def _listed(files):
    """The files as lines of lane.txt. Git allows a line break in a name, and a name must not write a line of its own."""
    return ["- " + "".join(c if c.isprintable() else "?" for c in f) for f in files]


class Lane:
    """`task`: its number. `gates`: the gate files that it changes and the task names. `refused`: [(file, why)]; with one
    of them the pull request fails, and no session is spent on it."""

    def __init__(self, task, gates=(), refused=()):
        self.task, self.gates, self.refused = task, list(gates), list(refused)

    def text(self):
        """lane.txt, for the verifier."""
        return "\n".join(["lane: task", f"task: {self.task}, approved and open",
                          "gate files that it may change:" + ("" if self.gates else " none"),
                          *_listed(self.gates), ""])


class Person:
    """Where a person approves: the changed files that do not merge without that person."""

    def __init__(self, files):
        self.files = list(dict.fromkeys(files))

    def text(self):
        """lane.txt, for the verifier."""
        return "\n".join(["lane: person", "it merges only when a person approves these changed files:",
                          *_listed(self.files), ""])


def names(pull):
    """[(where, the tasks named there)] of the branch, the title and the text."""
    scope = SCOPE.match(pull.get("title") or "")
    return [("branch", set(BRANCH.findall(pull.get("branch") or ""))),
            ("title", set(re.findall(rf"(?<![\d.]){NUMBER}", scope.group(1))) if scope else set()),
            ("line `Task:`", set(LINE.findall(pull.get("body") or "")))]


def read_task(gh, conf, number):
    """The fields of a task on main of the headquarters, or None when the plan has no such task."""
    home, wanted = conf["headquarters"], re.compile(rf"{re.escape(PS.PLAN)}/.+/{re.escape(number)}-[^/]+\.md")
    found = [p for p in gh.tree(home) if wanted.fullmatch(p)]
    if not found:
        return None
    if len(found) > 1:
        raise G.GitHubError(f"the plan has task {number} twice")
    text = gh.file(home, found[0])
    try:
        fields = PS.front_matter(text or "")[0]
    except PS.PlanError as e:
        raise G.GitHubError(f"task {number} cannot be read: {e}") from None
    paths = fields.get("paths")
    if fields.get("task") != number or not isinstance(fields.get("repo"), str) or not isinstance(paths, list) \
            or not all(isinstance(p, str) for p in paths):
        raise G.GitHubError(f"task {number} cannot be read: its file lacks its number, repo or paths")
    return fields


def gates_of(gh, repo, files):
    """The gate files among these, by the list in the code and what the repository's main adds to it."""
    kits = [gh.file(repo, f"kits/{name}/kit.yaml") for name in gh.folder(repo, "kits")]
    return gates_lib.gate_files(files, gh.file(repo, ".factory/gates.yaml"), [k for k in kits if k])


def of(gh, conf, repo, pull, files):
    """The lane of a pull request outside `person_approves`, or None when it names no task."""
    named = names(pull)
    every = set().union(*(found for _, found in named))
    if not every:
        return None
    if len(every) > 1 or not all(found for _, found in named):
        said = ", ".join(f"the {where} {' and '.join(sorted(found)) or 'none'}" for where, found in named)
        return Lane(None, refused=[("", f"its branch, title and line `Task:` do not name the same task: {said}")])
    number = every.pop()
    task = read_task(gh, conf, number)
    if not task:
        return Lane(number, refused=[("", f"task {number} is not in the plan")])
    why = []
    if task["repo"] != repo:
        why.append(f"task {number} changes {task['repo']}, not {repo}")
    if not DATE.fullmatch(str(task.get("approved") or "")):
        why.append(f"task {number} is not approved")
    why += [f"task {number} is {field} already" for field in ("tested", "released") if task.get(field)]
    refused, gates = [("", w) for w in why], []
    for f in gates_of(gh, repo, files):
        if f.startswith(gates_lib.ACCEPTANCE):
            refused.append((f, "the pull request of a task never changes an acceptance test"))
        elif gates_lib.named(task["paths"], f):
            gates.append(f)
        else:
            refused.append((f, f"a gate file that the paths of task {number} do not name"))
    return Lane(number, gates, refused)


def labels(pull, files):
    """The labels of a pull request that count. One for a small change of the spec counts only when the pull request names
    no task and changes only the files that the label is meant for."""
    task = any(found for _, found in names(pull))

    def counts(label):
        return label not in LABELS or not task and bool(files) and all(
            any(gates_lib.pattern(p).match(f) for p in LABELS[label]) for f in files)
    return [x for x in pull["labels"] if counts(x)]
