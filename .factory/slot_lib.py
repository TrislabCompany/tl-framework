# Generated from `tl-product-ideas` (.factory/slot_lib.py), do not edit here.
"""The slots for heavy runs (integration tests, browser suites, image builds) on one computer.

A slot is a small file in <workspace>/.slots. v2's `product.py slot` uses the same files, so both share the slots.
"""
import datetime
import json
import os

STALE_HOURS = 4


def _now():
    return datetime.datetime.now(datetime.timezone.utc)


def _path(ws, n):
    return os.path.join(ws, ".slots", f"slot-{n}.json")


def held(ws, count):
    """{number: {"name", "since", "stale"}}"""
    out = {}
    for n in range(1, count + 1):
        try:
            with open(_path(ws, n), encoding="utf-8") as f:
                d = json.load(f)
            age = (_now() - datetime.datetime.fromisoformat(d["since"])).total_seconds() / 3600
            out[n] = {"name": d["name"], "since": d["since"], "stale": age > STALE_HOURS}
        except FileNotFoundError:
            continue
        except (ValueError, KeyError):  # being written now, or damaged: held, so nobody starts a third run
            out[n] = {"name": "(unreadable)", "since": "", "stale": False}
    return out


def status(ws, count):
    slots = held(ws, count)
    return [f"slot {n}: {d['name']} since {d['since'][:16]}" + (" (stale)" if d["stale"] else "") for n, d in slots.items()] \
        + [f"{count - len(slots)} of {count} free"]


def take(ws, count, name):
    """(line, whether the name holds a slot now). The file is created only if it is not there, so two cannot win it."""
    slots = held(ws, count)
    if any(d["name"] == name for d in slots.values()):
        return f"{name} already holds a slot", True
    os.makedirs(os.path.join(ws, ".slots"), exist_ok=True)
    for n in range(1, count + 1):
        if n in slots:
            if not slots[n]["stale"]:
                continue
            os.remove(_path(ws, n))
        try:
            with open(_path(ws, n), "x", encoding="utf-8") as f:
                json.dump({"name": name, "since": _now().isoformat()}, f)
            return f"slot {n} taken by {name}", True
        except FileExistsError:
            continue
    return f"no free slot: {', '.join(d['name'] for d in held(ws, count).values())} are running heavy; wait", False


def release(ws, count, name):
    for n, d in held(ws, count).items():
        if d["name"] == name:
            os.remove(_path(ws, n))
            return f"slot {n} released"
    return f"{name} holds no slot"
