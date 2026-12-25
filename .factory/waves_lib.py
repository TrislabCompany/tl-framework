# Generated from `tl-product-ideas` (.factory/waves_lib.py), do not edit here.
"""Which waves a command sees, and their plans as merged on origin/main of the local clones."""
import os
import re
import subprocess

import yaml

import plan_lib as P
import state_lib as S

PLAN = "docs/plan"


def git(folder, *args):
    r = subprocess.run(["git", "-C", folder, *args], capture_output=True, text=True, encoding="utf-8", timeout=120)
    if r.returncode:
        raise OSError((r.stderr.strip() or f"git {args[0]} failed").splitlines()[-1][:200])
    return r.stdout.strip()


def here(folder):
    """(the repository's name, the workspace folder that holds the clones), also from a worktree."""
    url = git(folder, "remote", "get-url", "origin")
    common = git(folder, "rev-parse", "--path-format=absolute", "--git-common-dir")
    return re.split(r"[/:]", url.rstrip("/"))[-1].removesuffix(".git"), os.path.dirname(os.path.dirname(common))


def settings(folder):
    with open(os.path.join(folder, "factory.yaml"), encoding="utf-8") as f:
        return yaml.safe_load(f)


def waves(conf, repo, name=None):
    """The waves that a command in this repository sees: all of them in the headquarters, else only its own."""
    every = [{"folder": PLAN, **w} for w in conf["waves"]]
    if repo != conf["headquarters"]:
        every = [w for w in every if w["repo"] == repo] or [{"name": repo, "repo": repo, "folder": PLAN}]
    chosen = [w for w in every if name in (None, w["name"])]
    if not chosen:
        raise ValueError(f"no wave {name} here; there are: {', '.join(w['name'] for w in every)}")
    return chosen


def read(wave, workspace, gh):
    """(plan, state) of one wave. (None, None) when it has no backlog in this layout yet."""
    clone = os.path.join(workspace, wave["repo"])
    try:
        git(clone, "fetch", "-q", "origin", "main")
        files = P.read_ref(clone, "origin/main", wave["folder"])
    except (OSError, subprocess.TimeoutExpired) as e:
        return None, {"error": f"{clone} cannot be read: {e}", "units": []}
    if not files:
        return None, None
    plan = P.load(files)
    if plan["errors"]:
        return plan, {"error": "the backlog has errors:\n  " + "\n  ".join(plan["errors"]), "units": []}
    hold = None if wave["folder"] == PLAN else "the product has no repository yet (onboard-product)"
    return plan, S.read(plan, wave["repo"], gh, hold, wave.get("uat") != "none")
