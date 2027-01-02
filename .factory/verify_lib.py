# Generated from `tl-product-ideas` (.factory/verify_lib.py), do not edit here.
"""`factory verify <pr>`: the independent check of one pull request (docs/v3/way-of-working.md section 4, ADR-034).

The wave lead runs it, never a builder. It fills a folder outside the pull request's files, runs the `verifier` role in a
session of its own, and only after that session has ended makes the verifier's token and posts the verdict as the
`trislab-verifier` app. The session never holds a token, has no shell and runs no code. After a green verdict the factory
app turns on auto-merge, in a repository where the merge queue merges.

Outside the repositories where a person approves (ADR-038), code first establishes the approved task (lane_lib.py) and
fails the pull request without a session when the task does not let it change what it changes. A green verdict on a task
is there also an approving review, but only where GitHub's rules take it away when a new commit comes.
"""
import contextlib
import json
import os
import re
import shutil
import subprocess
import sys
import tempfile

import automerge_lib as A
import gates_lib
import github_lib as G
import lane_lib
import log_lib as L
import resource_lib as Q
import token_lib as T
import yaml

JSON_BLOCK = re.compile(r"\{.*\}", re.S)
SECRET_ENV = ("GH_TOKEN", "GITHUB_TOKEN", "GH_ENTERPRISE_TOKEN", "ANTHROPIC_API_KEY")
TRIGGERS = ".factory/review-triggers.yaml"
SECURITY = "security-reviewer"  # reads every change of a gate file


class VerifyError(RuntimeError):
    pass


def triggered(triggers, files):
    """([reviewer], high_risk) for the changed files, from the text of review-triggers.yaml."""
    hits, high = [], False
    for t in (yaml.safe_load(triggers) or {}).get("triggers", []):
        if any(gates_lib.pattern(p).match(f) for p in t["paths"] for f in files):
            hits.append(t["reviewer"])
            high = high or bool(t.get("high_risk"))
    return list(dict.fromkeys(hits)), high


def parse(text, head):
    """The verdict in the session's answer, validated: (verdict, findings). Raises VerifyError when it cannot be trusted."""
    m = JSON_BLOCK.search(text or "")
    try:
        v = json.loads(m.group(0)) if m else None
    except ValueError:
        v = None
    if not isinstance(v, dict) or v.get("verdict") not in ("pass", "fail") or not isinstance(v.get("findings"), list):
        raise VerifyError("the verifier gave no verdict in the agreed form")
    if v.get("head") != head:
        raise VerifyError(f"the verifier checked {str(v.get('head'))[:10]}, not the head commit {head[:10]}")
    blocking = [f for f in v["findings"] if isinstance(f, dict) and f.get("severity") == "blocking"]
    if v["verdict"] == "pass" and blocking:
        raise VerifyError("the verdict is pass, but a finding blocks: it counts as fail")
    return v["verdict"], v["findings"]


def describe(pull, verdict, findings):
    """The text of the status, at most 140 characters (GitHub's limit). It names the pull request and its task, which
    `statuses` in github_lib.py reads again."""
    if verdict == "pass":
        return f"verifier: pass, {G.about(pull)}"
    first = next((f for f in findings if f.get("severity") == "blocking"), {})
    return " ".join(f"verifier: fail, {G.about(pull)}: {where(first)} {first.get('problem', '')}".split())[:140]


def where(finding):
    """The file and line of a finding. What code refuses has no line, and may be about the pull request as a whole."""
    return f"{finding.get('file') or 'the pull request'}" + (f":{finding['line']}" if finding.get("line") else "")


def refusal(lane, head):
    """The answer that code gives in place of the session, in the same form."""
    return json.dumps({"verdict": "fail", "head": head, "findings": [
        {"severity": "blocking", "reviewer": "factory", "file": f, "line": None, "problem": why,
         "fix": "leave the file as it is, or have a person approve a task that names it" if f else
                "correct the branch, title or text, or have a person approve the task"} for f, why in lane.refused]})


