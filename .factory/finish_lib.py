# Generated from `tl-product-ideas` (.factory/finish_lib.py), do not edit here.
"""The end of a step and of a milestone (docs/v3/backlog-layout.md, section 4): whether a step is really done, and the UAT
of a milestone, which a person approves or rejects.

No file holds a state. A UAT round is one `uat` issue and one tag; the fix steps of a rejection are a draft pull request.
"""
import json
import os
import re
import subprocess
import tempfile

import builder_lib as B
import github_lib as G
import log_lib as L
import plan_lib as P
import state_lib as S
import waves_lib as W

HOW = {
    "product": "Open the tag in a folder of its own, `git fetch --tags && git worktree add ../{repo}-{tag} {tag}`, and start "
               "the product there as its README says, on the ports in `docs/local-ports.md`.",
    "framework": "Run the acceptance tests of a sample product on the release candidate, and read the changelog.",
    "platform": "Run the changed workflows in the scratch repository: they are green, and red where they should be.",
    "starter": "Make a fresh copy at the tag and run `init-repo-setup` in it: the copy builds and its tests pass.",
    "factory": "Run the changed commands at the tag, first with `--dry-run` where they have it.",
}


class FinishError(RuntimeError):
    pass


# ---------------------------------------------------------------- a step
def _missing_proof(repo, pull, check, gh):
    """Why the acceptance tests of a pull request prove nothing, or None."""
    answers = [a for name, a in gh.checks(repo, pull["head"]) if name.split(" / ")[-1] == check]
    if not answers:
        return f"no check `{check}` ran on #{pull['number']}"
    if None in answers:
        return f"the check `{check}` still runs on #{pull['number']}"
    return None if set(answers) == {"SUCCESS"} else f"the check `{check}` is not green on #{pull['number']}"


def step_open(plan, state, repo, sid, check, gh):
    """Everything that keeps a step from being done; an empty list means that it is."""
    if state["error"]:
        raise FinishError(state["error"])
    if sid in plan["finished_before"]:
        return []
    if sid not in plan["steps"]:
        raise FinishError(f"there is no step {sid} here")
    finals = [p for p in gh.pulls(repo) if G.step_of(p)[:2] == (sid, True)]
    final = max(finals, key=lambda p: (p["merged"], p["number"]), default=None)
    out = []
    if not final:
        out.append(f"no pull request says `Step: {sid} final`")
        out += [G.step_of(p)[2] for p in gh.pulls(repo) if G.step_of(p)[2] and f"Step: {sid} final" in (p["body"] or "")]
        out += [f"{S.label(u)} is {u['state']}" + (f": {'; '.join(u['why'])}" if u["why"] else "")
                for u in state["units"] if u["step"] == sid]
    elif not final["merged"]:
        out.append(f"#{final['number']} is {'a draft' if final['draft'] else 'open'}, not merged")
    if final and plan["steps"][sid]["acceptance"]:
        out.append(_missing_proof(repo, final, check, gh))
    return [o for o in out if o]


# ---------------------------------------------------------------- the rounds of a milestone
def tag_name(mid, number):
    """A rejected round keeps its tag, so that the next one can be compared with it."""
    return f"{mid}-uat" + (f"-{number}" if number > 1 else "")


def _milestone(plan, state, mid):
    if state["error"]:
        raise FinishError(state["error"])
    if mid not in plan["milestones"]:
        raise FinishError(f"there is no milestone {mid} here")
    return plan["milestones"][mid]


def _current(plan, state, repo, mid, gh):
    """(the milestone, its open `uat` issue, the number of the round)."""
    m, rounds = _milestone(plan, state, mid), S.uat_issues(gh.issues(repo, "uat"), mid)
    if state["milestones"][mid] != S.TESTED or not rounds:
        raise FinishError(f"{mid} is not in UAT: it is {state['milestones'][mid] or 'being built'}")
    return m, rounds[-1], len(rounds)


