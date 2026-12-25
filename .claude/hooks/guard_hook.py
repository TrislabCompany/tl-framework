# Generated from `tl-product-ideas` (scripts/guard_hook.py), do not edit here.
"""PreToolUse hook for builder sessions (D-49, docs/v2/factory-lanes.md section 4.5). Copy the entry from
docs/v2/hooks-template.md into a repository's .claude/settings.json. Reads the tool call as JSON on stdin; exit 2
with a message on stderr refuses it.

Refuses: `gh pr merge` from a session started with a role (a call with an agent_type: every v3 lead and builder, and
a v2 teammate). The plain lead of construction's wave 1 merges a step's pull request after the person approved it,
until construction has adopted v3 (docs/v3/cutover.md, C5). Also refuses: a forced `git push` or `git worktree remove`, wherever the flag stands; an
edit inside a main clone (work happens in a worktree); an edit outside the Allowed paths of the TASK.md in the
worktree; an edit in a worktree whose TASK.md names another teammate than the call's agent_type; a Bash command that
writes a file (sed -i, >, >>, tee) where an edit would be refused; a heavy run (dotnet test, playwright, docker build,
docker compose up --build) while the session holds no slot, see `product.py slot`. The slot rule applies only in a
workspace that has the tl-product-ideas clone next to the repository; a clone elsewhere runs heavy freely.
A call that the hook cannot check, because it fails itself, is refused too.
v3 (D-59, docs/v3/quality-gates.md) adds: a push to `main` is refused; `factory token verifier`, reading an app's key
(`cmdkey`, the Credential Manager, `key_lib`) and any `gh auth` command are refused, as is `factory rollback` (a person's);
a push in a repository with `.factory/factory.py` runs `check --public` first and is refused when it fails; an allowed
in a worktree that acts as the factory app (`factory identity`), a writing `gh pr|issue|label` without
`factory gh` is refused; a lead, builder or worktree of the app pushes no tag with git (`factory tag` makes it); a path may hold `*` (one folder) and `**` (across folders); a write target that starts with a shell variable is judged by
what the variable holds, and allowed when it cannot be known (a quoted target is missed as well).
A teammate's calls carry the lead's cwd, so a Bash command's folder comes from its leading `cd <folder> &&` (a heavy
run also from `-C <folder>`), else from cwd. A write outside any worktree with a TASK.md (/dev/null, temp folders) is
allowed.
"""

import json
import os
import re
import subprocess
import sys

HEAVY = re.compile(
    r"\b(dotnet\s+test|playwright\s+test|docker\s+build|docker\s+compose\s+up\b.*--build|npx\s+playwright)"
)
MERGE = re.compile(r"\bgh\s+pr\s+merge\b")
ARG = r"(\"[^\"]+\"|'[^']+'|[^\s;&|<>]+)"
CD = re.compile(r"^\s*cd\s+" + ARG + r"\s*&&")
DASH_C = re.compile(r"\s-C\s+" + ARG)
REDIRECT = re.compile(r"(?<![=>-])\d?>{1,2}(?!&)\s*" + ARG)
TEE = re.compile(r"\btee\s+(?:-\w+\s+)*" + ARG)
SED = re.compile(r"\bsed\b([^;&|]*)")
QUOTED = re.compile(r"\"[^\"]*\"|'[^']*'")
SHELL_C = re.compile(r"\b(?:(?:ba|z)?sh\s+-\w*c|eval|python3?(?:\.exe)?\s+-c|node\s+-e|pwsh(?:\.exe)?\s+-c\w*)\s+(\"[^\"]*\"|'[^']*')")
GIT = r"\bgit(?:\.exe)?(?:\s+-[Cc]\s+\S+|\s+--?[\w-]+(?:=\S+)?)*\s+"
PUSH = re.compile(GIT + r"push\b([^;&|\n]*)")
FORCE_PUSH = re.compile(r"--force|-[nqdvu46]*f|\+.")  # also --force-with-lease, and +<branch>, which forces one branch
REMOVE = re.compile(GIT + r"worktree\s+remove\b([^;&|\n]*)")
FORCE_REMOVE = re.compile(r"--force|-f")