TASK_NUMBER = re.compile(r"\d+(\.\d+){3}")  # a task of the central plan
CENTRAL_PLAN = "docs/v3/plan"


def step_of(pull):
    """The step or task that a pull request builds, or None."""
    return G.step_of({"number": pull["number"], "branch": pull.get("branch", ""), "title": pull.get("title") or "",
                      "body": pull.get("body") or ""})[0]


def _spec(folder, clone, paths):
    """These paths of the clone's origin/main, into the folder. One that is not there is left out."""
    ref = "origin/main"
    listed = subprocess.run(["git", "-C", clone, "ls-tree", "--name-only", ref, "--", *paths],
                            capture_output=True, text=True, encoding="utf-8", timeout=60)
    if listed.returncode:
        raise VerifyError(f"{ref} cannot be read from {clone}: fetch it first")
    if listed.stdout.splitlines():  # git archive fails as a whole on a path that is not there
        _unpack(folder, clone, ref, listed.stdout.splitlines())


def _unpack(folder, clone, ref, paths):
    archive = subprocess.run(["git", "-C", clone, "archive", "--format=tar", ref, *paths], capture_output=True,
                             timeout=300)
    if archive.returncode:
        raise VerifyError(f"{ref} cannot be read from {clone}: fetch it first")
    subprocess.run(["tar", "-x", "-C", folder], input=archive.stdout, check=True, timeout=300)


def _roles(clone):
    """{name of the file: text} of the roles on a clone's origin/main."""
    def git(*args):
        return subprocess.run(["git", "-C", clone, *args], capture_output=True, text=True, encoding="utf-8",
                              timeout=60).stdout
    return {os.path.basename(n): git("show", f"origin/main:{n}")
            for n in git("ls-tree", "--name-only", "origin/main", ".claude/agents/").split()}


def fill(folder, repo, pull, files, diff, workspace, triggers, ids=None, headquarters=None, lane=None, home=None,
         borrowed=False):
    """The folder that the verifier reads. `head/` and `spec/` come from git, never from the working tree. The plan of a
    task of the central plan is in the headquarters, in whatever repository it is built. `lane` is what code
    established, the approved task or the files that wait for a person; only lane.txt says so. Where the repository has no
    verifier, or has `borrowed` the review triggers of the headquarters, `home`, because it has none, the roles that it
    lacks come from there too."""
    os.makedirs(folder)
    meta = (f"# #{pull['number']}\n\n- head: {pull['head']}\n- author: {pull['author']}\n- title: {pull['title']}\n"
            f"- labels: {', '.join(pull['labels']) or 'none'}\n\n{pull['body'] or ''}\n")
    for name, text in (("pull-request.md", meta), ("diff.patch", diff), ("files.txt", "\n".join(files) + "\n"),
                       ("review-triggers.yaml", triggers), ("ci.json", json.dumps(pull["checks"], indent=1)),
                       *([("lane.txt", lane.text())] if lane else [])):
        with open(os.path.join(folder, name), "w", encoding="utf-8", newline="\n") as f:
            f.write(text)
    if ids is not None:
        with open(os.path.join(folder, "product-ids.txt"), "w", encoding="utf-8", newline="\n") as f:
            f.write("\n".join(ids) + "\n")
    clone = os.path.join(workspace, repo)
    head, spec = os.path.join(folder, "head"), os.path.join(folder, "spec")
    os.makedirs(head)
    os.makedirs(spec)
    _unpack(head, clone, pull["head"], [])
    _spec(spec, clone, ["docs/plan", "tests/acceptance"])
    if headquarters:
        _spec(spec, os.path.join(workspace, headquarters), [CENTRAL_PLAN])
    roles = os.path.join(folder, ".claude", "agents")  # the roles come from main, never from the pull request
    os.makedirs(roles)
    found = _roles(clone)
    if home and (borrowed or "verifier.md" not in found):
        found = {**_roles(os.path.join(workspace, home)), **found}
    for name, text in found.items():
        with open(os.path.join(roles, name), "w", encoding="utf-8", newline="\n") as f:
            f.write(text)