# ---------------------------------------------------------------- uat start
def _not_ready(plan, state, wave, m, check, gh):
    """Why a milestone cannot go to a person, as lines."""
    mid, now = m["id"], state["milestones"][m["id"]]
    if wave.get("uat") == "none":
        return [f"{wave['repo']} has no UAT: a person approves each of its pull requests"]
    if now in (S.TESTED, S.APPROVED):
        return [f"it is {now}"]
    out = list(state["holds"][mid])
    if S.spec_open(gh.pulls(wave["repo"]), mid):
        out.append("a pull request that changes its steps is not merged")
    for sid in m["steps"] + m["fixes"]:
        out += [f"step {sid}: {why}" for why in step_open(plan, state, wave["repo"], sid, check, gh)]
    if not re.search(r"^- \[[ x]\] \S", P.section(m["body"], "What to test at UAT"), re.M):
        out.append(f"{m['file']} does not say what to test at UAT")
    return out


def _main_problems(repo, sha, ignore, gh):
    """The checks of a commit of main that are red or still run."""
    return [f"main ({sha[:7]}): the check {name} " + ("still runs" if answer is None else "is not green")
            for name, answer in gh.checks(repo, sha) if name.split(" / ")[-1] not in ignore and answer not in G.GREEN]


def pack(plan, wave, m, tag, sha, reviews, gh):
    """The text of the `uat` issue: everything a person needs to test the milestone."""
    base, built = f"https://github.com/{G.ORG}/{wave['repo']}", []
    for sid in m["steps"] + m["fixes"]:
        pulls = ", ".join(f"#{p['number']}" for p in gh.pulls(wave["repo"]) if p["merged"] and G.step_of(p)[0] == sid)
        built.append(f"- {sid} {plan['steps'][sid]['title']}" + (f" ({pulls})" if pulls else ""))
    return "\n".join([
        f"Milestone: {m['id']}", "",
        f"**{m['title']}** is built and waits for your test: tag [`{tag}`]({base}/tree/{tag}), commit {sha[:7]}, "
        f"[the milestone]({base}/blob/{tag}/{wave['folder']}/{m['file']}).", "",
        "## What to test", "", P.section(m["body"], "What to test at UAT"), "",
        "## How to test it", "", HOW[wave.get("uat", "product")].format(repo=wave["repo"], tag=tag), "",
        "## What was built", "", *built, "",
        "## Review results", "", reviews.strip(), "",
        "## Your answer", "", "In a terminal, in this repository:", "",
        f"- `python .factory/factory.py uat approve {m['id']}` unlocks the next milestone.",
        f"- `python .factory/factory.py uat reject {m['id']} --fix <step> \"<what is wrong>\"` drafts one fix step for each "
        "`--fix`.", ""])


def start(plan, state, wave, mid, reviews, conf, gh, dry=False):
    """Tags main and opens the `uat` issue. Returns the lines to print."""
    m, repo = _milestone(plan, state, mid), wave["repo"]
    why = _not_ready(plan, state, wave, m, conf["acceptance_check"], gh)
    if why:
        raise FinishError(f"{mid} cannot go to UAT:\n  " + "\n  ".join(why))
    if not (reviews or "").strip():
        raise FinishError("--reviews names a file with the results of the milestone's reviews; it is empty or not given")
    before = len(S.uat_issues(gh.issues(repo, "uat"), mid))
    tag = tag_name(mid, before + 1)
    there = gh.tag(repo, tag)  # left by a start that could not open its issue
    sha = there or gh.head(repo)
    if before and gh.tag(repo, tag_name(mid, before)) == sha:
        raise FinishError(f"{mid} cannot go to UAT: nothing has merged since {tag_name(mid, before)} was rejected")
    why = _main_problems(repo, sha, conf["breaker"]["ignore_checks"], gh)
    if why:
        raise FinishError(f"{mid} cannot go to UAT:\n  " + "\n  ".join(why))
    text = pack(plan, wave, m, tag, sha, reviews, gh)
    if dry:
        return [f"would tag {sha[:7]} as {tag} and open this issue:", "", text]
    if not there:
        gh.create_tag(repo, tag, sha)
    try:
        url = gh.open_issue(repo, f"{mid.upper()} ready for UAT: {m['title']}", text, ("needs-human", "uat"))
    except G.GitHubError as e:
        raise FinishError(f"{e}\nThe tag {tag} is there, the issue is not: run the same command again") from e
    return [f"{mid} is in UAT: {url}"]