MAIN_PUSH = re.compile(r"(?:^|[:\s+])(?:refs/heads/)?main$")
IDENTITY = re.compile(r"\bfactory(?:\.py)?\s+token\s+(?:\S+\s+)*verifier\b|\bgh\s+auth\b|\bcmdkey\b|\bkey_lib\b"
                      r"|tl-factory/trislab|Credential\s*Manager|\bCredRead|\bfactory(?:\.py)?\s+rollback\b")


BARE_GH = re.compile(r"(?<!factory\.py )(?<![\w.-])gh\s+(?:pr\s+(?:create|edit|ready|comment|close)"
                     r"|issue\s+(?:create|edit|comment|close)|label\s+create)\b")


def acts_as_app(folder):
    """Whether `factory identity` has made the worktree at folder act as the factory app."""
    r = subprocess.run(["git", "-C", folder, "config", "--get", "factory.identity"], capture_output=True, text=True)
    return r.returncode == 0 and bool(r.stdout.strip())


TAG_REF = re.compile(r"refs/tags/|^--(?:tags|follow-tags|mirror)$|(?:^|[:/])v\d+\.\d+\.\d+(?:-rc\.\d+)?$")


def pushes_tag(cmd):
    """Whether a `git push` in cmd names a tag or a version."""
    plain = code_of(cmd)
    return any(TAG_REF.search(a) for m in PUSH.finditer(plain) for a in m.group(1).split())


def code_of(cmd):
    """The command without the text of quotes that hold a space (a commit message is data), but with the command given
    to `bash -c` or `eval`, which runs."""
    plain = QUOTED.sub(lambda m: '""' if re.search(r"\s", m.group(0)) else m.group(0)[1:-1], cmd.replace("\\\n", " "))
    return plain + " ; " + " ; ".join(code_of(m.group(1)[1:-1]) for m in SHELL_C.finditer(cmd))


def pushes_main(cmd):
    """Whether a `git push` in cmd names main as a branch or as the end of a refspec. A bare `git push` is judged by the
    current branch elsewhere: only a call that says `main` is refused here."""
    plain = code_of(cmd)
    return any(MAIN_PUSH.search(a) for m in PUSH.finditer(plain) for a in m.group(1).split() if not a.startswith("-"))


def forced(cmd):
    """A refusal when cmd forces a git push or a worktree removal, else None. Quoted text with a space in it is data (a
    commit message), except the command given to `bash -c` or `eval`; other quotes are only taken off."""
    for m in SHELL_C.finditer(cmd):
        msg = forced(m.group(1)[1:-1])
        if msg:
            return msg
    plain = QUOTED.sub(lambda m: '""' if re.search(r"\s", m.group(0)) else m.group(0)[1:-1], cmd.replace("\\\n", " "))
    if any(FORCE_PUSH.match(a) for m in PUSH.finditer(plain) for a in m.group(1).split()):
        return "An agent never forces a push: merge origin/main into your branch and push normally, or report it."
    if any(FORCE_REMOVE.match(a) for m in REMOVE.finditer(plain) for a in m.group(1).split()):
        return "An agent never forces a worktree removal: it can delete uncommitted work. Report it."
    return None


def _abs(folder, base):
    """folder (quotes stripped, git-bash /c/x turned into C:/x on Windows) as an absolute path, relative to base. A path
    that starts with a shell variable is expanded; one that stays unknown ($X, $(..), `..`, ~) returns None."""
    f = folder.strip("\"'")
    if "$" in f or "`" in f or f.startswith("~"):
        f = os.path.expandvars(os.path.expanduser(f))
        if "$" in f or "`" in f or f.startswith("~"):
            return None
    if os.name == "nt" and re.match(r"^/[a-zA-Z]/", f):
        f = f[1] + ":" + f[2:]
    return os.path.abspath(os.path.join(base, f))


def _base(cmd, cwd):
    """The folder a command runs in: its leading `cd <folder> &&`, else cwd."""
    m = CD.match(cmd)
    return (_abs(m.group(1), cwd) or cwd) if m else cwd


