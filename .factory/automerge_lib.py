# Generated from `tl-product-ideas` (.factory/automerge_lib.py), do not edit here.
"""The private headquarters' own auto-merge (docs/v3/quality-gates.md section 4).

The organisation's free plan has no rulesets, code owners or merge queue in a private repository, so this decides, and
`.github/workflows/auto-merge.yml` runs it from `main`'s copy. It merges a pull request only when nothing speaks against it:
every reason is a line, and one line is enough to leave it for a person.
"""
import os
import shutil
import subprocess
import tempfile

import gates_lib
import github_lib as G
import lane_lib

RECORDS_BRANCH = "records-"
VERIFIER_APP = "trislab-verifier[bot]"
CI_OK = G.GREEN
# The repository is private, so git asks gh for its login. Given before the subcommand, it is never written to the clone.
GH_LOGIN = ["-c", "credential.helper=", "-c", "credential.helper=!gh auth git-credential"]
PASSES = {"behind": 0, "ci": [("-", "SUCCESS")], "main_green": True, "touched": [], "person": [], "check": [],
          "statuses": [("verifier", "success", VERIFIER_APP)]}


def reasons(pull, conf, switch, facts):
    """Why a pull request is not merged; [] when it may be. `facts` come from `gather`."""
    why = []
    if not on(switch):
        why.append("FACTORY_AUTO_MERGE is not on")
    if pull["draft"]:
        why.append("it is a draft")
    if pull["author"] not in conf["auto_merge_authors"]:
        why.append(f"opened by {pull['author']}, not by the factory")
    if facts["behind"]:
        why.append(f"it is {facts['behind']} commits behind main")
    if not facts["ci"] or any(a not in CI_OK for _, a in facts["ci"]):
        why.append("CI is not green on its head" + (" (no check has run)" if not facts["ci"] else ""))
    if not facts["main_green"]:
        why.append("main is not green")
    records = "records" in facts  # `factory records` writes these: the plan's check judges them, not a verifier
    # what a person owns is theirs to judge: an owner's approval of this commit stands for the verdict too, also for
    # a red or a missing one
    approved = bool(facts["touched"] or facts["person"]) and bool(facts.get("approved"))
    if records:
        why += facts["records"]
    elif not approved and not verified(facts["statuses"]):
        why.append(f"no green `verifier` status posted by {VERIFIER_APP}")
    if facts["touched"] and not approved:
        why.append("it touches a path that a person owns, and no owner has approved its last commit: "
                   + ", ".join(facts["touched"][:3]))
    if facts["person"] and not approved:
        why.append("a person decides: " + "; ".join(facts["person"][:3]))
    return why + facts["check"]


def verified(statuses):
    """Whether the verifier itself posted a green verdict. `statuses` were read for one pull request (GitHub.statuses)."""
    return any(c == "verifier" and s == "success" and who == VERIFIER_APP for c, s, who in statuses)


def has_queue(rules):
    """Whether these rules of main (GitHub.branch_rules) have a merge queue."""
    return any(r["type"] == "merge_queue" for r in rules)


def unready(rules):
    """Why an approving review must not be posted under these rules of main, or None. Without them an approval would stay
    after a new commit, and that commit would merge unseen."""
    asked = [r.get("parameters") or {} for r in rules if r["type"] == "pull_request"]
    if not any((p.get("required_approving_review_count") or 0) >= 1 for p in asked):
        return "the rules of main ask for no approval"
    if not any((p.get("required_approving_review_count") or 0) >= 1 and p.get("dismiss_stale_reviews_on_push") is True
               for p in asked):
        return "the rules of main keep an approval after a new commit"
    return None


def on(switch):
    """Capitals and spaces do not matter; any other value is off."""
    return (switch or "").strip().lower() == "on"


def paused(pull, switch, main_red):
    """Why nothing merges now, whatever the pull request holds. A repair of main passes a red main."""
    return ([] if on(switch) else ["FACTORY_AUTO_MERGE is not on"]) + (
        ["main is red: " + ", ".join(main_red[:3])] if main_red and "fix-main" not in pull["labels"] else [])