# ---------------------------------------------------------------- uat approve
def approve(plan, state, wave, mid, gh):
    _, issue, _ = _current(plan, state, wave["repo"], mid, gh)
    gh.close_issue(wave["repo"], issue["number"], issue["body"], ("uat", "uat-approved"))
    return [f"{mid} is approved (#{issue['number']}); the next milestone may build"]


# ---------------------------------------------------------------- uat reject
def _short(text, limit=80):
    return text if len(text) <= limit else text[:limit - 1].rsplit(" ", 1)[0] + "…"


def fix_files(plan, m, fixes, tag, files):
    """{path: text} of the new steps and the changed milestone. `fixes` is [(the step that built it, what is wrong)]."""
    out, ids = {}, []
    for origin, text in fixes:
        step, lane = plan["steps"][origin], origin.rsplit(".", 1)[0]
        used = [s for s in (*plan["steps"], *plan["finished_before"], *ids) if s.rsplit(".", 1)[0] == lane]
        sid, title = f"{lane}.{max(P.step_key(s)[2] for s in used) + 1}", _short(f"Fix: {text}")
        ids.append(sid)
        out[f"{step['file'].split('/')[0]}/{sid}-{B.slug(title)}.md"] = "\n".join([
            "---", f"step: {sid}", f"title: {json.dumps(title, ensure_ascii=False)}", f"tier: {step['tier']}", "needs: []",
            "condition: null", f"paths: {json.dumps(step['paths'], ensure_ascii=False)}", "acceptance: []", "---", "",
            f"# {sid} {title}", "", f"**Why:** found at the UAT of [{m['id']}](../{m['file']}), tag `{tag}`, in what step "
            f"{origin} built.", "", "## Done when", "", f"- [ ] This is fixed: {text}", "", "## What", "", "TBD", "",
            "## Notes", "", "TBD", ""])
    _, top, body = files[m["file"]].split("---\n", 2)
    line = f"fixes: [{', '.join([*m['fixes'], *ids])}]\n"
    new, found = re.subn(r"^fixes:[^\n]*\n(?:[ \t]*- [^\n]*\n)*", lambda _: line, top, count=1, flags=re.M)
    out[m["file"]] = f"---\n{new if found else top + line}---\n{body}"
    errors = P.load({**files, **out})["errors"]
    if errors:
        raise FinishError("the drafted fix steps are not a good backlog:\n  " + "\n  ".join(errors))
    return out


def push(clone, branch, files, message, options=()):
    """One commit on top of origin/main as a new branch on GitHub, without touching any folder of the clone. `options`
    are git's `-c` settings by which the commit and the push are the factory app's."""
    def git(*args, data=None, env=None):
        r = subprocess.run(["git", "-C", clone, *options, *args], input=data, capture_output=True, env=env, timeout=120)
        if r.returncode:
            raise OSError(r.stderr.decode("utf-8", "replace").strip()[-200:])
        return r.stdout.decode("utf-8").strip()
    with tempfile.TemporaryDirectory() as tmp:
        env = {**os.environ, "GIT_INDEX_FILE": os.path.join(tmp, "index")}
        git("read-tree", "origin/main", env=env)
        for path, text in files.items():
            blob = git("hash-object", "-w", "--stdin", data=text.encode("utf-8"))
            git("update-index", "--add", "--cacheinfo", f"100644,{blob},{path}", env=env)
        tree = git("write-tree", env=env)
    commit = git("commit-tree", tree, "-p", "origin/main", "-m", message)
    git("push", "-q", "origin", f"{commit}:refs/heads/{branch}")