def write_targets(cmd, cwd):
    """The absolute paths a Bash command writes with sed -i, >, >> or tee. The common forms, not every shell trick.
    Quoted text is blanked first, so a `>` or a sed script inside quotes is no target (a quoted target is missed)."""
    base, plain = _base(cmd, cwd), QUOTED.sub('""', cmd)
    out = [m.group(1) for m in REDIRECT.finditer(plain)] + [m.group(1) for m in TEE.finditer(plain)]
    for m in SED.finditer(plain):
        args = m.group(1).split()
        if not any(a == "--in-place" or re.match(r"-[a-zA-Z]*i", a) for a in args if a.startswith("-")):
            continue
        scripted = any(a in ("-e", "-f") for a in args)
        pos, skip = [], False
        for a in args:
            if skip:
                skip = False
            elif a in ("-e", "-f"):
                skip = True
            elif not a.startswith("-"):
                pos.append(a)
        out += pos if scripted else pos[1:]
    # a `cd` that is not the leading `cd <folder> &&` moves the folder in a way we do not follow: a relative path is unknown
    moved = not CD.match(cmd) and re.search(r"(^|[;&|\n(]\s*)cd\s", plain)
    out = [p for p in out if not (moved and not re.match(r"^(/|~|\$|[a-zA-Z]:)", p))]
    paths = [_abs(p, base) for p in out if p != '""' and not p.startswith("/dev/")]
    return [p for p in paths if p]


def _top(path):
    d = path
    while d and not os.path.isdir(d) and os.path.dirname(d) != d:
        d = os.path.dirname(d)
    r = subprocess.run(["git", "-C", d, "rev-parse", "--show-toplevel"], capture_output=True, text=True)
    return r.stdout.strip() if r.returncode == 0 else ""


def allowed_paths(task_file):
    """The paths listed after `Allowed paths:` in TASK.md, or None when the line names none."""
    if not os.path.isfile(task_file):
        return None
    for ln in open(task_file, encoding="utf-8"):
        m = re.match(r"- \*\*Allowed paths:\*\* (.*?)(?:;|$)", ln)
        if m:
            parts = [p.strip() for p in m.group(1).split(",")]
            return None if parts[0].startswith("the folders of this item") else parts
    return None


def teammate(task_file):
    """The teammate named in TASK.md, or None (a solo builder, or no TASK.md)."""
    if not os.path.isfile(task_file):
        return None
    for ln in open(task_file, encoding="utf-8"):
        m = re.match(r"- \*\*Teammate:\*\* (\S+)", ln)
        if m:
            return m.group(1)
    return None


def glob(allowed):
    """The expression of an allowed path with `*` (within one folder) or `**` (across folders, also none)."""
    out, i = "", 0
    while i < len(allowed):
        if allowed.startswith("**/", i):
            out, i = out + "(?:.*/)?", i + 3
        elif allowed.startswith("**", i):
            out, i = out + ".*", i + 2
        elif allowed[i] == "*":
            out, i = out + "[^/]*", i + 1
        else:
            out, i = out + re.escape(allowed[i]), i + 1
    return re.compile(out + r"(?:/.*)?\Z")


def inside(path, top, allowed):
    """Whether path is the allowed file or folder (relative to top) or lies below it: src/Foo is not src/FooBar. An allowed
    path may hold * and **."""
    rel = os.path.relpath(path, top).replace("\\", "/")
    a = os.path.normpath(allowed.strip("/") or ".").replace("\\", "/")
    if "*" in a:
        return bool(glob(a).match(rel))
    return a == "." or rel == a or rel.startswith(a + "/")


def task_refusal(path, agent):
    """A refusal when path lies in a worktree with a TASK.md that it breaks (another teammate's, or outside the
    Allowed paths), else None."""
    top = _top(path)
    if not top:
        return None
    if os.path.isdir(os.path.join(top, ".git")):
        return f"{top} is a main clone: work in your own worktree."
    task = os.path.join(top, "TASK.md")
    mate = teammate(task)
    if mate and agent and mate != agent:
        return f"{top} belongs to teammate {mate}, not {agent}: work only in your own worktree."
    allowed = allowed_paths(task)
    if allowed and not any(inside(path, top, a) for a in allowed):
        return f"{path} is outside the Allowed paths of TASK.md ({', '.join(allowed)}): ask the person who started you."
    return None


