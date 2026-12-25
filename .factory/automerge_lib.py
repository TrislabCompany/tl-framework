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

VERIFIER_APP = "trislab-verifier[bot]"
CI_OK = G.GREEN
PASSES = {"behind": 0, "ci": [("-", "SUCCESS")], "main_green": True, "touched": [], "person": [],
          "statuses": [("verifier", "success", VERIFIER_APP)]}


def reasons(pull, conf, switch, facts):
    """Why a pull request is not merged; [] when it may be. `facts` come from `gather`."""
    why = []
    if (switch or "").strip().lower() != "on":
        why.append("FACTORY_AUTO_MERGE is not on")  # a capital, a space or any other value is off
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
    if not any(c == "verifier" and s == "success" and who == VERIFIER_APP for c, s, who in facts["statuses"]):
        why.append(f"no green `verifier` status posted by {VERIFIER_APP}")
    if facts["touched"]:
        why.append("it touches a path that a person owns: " + ", ".join(facts["touched"][:3]))
    if facts["person"]:
        why.append("a person decides: " + "; ".join(facts["person"][:3]))
    return why


def gather(repo, pull, conf, gh, trusted, entries, run=subprocess.run):
    """The facts about one pull request. `trusted` is the checkout of main whose .factory runs `check` on the pull
    request's tree, which is checked out beside it as data."""
    head = pull["head"]
    ci = [(n, a) for n, a in gh.checks(repo, head) if n not in conf["breaker"]["ignore_checks"]]
    main = [(n, a) for n, a in gh.checks(repo, gh.head(repo)) if n not in conf["breaker"]["ignore_checks"]]
    facts = {"behind": gh.behind(repo, head), "ci": ci, "main_green": all(a in CI_OK for _, a in main),
             "statuses": gh.statuses(repo, head),
             "touched": [f for f, _ in gates_lib.owned(entries, gh.pull_files(repo, pull["number"]))], "person": []}
    if facts["touched"]:
        return facts  # it waits anyway
    folder = tempfile.mkdtemp(prefix="auto-merge-")
    try:
        url = f"https://github.com/{G.ORG}/{repo}.git"
        for cmd in (["git", "clone", "-q", url, folder], ["git", "-C", folder, "fetch", "-q", "origin", f"pull/{pull['number']}/head"],
                    ["git", "-C", folder, "checkout", "-q", head]):
            run(cmd, check=True, capture_output=True, timeout=300)
        shutil.rmtree(os.path.join(folder, ".factory"), ignore_errors=True)  # main's checker, never the pull request's
        shutil.copytree(os.path.join(trusted, ".factory"), os.path.join(folder, ".factory"),
                        ignore=shutil.ignore_patterns("__pycache__", "tests", "log"))
        r = run(["python", os.path.join(folder, ".factory", "factory.py"), "check"], capture_output=True, text=True,
                encoding="utf-8", timeout=600)
        out = r.stdout.splitlines()
        facts["person"] = [x.removeprefix("a person decides: ") for x in out if x.startswith("a person decides: ")]
        if r.returncode:
            facts["person"].append("`factory check` fails: " + " ".join(out[-1:]))
    finally:
        shutil.rmtree(folder, ignore_errors=True)
    return facts


def auto_merge(repo, conf, gh, trusted, entries, gather=gather):
    """(lines, failed): every open pull request is judged, and those with no reason against them are merged."""
    switch, out, failed = gh.variable(repo, "FACTORY_AUTO_MERGE"), [], False
    for p in gh.open_pulls(repo):
        pull = gh.verify_pull(repo, p["number"])
        why = reasons(pull, conf, switch, PASSES)  # the cheap reasons first: no clone for a draft or a switch that is off
        if not why:
            why = reasons(pull, conf, switch, gather(repo, pull, conf, gh, trusted, entries))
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
