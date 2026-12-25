# Generated from `tl-product-ideas` (.factory/run_lib.py), do not edit here.
"""What holds a wave or one item back while the factory runs: the stop flag, the budget, a used-up subscription window and
the circuit breaker (docs/v3/running-the-factory.md, section 3)."""
import os
import re

import budget_lib as U
import log_lib as L
import state_lib as S


def key(unit):
    """A unit as the log names it, which is also how the branch of an item is named."""
    return unit["step"] + (f"-{unit['item']}" if unit["item"] else "")


def _millions(n):
    return f"{n / 1e6:.1f}M"


# ---------------------------------------------------------------- what keeps new work from starting
def budget(ws, conf, used):
    """(whether the day's budget is used, one line about it). `used` is budget_lib.today()."""
    if used is not None:
        cap = conf["budget"]["tokens_per_day"]
        return used["tokens"] >= cap, f"{_millions(used['tokens'])} of {_millions(cap)} tokens used today"
    cap, day = conf["budget"]["steps_per_day"], L.now().astimezone().date()
    n = len({(e["repository"], e["step"]) for e in L.read(ws, conf)
             if e["event"] == "start" and e["time"].astimezone().date() == day})
    why = "the transcripts cannot be read" if U.profile() else "CLAUDE_CONFIG_DIR is not set"
    return n >= cap, f"{n} of {cap} steps started today (tokens are not counted: {why})"


def hold(ws, conf, wave, used, flag=True):
    """Why this wave may not start anything new now, or None. What runs always goes on. Without `flag` the stop flag does
    not count: a start takes it away."""
    if flag and L.stopped(ws, conf, wave):
        return f"a person stopped it; `start {wave}` goes on"
    if used and used["limited"]:
        return f"the subscription's window is used up until {used['limited']['until']:%Y-%m-%d %H:%M}"
    full, line = budget(ws, conf, used)
    return f"the day's budget is used: {line}" if full else None


def log_start(ws, conf, repo, step, item=None):
    """One line for every step or item that a builder starts; continuing it is not a new start."""
    name = step + (f"-{item}" if item else "")
    if not any((e["event"], e["repository"], e["step"]) == ("start", repo, name) for e in L.read(ws, conf)):
        L.write(ws, conf, "start", repo, name)


def log_limits(ws, conf, used):
    """One line in the log for every pause of today that is not there yet."""
    if not used or not used["hits"]:
        return
    seen = {(e["repository"], e["step"], e["cause"], e["time"].astimezone().date()) for e in L.read(ws, conf)
            if e["event"] == "rate-limit"}
    repos = sorted({w["repo"] for w in conf["waves"]}, key=len, reverse=True)
    base = os.path.normcase(os.path.normpath(ws)) + os.sep
    for h in used["hits"]:
        cwd = os.path.normpath(h["cwd"])
        if not os.path.normcase(cwd).startswith(base):
            continue
        name = cwd[len(base):].split(os.sep)[0]
        repo = next((r for r in repos if name == r or name.startswith(r + "-")), None)
        if not repo:
            continue  # not work of the factory
        step = re.match(r"-(\d+\.\d+\.\d+)(?=-|$)", name[len(repo):])
        cause = f"until {h['until']:%Y-%m-%d %H:%M}" if h["until"] else "until an unknown time"
        row = (repo, step[1] if step else None, cause, h["time"].astimezone().date())
        if row not in seen:
            seen.add(row)
            L.write(ws, conf, "rate-limit", repo, row[1], cause, time=h["time"])


# ---------------------------------------------------------------- the circuit breaker
def failures(unit, issues, repo, gh, ignore):
    """Every failure of the unit's open pull requests since a person last closed a `blocked` issue of it."""
    since = max((i["closedAt"] for i in issues if not i["open"] and S.stops(i, unit)), default="")
    found = [f for p in unit["pulls"] if not p["merged"] for f in gh.failures(repo, p["number"], tuple(ignore))]
    return [f for f in found if f["time"] > since]


def trip(ws, conf, repo, unit, cause, gh):
    """Stops one unit: a `blocked` issue, which holds it until a person closes it, and a line in the log."""
    body = "\n".join([f"Step: {unit['step']}", *([f"Item: {unit['item']}"] if unit["item"] else []), "",
                      f"**Stopped because:** {cause}", "",
                      "Nothing continues this item while this issue is open. Close it to let the item go on; its failures "
                      "are then counted from zero.",
                      *[f"\nPull request: {p['url']}" for p in unit["pulls"] if not p["merged"]], ""])
    url = gh.open_issue(repo, f"Stopped: {S.label(unit)} {unit['title']}", body, ("needs-human", "blocked"))
    try:
        L.write(ws, conf, "breaker", repo, key(unit), cause)
    except OSError as e:  # the item is stopped; only the log is not written
        return f"{url} (not in the factory log: {e})"
    return url


def breaker(ws, conf, repo, state, gh, dry=False):
    """Trips every running unit that has failed too often. Returns the lines to print."""
    out, rule, issues = [], conf["breaker"], gh.issues(repo, "blocked")
    for unit in (u for u in state["units"] if u["state"] in (S.WORK, S.REVIEW)):
        if unit["stopped"]:
            out.append(f"  {S.label(unit)}: stopped already, #{unit['stopped']}")
            continue
        found = failures(unit, issues, repo, gh, rule["ignore_checks"])
        line = f"  {S.label(unit)}: {len(found)} of {rule['failures']} failures"
        if len(found) >= rule["failures"]:
            cause = f"{len(found)} failures, the last: " + "; ".join(f["what"] for f in found[-rule["failures"]:])
            line += ", would stop" if dry else f", stopped: {trip(ws, conf, repo, unit, cause, gh)}"
        out.append(line)
    return out or ["  nothing runs"]
