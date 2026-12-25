# Generated from `tl-product-ideas` (.factory/builder_lib.py), do not edit here.
"""Starts the work of one builder, or continues it: a locked worktree, TASK.md and a draft pull request
(docs/v3/backlog-layout.md, section 5).

Nothing is ever deleted or forced. A start that fails half way leaves what it made, says so, and `resume` goes on from
there: every stage first looks at what is already done.
"""
import os
import re
import subprocess

import github_lib as G
import state_lib as S
import waves_lib as W

TYPES = ("feat", "fix", "docs", "refactor", "perf", "test", "build", "ci", "chore")
BEGIN, END = "<!-- task:begin -->", "<!-- task:end -->"
TOPIC = re.compile(r"^[a-z0-9]+(-[a-z0-9]+)*$")
PROMPT = ("Read TASK.md, then this repository's AGENTS.md and the rules it names. Carry out the task within its allowed "
          "paths, push to this branch, mark its draft pull request as ready for review, and end with the one-line report "
          "TASK.md asks for.")


class SessionError(RuntimeError):
    pass


# ---------------------------------------------------------------- names and texts
def slug(text, limit=40):
    """The first words of a title as a branch topic."""
    words, out = re.findall(r"[a-z0-9]+", text.lower()), ""
    for w in words:
        if len(out) + len(w) + 1 > limit:
            break
        out += ("-" if out else "") + w
    return out or (words[0][:limit] if words else "work")


def is_final(step, item):
    """Whether this pull request is the one that closes the step."""
    return not step["items"] or step["items"][-1]["id"] == item


def title(step, unit, kind="feat", breaking=False):
    return f"{kind}({step['id']}){'!' if breaking else ''}: {unit['title']}"


def task_text(plan, step, unit, folder):
    """TASK.md, only from the plan: no path of this computer and nothing from another repository."""
    item, final = unit["item"], is_final(step, unit["item"])
    milestone = plan["milestones"].get(step["milestone"])
    paths = [*unit["paths"], *(s for s in plan["shared"] if s not in unit["paths"])]
    checks = [f"  - {c}" for c in step["done_when"]]
    return "\n".join([
        f"# Task: {S.label(unit)} {unit['title']}", "",
        f"- **Step:** {step['id']} {step['title']}, in `{folder}/{step['file']}`: read it first",
        *([f"- **Item:** {item}" + ("; the last one of the step" if final else "")] if item else []),
        *([f"- **Milestone:** {milestone['id']} {milestone['title']}, in `{folder}/{milestone['file']}`"
           + (f"; it rests on {', '.join(milestone['decisions'])}" if milestone["decisions"] else "")] if milestone else []),
        f"- **Goal:** {unit['title']}",
        f"- **Allowed paths:** {', '.join(paths)}; a change outside them is a question to the lead who started you",
        "- **Never change:** the acceptance tests and the files in `docs/plan/`",
        *(["- **Must pass:**", *(f"  - {a}" for a in step["acceptance"])] if step["acceptance"] and final else
          ["- **Must pass:** the precheck script of this repository"]),
        *(["- **Done when:**", *checks] if final else
          [f"- **Done when:** the goal of this item is met. The whole step is done when: {'; '.join(step['done_when'])}"]),
        "- **Product docs:** when the change is visible to a user, its page in `docs/product/` changes with it",
        "- **Report:** one line: step, pull request, Done when yes or no. Never merge.", ""])


def body(step, unit, task):
    """The text of the pull request: the line that names the step, then the task as the record of what was asked."""
    final = " final" if is_final(step, unit["item"]) else ""
    return f"Step: {step['id']}{final}\n\n{BEGIN}\n{task}{END}\n"


def task_of(text):
    """The task kept in a pull request, or None."""
    text = (text or "").replace("\r\n", "\n")
    if BEGIN not in text or END not in text:
        return None
    return text.split(BEGIN, 1)[1].split(END, 1)[0].lstrip("\n")