def merge_reasons(repo, pull, conf, switch, facts):
    """Why `factory merge` does not hand a pull request over, and `tick` does not merge it; [] when it may. `facts`: ci
    [(check, answer)], main_red [check], statuses, touched [path] that a person owns where a person approves, window (text
    or None), refused [text] of its lane, proof (the check that proves the work), and approved: whether the verifier's
    review is on its last commit, or None where a merge queue asks GitHub's rules itself."""
    why = paused(pull, switch, facts["main_red"])
    if repo in conf["person_merges"]:
        why.append(f"a person merges everything in {repo}")
    if repo == conf["headquarters"]:
        why.append(f"{repo} has no merge queue: its auto-merge workflow merges once the verifier "
                   "passes it, or once an owner approves it on GitHub when it touches what a person owns")
    if pull["draft"]:
        why.append("it is a draft")
    if pull["author"] not in conf["auto_merge_authors"]:
        why.append(f"opened by {pull['author']}, not by the factory")
    ci = [(name.split(" / ")[-1], answer) for name, answer in facts["ci"]]  # two workflows may name a check alike
    bad = sorted({n for n, a in ci if a not in CI_OK})
    if bad or not ci:
        why.append("CI is not green on its head: " + (", ".join(bad) if bad else "no check has run"))
    proven = [a for n, a in ci if n == facts["proof"]]
    if not proven or any(a != "SUCCESS" for a in proven):
        why.append(f"the check `{facts['proof']}` has not passed")
    if not verified(facts["statuses"]):
        why.append(f"no green `verifier` status posted by {VERIFIER_APP}")
    if facts["approved"] is False:
        why.append(f"no approving review of its last commit by {VERIFIER_APP}"
                   + (f": {facts['unready']}" if facts["unready"] else ""))
    if pull.get("mergeable") is False:
        why.append("it conflicts with main")
    why += facts["refused"]
    if facts["touched"] and repo in gates_lib.person_approves(conf):
        why.append("it touches a path that a person owns: " + ", ".join(facts["touched"][:3]))
    if facts["window"]:
        why.append(facts["window"])
    return why


def red_checks(gh, repo, conf):
    """The red checks of main's head. A check that still runs is not red."""
    return sorted(n for n, a in gh.checks(repo, gh.head(repo))
                  if a in G.RED and n.split(" / ")[-1] not in conf["breaker"]["ignore_checks"])


def proof_check(gh, repo, conf):
    """The check that proves the work: what factory.yaml names, `ci` in a repository outside the factory (a website, the
    form handler), which the public factory.yaml does not name, or else the acceptance tests."""
    named = (conf.get("proof_checks") or {}).get(repo)
    return named or (conf["acceptance_check"] if gh.folder(repo, ".factory") else "ci")


def hand_over(repo, number, conf, gh, window=None, switch=None, dry=False, merges=False):
    """(line, done): `factory merge`. `window(repo, task)` says why a release window holds the task's merge. Without a
    merge queue only `factory tick` merges (`merges`), and only what the verifier has approved."""
    pull = gh.verify_pull(repo, number)
    if switch is None:
        switch = gh.variable(conf["headquarters"], "FACTORY_AUTO_MERGE")
    files, person = gh.pull_files(repo, number), repo in gates_lib.person_approves(conf)
    text = gh.file(repo, ".factory/gates.yaml") if person else None
    # Read again, and not taken from the verdict: a title or the plan can change without a new commit.
    lane = None if person else lane_lib.of(gh, conf, repo, pull, files)
    never = repo == conf["headquarters"] or repo in conf["person_merges"]  # merge_reasons() refuses them always
    rules = [] if never else gh.branch_rules(repo)
    queue = has_queue(rules)
    task = G.step_of({"number": number, "branch": pull["branch"], "title": pull["title"], "body": pull["body"]})[0]
    facts = {"ci": [(n, a) for n, a in gh.checks(repo, pull["head"])
                    if n.split(" / ")[-1] not in (*conf["breaker"]["ignore_checks"], "verifier")],  # `statuses` has it
             "main_red": red_checks(gh, repo, conf), "statuses": gh.statuses(repo, pull["head"], G.about(pull)),
             "touched": [f for f, _ in gates_lib.owned(gates_lib.load(text)[1], files)] if text else [],
             "refused": [f"{w}: {f}" if f else w for f, w in lane.refused] if lane else [],
             "proof": proof_check(gh, repo, conf), "unready": unready(rules),
             "approved": None if never or queue else
             not unready(rules) and VERIFIER_APP in gh.approvers(repo, number, pull["head"]),
             "window": window(repo, task) if window and task else None}
    why = merge_reasons(repo, pull, conf, switch, facts)
    if why:
        return f"{repo}#{number}: not handed over, " + "; ".join(why), False
    if not queue:
        if dry or not merges:
            return f"{repo}#{number}: `factory tick` merges it: there is no merge queue here", False
        gh.merge_as_app(repo, number, pull["head"])
        return f"{repo}#{number}: merged", True
    if pull.get("auto"):
        return f"{repo}#{number}: it is with the merge queue already", False
    if dry:
        return f"{repo}#{number}: would hand it to the merge queue (dry run)", False
    gh.hand_over(repo, pull["id"], pull["head"], any(f.startswith(G.WORKFLOWS) for f in files))
    return f"{repo}#{number}: handed to the merge queue", True


def _records_facts(folder, repo, pull, gh, run):
    """Why the pull request is not a true records change. main's checker judges the pull request's files as data."""
    import records_lib as R

    def show(ref, path):
        r = run(["git", "-C", folder, "show", f"{ref}:{path}"], capture_output=True, text=True, encoding="utf-8",
                timeout=60)
        return r.stdout if r.returncode == 0 else None
    changes = {p: (show("origin/main", p), show(pull["head"], p)) for p in gh.pull_files(repo, pull["number"])}
    why = R.not_records(changes)
    if why:
        return why
    r = run(["python", os.path.join(folder, ".factory", "factory.py"), "plan", "check", "--base", "origin/main"],
            capture_output=True, text=True, encoding="utf-8", timeout=600)
    if r.returncode:
        return ["`factory plan check --base` fails: " + " ".join((r.stdout + r.stderr).split())[-300:]]
    return []