def decide(call, slots_held=None, public_check=None):
    """Returns a refusal message, or None to allow. slots_held: names holding a slot, None when unknown. public_check: what
    runs before a push, given the folder: a refusal message or None (`public_before_push`)."""
    tool, inp, cwd = call.get("tool_name"), call.get("tool_input") or {}, call.get("cwd") or os.getcwd()
    if tool == "Bash":
        cmd = inp.get("command", "")
        if MERGE.search(cmd) and call.get("agent_type"):
            return "A lead, builder or teammate never runs gh pr merge."
        msg = forced(cmd)
        if msg:
            return msg
        if IDENTITY.search(code_of(cmd)):
            return ("An agent never asks for the verifier's token, reads an app's key, runs `gh auth` or rolls a "
                    "repository back: those are a person's, or `factory verify`'s. Report it.")
        if pushes_main(cmd):
            return "An agent never pushes to main: push your branch and open a pull request."
        m = CD.match(cmd) or DASH_C.search(cmd)
        where = (_abs(m.group(1), cwd) if m else None) or cwd
        if BARE_GH.search(code_of(cmd)) and acts_as_app(where):
            return ("This worktree acts as the factory app: write to GitHub with `python .factory/factory.py gh ...`, "
                    "or the pull request or comment is the person's.")
        if pushes_tag(cmd) and (call.get("agent_type") or acts_as_app(where)):
            return ("An agent never pushes a tag with git: `python .factory/factory.py tag <repository> "
                    "<module>/v<x.y.z>` checks it and makes it.")
        folder = os.path.basename(_top(where)) or "<worktree folder>"
        if HEAVY.search(cmd) and slots_held is not None and folder not in slots_held:
            return (
                f"Heavy run: at most two run at once. Take a slot first: in the tl-product-ideas clone next to this "
                f"repository, run `python scripts/product.py slot take {folder}`, and `slot release {folder}` when "
                f"the run is done."
            )
        if PUSH.search(cmd) and public_check:
            msg = public_check(where)
            if msg:
                return msg
        for path in write_targets(cmd, cwd):
            msg = task_refusal(path, call.get("agent_type"))
            if msg:
                return msg + " Report it; never write the file another way."
        return None
    if tool in ("Edit", "Write", "NotebookEdit"):
        path = os.path.abspath(inp.get("file_path") or inp.get("notebook_path") or "")
        return task_refusal(path, call.get("agent_type"))
    return None


def public_before_push(folder, run=subprocess.run):
    """`factory check --public` of the repository that holds folder, before a push. None when it has no .factory/factory.py
    (v2 repositories) or the check passes; else the refusal, with the last lines of its answer."""
    top = _top(folder)
    script = os.path.join(top, ".factory", "factory.py") if top else ""
    if not os.path.isfile(script):
        return None
    try:
        r = run([sys.executable, script, "check", "--public"], cwd=top, capture_output=True, text=True, encoding="utf-8",
                timeout=300)
    except (OSError, subprocess.TimeoutExpired) as e:
        return f"`factory check --public` could not run before the push ({type(e).__name__}), so the push is refused. Report it."
    if r.returncode:
        tail = " | ".join((r.stdout + r.stderr).strip().splitlines()[-5:])
        return f"`factory check --public` fails, so nothing is pushed: {tail[:600]}"
    return None


def slots_held(ws):
    """Names holding a slot in the workspace ws, or None when ws has no tl-product-ideas clone (no slots there)."""
    if not os.path.isfile(os.path.join(ws, "tl-product-ideas", "scripts", "product.py")):
        return None
    d = os.path.join(ws, ".slots")
    if not os.path.isdir(d):
        return []
    out = []
    for f in os.listdir(d):
        try:
            out.append(json.load(open(os.path.join(d, f), encoding="utf-8"))["name"])
        except (OSError, ValueError, KeyError):
            pass
    return out


def main():
    try:
        call = json.load(sys.stdin)
        top = _top(call.get("cwd") or os.getcwd())
        msg = decide(call, slots_held(os.path.dirname(top)) if top else None, public_before_push)
    except Exception as e:  # any other exit code than 2 lets the call through
        msg = f"The guard hook failed, so this call is not checked and is refused ({type(e).__name__}: {e}). Report it."
    if msg:
        print(msg, file=sys.stderr)
        return 2
    return 0


if __name__ == "__main__":
    sys.exit(main())