# ---------------------------------------------------------------- git
def worktrees(clone):
    """{branch: folder} of every worktree of a clone."""
    out, folder = {}, None
    for line in W.git(clone, "worktree", "list", "--porcelain").splitlines():
        if line.startswith("worktree "):
            folder = os.path.normpath(line[9:])
        elif line.startswith("branch refs/heads/"):
            out[line[18:]] = folder
    return out


def branches(clone):
    """(local branches, branches on GitHub)."""
    local = W.git(clone, "for-each-ref", "--format=%(refname:short)", "refs/heads").split()
    remote = [ln.split("refs/heads/", 1)[1] for ln in W.git(clone, "ls-remote", "--heads", "origin").splitlines()]
    return set(local), set(remote)


def _write_task(folder, text):
    exclude = W.git(folder, "rev-parse", "--path-format=absolute", "--git-path", "info/exclude")
    os.makedirs(os.path.dirname(exclude), exist_ok=True)
    old = ""
    if os.path.exists(exclude):
        with open(exclude, encoding="utf-8") as f:
            old = f.read()
    if "TASK.md" not in old.split():
        with open(exclude, "a", encoding="utf-8", newline="\n") as f:
            f.write(("" if not old or old.endswith("\n") else "\n") + "TASK.md\n")
    with open(os.path.join(folder, "TASK.md"), "w", encoding="utf-8", newline="\n") as f:
        f.write(text)


# ---------------------------------------------------------------- the unit to work on
def find(state, sid, item=None):
    units = [u for u in state["units"] if u["step"] == sid]
    if not units:
        raise SessionError(f"there is no step {sid} here")
    if units[0]["state"] == S.DONE and len(units) == 1 and not units[0]["item"]:
        raise SessionError(f"step {sid} is done")
    if item:
        units = [u for u in units if u["item"] == item]
        if not units:
            raise SessionError(f"step {sid} has no item {item}")
    if len(units) > 1:
        raise SessionError(f"step {sid} has several items, name one with --item: "
                           + ", ".join(f"{u['item']} ({u['state']})" for u in units))
    return units[0]


def refusal(unit):
    """Why a unit cannot start, or None."""
    if unit["state"] == S.READY:
        return "; ".join(f"{t} is first: both change {a}" + (f" ({b})" if a != b else "") for t, a, b in unit["clash"]) or None
    if unit["state"] in (S.WORK, S.REVIEW):
        running = ", ".join(f"#{p['number']}" for p in unit["pulls"] if not p["merged"])
        return f"it is {unit['state']}" + (f" ({running}); continue it with --resume" if running else "; " + "; ".join(unit["why"]))
    return f"it is {unit['state']}" + (": " + "; ".join(unit["why"]) if unit["why"] else "")


def _branch_of(unit, clone, topic):
    """The branch to continue: of the open pull request, else the one left by a start that failed half way."""
    still = [p["branch"] for p in unit["pulls"] if not p["merged"]]
    if still:
        return still[-1]
    local, remote = branches(clone)
    mine = f"{unit['step']}-"
    if unit["item"] or topic:
        found = [b for b in local | remote if b == mine + (unit["item"] or topic)]
    else:
        merged = {p["branch"] for p in unit["pulls"]}
        found = sorted(b for b in local | remote if b.startswith(mine) and b not in merged)
    if not found:
        raise SessionError(f"nothing of {S.label(unit)} has been started: run it without --resume")
    if len(found) > 1:
        raise SessionError(f"several branches of {S.label(unit)}, name one with --topic: {', '.join(found)}")
    return found[0]