def _draft_fixes(plan, wave, clone, m, fixes, number, gh):
    """The address of the draft pull request with the fix steps, also one left by a rejection that failed half way."""
    repo, tag = wave["repo"], tag_name(m["id"], number)
    branch, title = f"spec-{tag}-fixes", f"docs({m['id']}): fix steps after the UAT"
    there = [p["url"] for p in gh.pulls(repo) if p["branch"] == branch and not p["merged"]]
    if there:
        return there[0]
    if branch not in B.branches(clone)[1]:
        new = fix_files(plan, m, fixes, tag, P.read_ref(clone, "origin/main", wave["folder"]))
        push(clone, branch, {f"{wave['folder']}/{p}": t for p, t in new.items()}, title,
             getattr(gh, "git_options", ()))
    return gh.create_draft(repo, branch, title, "\n".join([
        f"The fix steps of {m['id']} after its UAT was rejected:", "", *(f"- {text} (built in {sid})" for sid, text in fixes),
        "", "Before it is ready for review, the wave lead gives each step its acceptance test, its exact paths and its "
        "What. A person approves it; the steps can start when it has merged.", ""]))


def reject(plan, state, wave, workspace, mid, fixes, conf, gh, dry=False):
    """Drafts one fix step for each defect, closes the round as rejected, and logs which pull requests let it through."""
    repo, clone = wave["repo"], os.path.join(workspace, wave["repo"])
    m, issue, number = _current(plan, state, repo, mid, gh)
    fixes = [(sid, " ".join(text.split())) for sid, text in fixes]
    if not fixes or not all(text for _, text in fixes):
        raise FinishError("a rejection needs at least one --fix <step> \"<what is wrong>\"")
    for sid, _ in fixes:
        if sid not in m["steps"] + m["fixes"]:
            raise FinishError(f"{sid} is no step of {mid}: name the step that built what is wrong")
    if dry:
        new = fix_files(plan, m, fixes, tag_name(mid, number), P.read_ref(clone, "origin/main", wave["folder"]))
        return [line for path, text in new.items() for line in (f"would write {wave['folder']}/{path}:", "", text)]
    try:
        url = _draft_fixes(plan, wave, clone, m, fixes, number, gh)
    except (OSError, subprocess.TimeoutExpired, G.GitHubError) as e:
        raise FinishError(f"{e}\n{mid} is still in UAT: run the same command again") from e
    answer = "\n".join([(issue["body"] or "").rstrip(), "", "## Rejected", "",
                        *(f"- {text} (built in {sid})" for sid, text in fixes), "", f"Fix steps: {url}", ""])
    try:
        gh.close_issue(repo, issue["number"], answer, ("uat", "uat-rejected"))
    except G.GitHubError as e:
        raise FinishError(f"{e}\nThe fix steps are drafted in {url}. If #{issue['number']} is still open, run the same "
                          "command again") from e
    out = [f"{mid} is rejected (#{issue['number']}); its fix steps: {url}",
           "The wave lead completes them and marks the pull request as ready; a person approves it"]
    try:
        L.write(workspace, conf, "uat-rejected", repo, cause=f"{tag_name(mid, number)}: " + "; ".join(t for _, t in fixes))
        for sid, text in fixes:
            passed = ", ".join(f"#{p['number']}" for p in gh.pulls(repo) if p["merged"] and G.step_of(p)[0] == sid)
            if passed:  # a step from before the adoption had no verifier
                L.write(workspace, conf, "escape", repo, sid, f"{passed} passed the verifier: {text}")
    except OSError as e:
        out.append(f"not in the factory log: {e}")
    return out