def session(folder, high, run=subprocess.run):
    """Runs the verifier in its own session and returns its answer. The folder is outside the pull request's files, so no
    setting or hook of the pull request loads; no token is in its environment."""
    env = {k: v for k, v in os.environ.items() if k not in SECRET_ENV}
    cmd = ["claude", "-p", "Check the pull request in this folder, as your role says.", "--agent", "verifier",
           "--model", "opus" if high else "sonnet", "--output-format", "json", "--max-turns", "60",
           "--allowedTools", "Read,Grep,Glob,Agent", "--disallowedTools", "Bash,Edit,Write,NotebookEdit,WebFetch,WebSearch"]
    try:
        r = run(cmd, cwd=folder, env=env, capture_output=True, text=True, encoding="utf-8", timeout=3600)
    except (OSError, subprocess.TimeoutExpired) as e:
        error = VerifyError(f"the verifier session did not finish: {type(e).__name__}")
        error.not_started = isinstance(e, OSError)  # no `claude` here: that says nothing about the pull request
        raise error from None
    if r.returncode:
        raise VerifyError("the verifier session failed: " + " ".join((r.stderr or "").split())[-200:])
    try:
        return json.loads(r.stdout)["result"]
    except (ValueError, KeyError, TypeError):
        raise VerifyError("the verifier session gave an answer that cannot be read") from None


def post(repo, pull, verdict, findings, token, request=T._request):
    """The `verifier` status, as the verifier app."""
    state = "success" if verdict == "pass" else "failure"
    request("POST", f"{T.API}/repos/{G.ORG}/{repo}/statuses/{pull['head']}", _headers(token),
            {"state": state, "context": "verifier", "description": describe(pull, verdict, findings)})


def _headers(token):
    return {"Accept": "application/vnd.github+json", "X-GitHub-Api-Version": "2022-11-28",
            "Authorization": f"Bearer {token}"}


def auto_merge(node_id, head, token, request=T._request):
    """Turns auto-merge on for the commit that was judged, and for no later one."""
    _graphql(G.HAND_OVER, {"id": node_id, "head": head}, token, "did not turn on auto-merge", request)


def _graphql(query, variables, token, what, request):
    """Sends one change. `what` says what GitHub did not do when it refuses."""
    got = request("POST", f"{T.API}/graphql", _headers(token), {"query": query, "variables": variables})
    if got.get("errors"):  # GraphQL answers a refusal with 200
        raise T.TokenError(f"GitHub {what}: " + " ".join(str(got["errors"][0].get("message")).split())[:200])


def approve(repo, pull, gh, token, request=T._request):
    """The approving review of a green verdict, on exactly the commit that was judged: whether it stands. A commit that
    comes while it is posted was judged by nobody, so then the review is taken back at once."""
    number, head = pull["number"], pull["head"]
    made = request("POST", f"{T.API}/repos/{G.ORG}/{repo}/pulls/{number}/reviews", _headers(token),
                   {"commit_id": head, "event": "APPROVE", "body": f"`factory verify` passed {head}."})
    try:
        last = gh.verify_pull(repo, number)
        if (last["head"], last["author"]) == (head, pull["author"]):  # the author's name says also that the base is main
            return True
    except G.GitHubError:  # what cannot be read is not taken for unchanged
        pass
    for again in (True, True, False):
        try:
            request("PUT", f"{T.API}/repos/{G.ORG}/{repo}/pulls/{number}/reviews/{made['id']}/dismissals", _headers(token),
                    {"message": "The pull request changed while this was posted: it is judged again.", "event": "DISMISS"})
            return False
        except T.TokenError as e:
            if not again:
                raise VerifyError(f"the approval of {repo}#{number} could not be taken back, and its last commit was not "
                                  f"judged: dismiss it by hand ({e})") from None