# ---------------------------------------------------------------- start and resume
def run(plan, state, wave, workspace, gh, sid, item=None, topic=None, resume=False, kind="feat", breaking=False, say=print, identify=None):
    """Starts or continues one unit. Returns (worktree folder, pull request url). `identify(folder, task)` makes the
    worktree act as the factory app, before the first commit."""
    if state["error"]:
        raise SessionError(state["error"])
    if kind not in TYPES:
        raise SessionError(f"type {kind}: use one of {', '.join(TYPES)}")
    unit, step = find(state, sid, item), plan["steps"][sid]
    if topic and (unit["item"] or not TOPIC.match(topic)):
        raise SessionError("the branch of an item is named after its id" if unit["item"] else f"topic {topic} is not kebab-case")
    clone = os.path.join(workspace, wave["repo"])
    still = [p for p in unit["pulls"] if not p["merged"]]
    if unit["stopped"]:
        raise SessionError(f"{S.label(unit)} is stopped: it goes on when a person closes #{unit['stopped']}")
    if not (resume and still):  # a running one needs no permission to go on; everything else does
        why = refusal(unit)
        if why:
            raise SessionError(f"{S.label(unit)} cannot start: {why}")
    branch = _branch_of(unit, clone, topic) if resume else f"{sid}-{unit['item'] or topic or slug(step['title'])}"
    folder, made = os.path.join(workspace, f"{wave['repo']}-{branch}"), []
    try:
        folder = _worktree(clone, branch, folder, resume, made, say)
        task = (task_of(still[-1]["body"]) if still else None) or task_text(plan, step, unit, wave["folder"])
        if not (resume and os.path.exists(os.path.join(folder, "TASK.md"))):
            _write_task(folder, task)
            say("TASK.md written (git ignores it)")
        if identify:
            identify(folder, task)
        if still:
            url = still[-1]["url"]
        else:
            name = title(step, unit, kind, breaking)
            if W.git(folder, "rev-list", "--count", "origin/main..HEAD") == "0":
                W.git(folder, "commit", "-q", "--allow-empty", "-m", name)  # a pull request needs a commit
            W.git(folder, "push", "-q", "-u", "origin", branch)
            made.append(f"the branch {branch} on GitHub")
            url = gh.create_draft(wave["repo"], branch, name, body(step, unit, task))
            say(f"draft pull request: {url}")
    except (OSError, subprocess.TimeoutExpired, G.GitHubError) as e:
        raise SessionError(f"{e}\n" + (f"There is now: {'; '.join(made)}. Nothing is removed. Go on with: " if made else "Try: ")
                           + f"session {sid}{f' --item {item}' if item else ''}"
                           + (f" --topic {branch[len(sid) + 1:]}" if not item and made else "")
                           + (" --resume" if made or resume else "")) from e
    return folder, url


def _worktree(clone, branch, folder, resume, made, say):
    there = worktrees(clone).get(branch)
    if there and resume:
        if not os.path.isdir(there):
            raise OSError(f"git knows a worktree {there}, but the folder is gone: run `git worktree repair` or remove it")
        say(f"worktree: {there}")
        return there
    local, remote = branches(clone)
    if not resume:
        if branch in local | remote or os.path.exists(folder):
            raise SessionError(f"{branch} is there already: continue it with --resume, or take another name with --topic")
        new = ["-b", branch, folder, "origin/main"]
    else:
        new = [folder, branch] if branch in local else ["--track", "-b", branch, folder, f"origin/{branch}"]
        if branch not in local:
            W.git(clone, "fetch", "-q", "origin", f"{branch}:refs/remotes/origin/{branch}")
    if new[-1] == "origin/main":
        new = ["--no-track", *new]
    W.git(clone, "worktree", "add", "-q", "--lock", "--reason", f"{branch}: session working", *new)
    made.append(f"the worktree {folder}")
    say(f"worktree: {folder}")
    return folder


def commands(folder):
    """How to start the builder: as a session of its own, or as a teammate of the lead."""
    return [f"a session: cd \"{folder}\" && claude --agent builder \"{PROMPT}\"",
            f"a teammate: agent type builder, name {os.path.basename(folder)}, prompt: Work only in {folder}. {PROMPT}"]