def gather(repo, pull, conf, gh, trusted, entries, run=subprocess.run):
    """The facts about one pull request. `trusted` is the checkout of main whose .factory runs `check` on the pull
    request's tree, which is checked out beside it as data. One that changes .factory itself, and whose last commit an owner
    approved, is not checked with main's copy: that does not know yet what the change adds. CI ran the new one on it."""
    head = pull["head"]
    # the verdict is no part of CI: `reasons` judges it by who gave it, and an owner's approval may outweigh it
    ci = [(n, a) for n, a in gh.checks(repo, head) if n not in (*conf["breaker"]["ignore_checks"], "verifier")]
    main = [(n, a) for n, a in gh.checks(repo, gh.head(repo)) if n not in conf["breaker"]["ignore_checks"]]
    facts = {"behind": gh.behind(repo, head), "ci": ci, "main_green": all(a in CI_OK for _, a in main),
             "statuses": gh.statuses(repo, head, G.about(pull)),
             "touched": [f for f, _ in gates_lib.owned(entries, gh.pull_files(repo, pull["number"]))], "person": [],
             "check": []}
    records = pull.get("branch", "").startswith(RECORDS_BRANCH)
    facts["approved"] = [] if records else sorted(set(gh.approvers(repo, pull["number"], head)) & set(conf.get("owners") or []))
    if records:
        facts["touched"] = []  # the plan and the evidence are a person's, but for exactly these fields
    elif facts["touched"] and not facts["approved"]:
        return facts  # it waits anyway
    elif facts["approved"] and any(f.startswith(".factory/") for f in facts["touched"]):
        return facts
    folder = tempfile.mkdtemp(prefix="auto-merge-")
    try:
        url = f"https://github.com/{G.ORG}/{repo}.git"
        for cmd in (["git", *GH_LOGIN, "clone", "-q", url, folder],
                    ["git", *GH_LOGIN, "-C", folder, "fetch", "-q", "origin", f"pull/{pull['number']}/head"],
                    ["git", "-C", folder, "checkout", "-q", head]):
            run(cmd, check=True, capture_output=True, timeout=300)
        shutil.rmtree(os.path.join(folder, ".factory"), ignore_errors=True)  # main's checker, never the pull request's
        # a records check compares the tree with main, so there nothing of main's .factory may be left out
        shutil.copytree(os.path.join(trusted, ".factory"), os.path.join(folder, ".factory"),
                        ignore=shutil.ignore_patterns("__pycache__", "log", *([] if records else ["tests"])))
        if records:
            facts["records"] = _records_facts(folder, repo, pull, gh, run)
            return facts
        r = run(["python", os.path.join(folder, ".factory", "factory.py"), "check"], capture_output=True, text=True,
                encoding="utf-8", timeout=600)
        out = r.stdout.splitlines()
        facts["person"] = [x.removeprefix("a person decides: ") for x in out if x.startswith("a person decides: ")]
        if r.returncode:
            facts["check"].append("`factory check` fails: " + " ".join(out[-1:]))  # no approval outweighs this
    finally:
        shutil.rmtree(folder, ignore_errors=True)
    return facts


def auto_merge(repo, conf, gh, trusted, entries, gather=gather):
    """(lines, failed): every open pull request is judged, and those with no reason against them are merged."""
    # A workflow's own token may not read a variable through the API, so the workflow hands the value in.
    switch, out, failed = os.environ.get("FACTORY_AUTO_MERGE"), [], False
    if switch is None:
        switch = gh.variable(repo, "FACTORY_AUTO_MERGE")
    for p in gh.open_pulls(repo):
        try:
            pull = gh.verify_pull(repo, p["number"])
            # the cheap reasons first: no clone for a draft or a switch that is off
            why = reasons(pull, conf, switch, PASSES) or reasons(pull, conf, switch,
                                                                 gather(repo, pull, conf, gh, trusted, entries))
        except (G.GitHubError, subprocess.SubprocessError, OSError) as e:  # one that cannot be read holds no other
            failed, why = True, [f"it could not be checked: {e}"]
        if why:
            out.append(f"#{p['number']}: left, " + "; ".join(why))
            continue
        try:
            gh.merge(repo, p["number"], pull["head"])
        except G.GitHubError as e:
            failed = True
            out.append(f"#{p['number']}: not merged: {e}")
            continue
        try:  # GitHub starts no workflow for a merge that a workflow made, so CI on main is started here
            gh.dispatch(repo, conf.get("ci_workflow", "ci.yml"))
            out.append(f"#{p['number']}: merged, and CI started on main")
        except G.GitHubError as e:
            failed = True
            out.append(f"#{p['number']}: merged, but CI could not be started on main: {e}")
    return out or ["no open pull request"], failed
