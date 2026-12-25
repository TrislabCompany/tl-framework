# Generated from `tl-product-ideas` (.factory/start_lib.py), do not edit here.
"""The start of the factory (docs/v3/running-the-factory.md, section 1): clean up, show what waits for a person, the ready
work and the capacity, and open a terminal with the lead of each chosen wave."""
import os
import shutil
import subprocess

import budget_lib as U
import inbox_lib as I
import log_lib as L
import run_lib as R
import slot_lib
import state_lib as S
import waves_lib as W

ROLE = os.path.join(".claude", "agents", "wave-lead.md")


def cleanup_lines(lines):
    """The lines of v2's `worktrees` without what is simply kept, and without a repository that has nothing else."""
    out = []
    for line in (ln for ln in lines if " kept (" not in ln):
        head = line.startswith("  ") and not line.startswith("    ") and len(line.split()) == 1
        if out and out[-1][0] and (head or not line.startswith("    ")):
            out.pop()  # a repository without a line below it
        out.append((head, line))
    if out and out[-1][0]:
        out.pop()
    return [line for _, line in out] or ["  nothing to do"]


def why_not(ws, wave, state, held):
    """Why no lead is started for a wave, or None. Running work can go on when nothing new may start."""
    if state is None:
        return "it has no backlog in the v3 layout yet"
    if state["error"]:
        return state["error"]
    if not any(u["state"] in (S.WORK, S.REVIEW) and not u["stopped"] for u in state["units"]):
        if held:
            return held
        if not S.startable(state):
            return "nothing is ready and nothing runs"
    if not os.path.exists(os.path.join(ws, wave["repo"], ROLE)):
        return f"{wave['repo']} has no {ROLE.replace(os.sep, '/')} yet"
    return None


def capacity(ws, conf, used, free):
    """What this computer and the subscription can still take today."""
    left = f"used up until {used['limited']['until']:%Y-%m-%d %H:%M}" if used and used["limited"] else \
        "what is left of the 5-hour and weekly windows cannot be read here; `/usage` in Claude Code shows it"
    return [f" heavy runs: {free} of {conf['slots']} slots free", f" budget: {R.budget(ws, conf, used)[1]}",
            f" subscription: {left}"]


def open_lead(ws, wave):
    """Opens a terminal of its own with the wave's lead, in the Claude profile of this terminal."""
    exe = shutil.which("claude")
    if not exe:
        raise OSError("claude is not installed")
    if not U.profile():
        raise OSError("CLAUDE_CONFIG_DIR is not set: set it to the Claude profile the factory works with")
    if os.name != "nt":
        raise OSError("a terminal is opened only on Windows")
    env = {k: v for k, v in os.environ.items() if k != "CLAUDECODE"}  # the lead is no part of a session that starts it
    subprocess.Popen([exe, "--agent", "wave-lead", f"run wave {wave['name']}"], cwd=os.path.join(ws, wave["repo"]),
                     env=env, creationflags=subprocess.CREATE_NEW_CONSOLE)


def start(conf, ws, gh, named, clean, dry=False, opens=open_lead, say=print):
    """Returns whether something failed. A dry run removes, changes and opens nothing. `clean` is the cleanup."""
    chosen = [W.waves(conf, conf["headquarters"], n)[0] for n in dict.fromkeys(named)]
    say("\n".join(["cleanup" + (" (dry run: nothing is removed)" if dry else ""), *cleanup_lines(clean(not dry)), ""]))
    used, freed = U.today(), {w["name"] for w in chosen if L.stopped(ws, conf, w["name"])}
    if not dry:
        R.log_limits(ws, conf, used)
        for name in sorted(freed):
            L.go(ws, conf, name)
            say(f"{name}: its stop flag is taken away")
    lines, failed = I.inbox(conf, gh)
    say("\n".join([*lines, "", "work"]))
    cannot, empty = {}, []
    for wave in W.waves(conf, conf["headquarters"]):
        name, (_, state) = wave["name"], W.read(wave, ws, gh)
        held = R.hold(ws, conf, name, used, flag=name not in freed)
        cannot[name] = why_not(ws, wave, state, held)
        if state is None:
            empty.append(name)
            continue
        failed = failed or bool(state["error"]) or any(u["state"] == S.UNKNOWN for u in state["units"])
        say("\n".join(S.next_lines(name, state, held)))
    if empty:
        say(f"no backlog in the v3 layout yet: {', '.join(empty)}")
    free = conf["slots"] - len(slot_lib.held(ws, conf["slots"]))
    say("\n".join(["", "capacity", *capacity(ws, conf, used, free), ""]))
    if not chosen:
        can = [n for n, why in cannot.items() if not why][:max(free, 1)]
        say(f"proposal: start {' '.join(can)}" if can else "proposal: no wave can start now")
    for wave in chosen:
        why = cannot[wave["name"]]
        if not why and not dry:
            try:
                opens(ws, wave)
            except OSError as e:
                why = str(e)
        failed = failed or bool(why)
        say(f"{wave['name']}: " + (f"not started: {why}" if why else
                                   "would start" if dry else "its lead starts in a new terminal"))
    return failed