def hold_review(repo, pull, conf, gh, rules):
    """Why the approving review of a green verdict is not posted now, or None. Where there is no merge queue, the review
    is what lets GitHub merge, so it waits for the switch and for a green main, as the queue does."""
    why = A.unready(rules)
    if why:
        return why
    return None if A.has_queue(rules) else "; ".join(A.paused(
        pull, gh.variable(conf["headquarters"], "FACTORY_AUTO_MERGE"), A.red_checks(gh, repo, conf))) or None


def approve_later(repo, number, conf, gh, now, find_key, request=T._request):
    """A line when a green verdict of the verifier still lacked its review and now has it, else None. Only `factory tick`
    asks. The task is read again, so a plan or a title that changed since the verdict gets none."""
    if repo in gates_lib.person_approves(conf):
        return None
    pull, rules = gh.verify_pull(repo, number), gh.branch_rules(repo)
    if pull["draft"] or pull["author"] not in conf["auto_merge_authors"] or hold_review(repo, pull, conf, gh, rules) \
            or not A.verified(gh.statuses(repo, pull["head"], G.about(pull))) or A.VERIFIER_APP in gh.approvers(repo, number, pull["head"]):
        return None
    lane = lane_lib.of(gh, conf, repo, pull, gh.pull_files(repo, number))
    if not lane or lane.refused:
        return None
    token, _ = T.mint(T.VERIFIER, repo, conf, find_key, now, internal=True, request=request)
    return f"{repo}#{number}: " + ("approved by the verifier's review, for its green verdict"
                                   if approve(repo, pull, gh, token, request)
                                   else "changed while its review was posted: taken back, it is verified again")


COPIED = ("AGENTS.md", ".mcp.json", ".factory/", ".claude/", ".agents/")  # where `agent-docs` writes


def sweep(repo, pull, files, conf, workspace, run=subprocess.run):
    """The commit of the headquarters' main whose copies are all that the pull request changes, or None. `agent-docs` of that
    main writes the copies anew on the commit that the branch started from, and the whole tree must then be the pull
    request's, to the byte. Nothing of the pull request runs. Its source was judged when it merged in the headquarters."""
    home = conf["headquarters"]
    if repo == home or not files or not all(f.startswith(COPIED) for f in files):
        return None

    def git(folder, *args):
        r = run(["git", "-C", folder, *args], capture_output=True, text=True, encoding="utf-8", timeout=300)
        if r.returncode:
            raise VerifyError(f"git {args[0]} in {os.path.basename(folder)}: " + " ".join(r.stderr.split())[-200:])
        return r.stdout.strip()
    clone, source = os.path.join(workspace, repo), os.path.join(workspace, home)
    git(clone, "fetch", "-q", "origin", "+refs/heads/main:refs/remotes/origin/main", f"refs/pull/{pull['number']}/head")
    git(source, "fetch", "-q", "origin", "+refs/heads/main:refs/remotes/origin/main")
    made = git(source, "rev-parse", "origin/main")
    base = git(clone, "merge-base", "origin/main", pull["head"])
    # worktrees next to the clones: `agent-docs` reads the kits of the other repositories there
    there = [(source, os.path.join(workspace, f".sweep-{os.getpid()}-source"), made),
             (clone, os.path.join(workspace, f".sweep-{os.getpid()}-copy"), base)]
    try:
        for owner, folder, commit in there:
            git(owner, "worktree", "add", "-q", "--detach", folder, commit)
        run([sys.executable, os.path.join(there[0][1], "scripts", "product.py"), "agent-docs", "--write", there[1][1]],
            cwd=there[0][1], capture_output=True, text=True, encoding="utf-8", timeout=600)  # the trees say how it went
        git(there[1][1], "add", "-A")
        return made if git(there[1][1], "write-tree") == git(clone, "rev-parse", pull["head"] + "^{tree}") else None
    finally:
        for owner, folder, _ in there:
            run(["git", "-C", owner, "worktree", "remove", "--force", folder], capture_output=True, timeout=120)


