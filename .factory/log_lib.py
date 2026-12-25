# Generated from `tl-product-ideas` (.factory/log_lib.py), do not edit here.
"""The factory log and the stop flags: local files in the headquarters clone, which git never sees
(docs/v3/running-the-factory.md, section 3). Every repository on this computer uses the same ones.

Without a headquarters clone there is no flag and no event to read, and writing one is an error.
"""
import datetime as dt
import json
import os

EVENTS = ("start", "stop", "uat-rejected", "breaker", "escape", "rate-limit")


def now():
    return dt.datetime.now(dt.timezone.utc)


def folder(ws, conf, make=False):
    """<headquarters>/.factory/log. It ignores itself, so it never shows up as a change of the clone."""
    clone = os.path.join(ws, conf["headquarters"])
    path = os.path.join(clone, ".factory", "log")
    if make:
        if not os.path.isdir(clone):
            raise OSError(f"there is no clone {clone}, where the factory log and the stop flags are kept")
        if not os.path.exists(os.path.join(path, ".gitignore")):
            os.makedirs(path, exist_ok=True)
            with open(os.path.join(path, ".gitignore"), "w", encoding="utf-8", newline="\n") as f:
                f.write("*\n")
    return path


# ---------------------------------------------------------------- the log
def write(ws, conf, event, repository, step=None, cause=None, tokens=None, time=None):
    if event not in EVENTS:
        raise ValueError(f"event {event}: use one of {', '.join(EVENTS)}")
    line = {"time": (time or now()).isoformat(timespec="seconds"), "repository": repository, "step": step,
            "event": event, "cause": cause, "tokens": tokens}
    with open(os.path.join(folder(ws, conf, make=True), "events.jsonl"), "a", encoding="utf-8", newline="\n") as f:
        f.write(json.dumps(line, ensure_ascii=False) + "\n")


def exists(ws, conf):
    """Whether this computer has a log: no log says nothing, an empty one says that nothing happened."""
    return os.path.exists(os.path.join(folder(ws, conf), "events.jsonl"))


def read(ws, conf):
    """Every event, the oldest first. A damaged line is left out: a half-written one must not stop the factory."""
    out = []
    try:
        with open(os.path.join(folder(ws, conf), "events.jsonl"), encoding="utf-8") as f:
            for line in f:
                try:
                    e = json.loads(line)
                    out.append({**{k: e[k] for k in ("repository", "step", "event", "cause", "tokens")},
                                "time": dt.datetime.fromisoformat(e["time"])})
                except (ValueError, KeyError, TypeError):
                    continue
    except FileNotFoundError:
        pass
    return out


def lines(events):
    return [f"{e['time'].astimezone():%Y-%m-%d %H:%M}  {e['event']:<12}  {e['repository']}"
            + (f" {e['step']}" if e["step"] else "") + (f": {e['cause']}" if e["cause"] else "") for e in events]


# ---------------------------------------------------------------- the stop flags
def _flag(ws, conf, wave, make=False):
    return os.path.join(folder(ws, conf, make), f"stop-{wave}")


def stop(ws, conf, wave):
    with open(_flag(ws, conf, wave, make=True), "w", encoding="utf-8", newline="\n") as f:
        f.write(now().isoformat(timespec="seconds") + "\n")


def go(ws, conf, wave):
    """Takes the flag away. Returns whether there was one."""
    try:
        os.remove(_flag(ws, conf, wave))
        return True
    except FileNotFoundError:
        return False


def stopped(ws, conf, wave):
    return os.path.exists(_flag(ws, conf, wave))