def verify(repo, number, conf, gh, workspace, now, find_key, session_run=session, request=T._request, work=tempfile.mkdtemp,
           held=None, swept=sweep):
    """Checks one pull request. Returns (lines, ok). `held(repo, pull)` says why a release window holds its merge. One that
    only holds generated copies needs no session: `swept` compares it with its source. Outside `person_approves`, one of a
    task that does not let it change what it changes fails without a session too."""
    pull = gh.verify_pull(repo, number)
    if pull["draft"]:
        return [f"#{number} is a draft: the builder is not done"], False
    if pull["author"] not in conf["auto_merge_authors"]:
        return [f"#{number} was opened by {pull['author']}, not by the factory: a person reviews it"], False
    files, home = gh.pull_files(repo, number), conf["headquarters"]
    person = repo in gates_lib.person_approves(conf)
    lane = None if person else lane_lib.of(gh, conf, repo, pull, files)
    reviewers, made, ran = [], None, False
    if lane and lane.refused:
        answer = refusal(lane, pull["head"])
    elif not lane and (made := swept(repo, pull, files, conf, workspace)):
        answer = json.dumps({"verdict": "pass", "head": pull["head"], "findings": []})
    else:
        diff = gh.pull_diff(repo, number)
        pull["labels"] = lane_lib.labels(pull, files)
        pull["checks"] = {"checks": gh.checks(repo, pull["head"]),
                          "acceptance_output": gh.acceptance_output(repo, pull["head"], conf["acceptance_check"])}
        own = gh.file(repo, TRIGGERS)
        triggers = own or gh.file(home, TRIGGERS) or "triggers: []\n"
        reviewers, high = triggered(triggers, files)
        told = lane  # what lane.txt says
        if person:
            owned = gates_lib.owned(*_gates(gh, repo), files)
            gates = [f for f, e in owned if e.get("kind") == "gate"]
            waits = files if repo in conf["person_merges"] else [f for f, _ in owned]
            told = lane_lib.Person(waits) if waits else None
        else:
            gates = lane.gates if lane else lane_lib.gates_of(gh, repo, files)
        if gates:
            reviewers, high = list(dict.fromkeys([*reviewers, SECURITY])), True
        ids = gh.product_ids() if repo in conf.get("starters", []) else None
        folder = work(prefix="verify-")
        shutil.rmtree(folder)
        try:
            central = TASK_NUMBER.fullmatch(step_of(pull) or "")
            fill(folder, repo, pull, files, diff, workspace, triggers, ids, home if central else None, told, home, not own)
            answer = session_run(folder, high)
            ran = True
        finally:
            shutil.rmtree(folder, ignore_errors=True)
    with spent() if ran else contextlib.nullcontext():
        verdict, findings = parse(answer, pull["head"])
        latest = gh.verify_pull(repo, number)
        if latest["head"] != pull["head"]:
            return [f"#{number} has a new head commit since the check: nothing is posted, run verify again"], False
        if (latest["author"], G.about(latest)) != (pull["author"], G.about(pull)) \
                or lane and lane_lib.names(latest) != lane_lib.names(pull):
            return [f"#{number} has another base, title or text since the check: nothing is posted, run verify again"], False
        token, _ = T.mint(T.VERIFIER, repo, conf, find_key, now, internal=True, request=request)
        post(repo, pull, verdict, findings, token, request)
        note(workspace, conf, repo, pull, verdict)
        keep(workspace, repo, pull, verdict, findings)
        out = [f"#{number}: {verdict} on {pull['head'][:10]}"
               + (f", reviewers: {', '.join(reviewers)}" if reviewers else "")
               + (f", a generated sweep: exactly the copies that {conf['headquarters']} makes at {made[:10]}" if made else "")]
        out += [f"  {f.get('severity')}: {where(f)} {f.get('problem')}" for f in findings]
        if verdict == "pass":
            out += _after_pass(repo, pull, latest, files, lane, person, conf, gh, now, find_key, token, request, held)
        elif not person:
            out += _after_fail(repo, latest, conf, gh, now, find_key, request)
    return out, verdict == "pass"


def _after_fail(repo, pull, conf, gh, now, find_key, request):
    """An earlier green verdict on the same commit may have handed the pull request over, and a queue that runs asks nobody
    again: it is taken back at once, because the next tick can come after the merge. Returns the lines that say so."""
    name = f"#{pull['number']}"
    try:
        if not pull.get("auto") and not gh.queued(repo, pull["number"]):
            return []
        token, _ = T.mint(T.FACTORY, repo, conf, find_key, now, request=request)
        G.take_back(pull, lambda: gh.queued(repo, pull["number"]), lambda mutation: _graphql(
            mutation, {"id": pull["id"]}, token, "did not take it back from the merge queue", request))
    except (G.GitHubError, T.TokenError) as e:  # the verdict stands, and the next tick tries again
        return [f"{name} may still merge: take it out of the merge queue by hand ({e})"]
    return [f"{name} was handed over by an earlier verdict: it is taken back from the merge queue"]


def _after_pass(repo, pull, latest, files, lane, person, conf, gh, now, find_key, token, request, held):
    """What follows a green verdict that is posted: the lines that say so."""
    if repo in conf["person_merges"] or repo == conf["headquarters"]:
        return ["a person merges here, or the repository's own auto-merge does; nothing is turned on"]
    if person and gates_lib.owned(*_gates(gh, repo), files):
        return ["it touches a path that a person owns: it waits for that person's approval"]
    out, rules = [], gh.branch_rules(repo)
    if lane:
        why = hold_review(repo, latest, conf, gh, rules)
        if why:
            out.append(f"no approving review yet: {why}")
        else:
            try:
                if not approve(repo, pull, gh, token, request):
                    return ["it changed while its review was posted: the review is taken back, run verify again"]
                out.append(f"approved for task {lane.task}")
            except T.TokenError as e:  # the verdict stands, and the next tick posts the review without a session
                out.append(f"the approving review could not be posted: {e}")
    elif not person:
        out.append("it belongs to no task, so it gets no approving review: where the rules ask for one, a person gives it")
    if not A.has_queue(rules):  # GitHub's auto-merge would ask neither the switch nor a green main there
        out.append("there is no merge queue here: " + ("`factory tick` merges it" if lane else "a person merges it"))
    elif held and held(repo, pull):
        out.append(f"auto-merge is not turned on: {held(repo, pull)}")
    else:
        factory, _ = T.mint(T.FACTORY, repo, conf, find_key, now, request=request,
                            workflows=any(f.startswith(G.WORKFLOWS) for f in files))
        label = [x for x in pull["labels"] if x in lane_lib.LABELS]
        try:
            auto_merge(pull["id"], pull["head"], factory, request)
            out.append("auto-merge is on" + (f" (lane {label[0]})" if label else ""))
        except T.TokenError as e:
            out.append(str(e))
    return out


@contextlib.contextmanager
def spent():
    """Marks what fails once the verifier's session has run: it was paid for, so the attempt counts, whatever failed."""
    try:
        yield
    except Exception as e:
        e.after_session = True
        raise


def note(workspace, conf, repo, pull, verdict):
    """The verdict in the factory log. It is posted on GitHub already, so a log that cannot be written stops nothing."""
    step = step_of(pull)
    try:
        L.write(workspace, conf, "verdict", repo, step, f"#{pull['number']}: {verdict}")
    except (OSError, KeyError):
        pass


def keep(workspace, repo, pull, verdict, findings):
    """Keeps the findings of a red verdict on this computer, for the TASK.md of whoever repairs them (builder_lib). GitHub
    gets only the first 140 characters: a finding can quote the private plan, and the pull request can be public."""
    name = f"{repo}-{pull['number']}"
    with contextlib.suppress(OSError):
        if verdict == "pass":
            Q.forget_remembered(workspace, "verdict", name)
        else:
            Q.remember(workspace, "verdict", name, {"head": pull["head"], "findings": findings})


def _gates(gh, repo):
    text = gh.file(repo, ".factory/gates.yaml")
    return (gates_lib.load(text)[1] if text else [],)
