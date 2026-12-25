# Generated from `tl-product-ideas` (.factory/digest_lib.py), do not edit here.
"""The decisions digest of every repository, and the milestones that a changed decision stops (docs/v3/repositories.md,
section 3).

The digest holds the id, title and public summary of each decision, so a decision counts as changed when one of these
changes. Every milestone that rests on it and is not approved yet first gets a `question` issue, and only then does the
pull request with the new digest open: a change never arrives without its stop.
"""
import hashlib
import os
import re

import builder_lib as B
import finish_lib as F
import plan_lib as P
import state_lib as S
import waves_lib as W
from check_lib import STATUS, SUMMARY, SUMMARY_LENGTH

PATH = "docs/decisions-digest.md"
DECISIONS = "docs/decisions"
HEAD = """# Decisions digest

The decisions that bind this repository, each in one or two sentences. `factory digest` writes this file: never edit it.
The full texts are in the private repository `tl-product-ideas`, in `docs/decisions/`.
"""
TITLE = re.compile(r"^# D-0*(\d+): (.+?)[ \t]*$", re.M)
ENTRY = re.compile(r"^## D-(\d+): (.+)\n\n(.+)$", re.M)


class DigestError(RuntimeError):
    pass


def decisions(files, denied):
    """{number: (title, public summary)} of the decisions that hold. Any problem stops the digest: it becomes public."""
    out, bad = {}, []
    for name, text in sorted(files.items()):
        if not re.match(r"^d-\d+-.+\.md$", name):
            continue
        title, status, summary = TITLE.search(text), STATUS.search(text), SUMMARY.search(text)
        if not title or not status:
            bad.append(f"{name}: no title or no status")
            continue
        if status.group(1) != "decided":
            continue  # open, or superseded by another one
        words = summary.group(1) if summary else ""
        if not words or words.startswith("<") or words == "TBD":
            bad.append(f"{name}: no public summary")
            continue
        if len(words) > SUMMARY_LENGTH:
            bad.append(f"{name}: the public summary has {len(words)} characters, at most {SUMMARY_LENGTH}")
        bad += [f"{name}: {what}: {hit}" for what, hit in denied(f"{title.group(2)}\n{words}")]
        number = int(title.group(1))
        if number in out:
            bad.append(f"{name}: D-{number} is there twice")
        out[number] = title.group(2), words
    if bad:
        raise DigestError("\n  ".join(["nothing is written, the decisions have problems:", *bad]))
    if not out:
        raise DigestError("there are no decisions")
    return out


def text_of(entries):
    return HEAD + "".join(f"\n## D-{n}: {title}\n\n{words}\n" for n, (title, words) in sorted(entries.items()))


def parse(text):
    return {int(n): (title, words) for n, title, words in ENTRY.findall(text or "")}


def changes(old, new):
    """{number: "is new", "changed" or "no longer holds"}."""
    out = {n: "is new" if n not in old else "changed" for n in new if old.get(n) != new[n]}
    return dict(sorted({**out, **{n: "no longer holds" for n in old if n not in new}}.items()))


def _named(numbers):
    return ", ".join(f"D-{n}" for n in numbers)


def stops(plan, state, changed):
    """[(milestone, the changed decisions it rests on)] of the milestones that are not approved yet."""
    out = []
    for mid, m in plan["milestones"].items():
        rests = {int(d[2:]) for d in m["decisions"]}
        mine = [n for n in changed if n in rests]
        if mine and state["milestones"].get(mid) != S.APPROVED:
            out.append((mid, mine))
    return out


def question(mid, mine, entries, changed, mark):
    rows = [f"- **D-{n}** {changed[n]}" + (f": {entries[n][1]}" if n in entries else "") for n in mine]
    return "\n".join([f"Milestone: {mid}", f"Digest: {mark}", "", f"{mid} rests on decisions that have changed:", "", *rows,
                      "", "Nothing new starts in this milestone while this issue is open. Either its spec still holds, and a "
                      "person closes this issue, or a spec pull request adapts it first.", ""])


def look(wave, workspace, gh, entries):
    """(the digest on main, what changed, the milestones that stop, the open specs) of one repository."""
    plan, state = W.read(wave, workspace, gh)  # also fetches main
    if state and state["error"]:
        raise DigestError(f"{wave['repo']}: {state['error']}")
    folder, name = os.path.split(PATH)
    old = P.read_ref(os.path.join(workspace, wave["repo"]), "origin/main", folder).get(name)
    if old is None:  # its first digest: the specs were written from the full texts, so nothing stops
        return old, changes({}, entries), [], []
    changed = changes(parse(old), entries)
    specs = [p for p in gh.pulls(wave["repo"]) if not p["merged"] and p["branch"].startswith("spec-")] if changed else []
    return old, changed, stops(plan, state, changed) if plan else [], specs


def _lines(repo, old, changed, stopped, specs, same):
    if same:
        return [f"{repo}: up to date"]
    if old is None:
        return [f"{repo}: has no digest yet ({len(changed)} decisions)"]
    out = [f"{repo}: " + (", ".join(f"D-{n} {how}" for n, how in changed.items()) or "only the form of the file changes")]
    out += [f"  stops {mid}, which rests on {_named(mine)}" for mid, mine in stopped]
    return out + [f"  #{p['number']} is an open spec: check that it fits {_named(changed)}" for p in specs]


def show(waves, workspace, gh, entries):
    """What --write would do in each repository; changes nothing."""
    out = []
    for w in waves:
        seen = look(w, workspace, gh, entries)
        out += _lines(w["repo"], *seen, seen[0] == text_of(entries))
    return out


def write(wave, workspace, gh, entries):
    """Opens the questions and then the pull request. A run that failed half way is run again."""
    repo, text = wave["repo"], text_of(entries)
    old, changed, stopped, specs = look(wave, workspace, gh, entries)
    out = _lines(repo, old, changed, stopped, specs, old == text)
    if old == text:
        return out
    mark = hashlib.sha256(f"{old}\0{text}".encode("utf-8")).hexdigest()[:10]  # of this change, so never used twice
    branch, mine_open = f"digest-{mark}", None
    for p in gh.pulls(repo):
        if not p["merged"] and p["branch"] == branch:
            mine_open = p["url"]
        elif not p["merged"] and p["branch"].startswith("digest-"):
            raise DigestError(f"#{p['number']} of {repo} holds an older digest: merge or close it first")
    asked = [i for i in gh.issues(repo, "question") if f"Digest: {mark}" in (i["body"] or "").splitlines()]
    for mid, mine in stopped:
        if any(S.milestone_of(i) == mid for i in asked):
            continue  # by a run that failed later
        url = gh.open_issue(repo, f"{mid}: {_named(mine)} changed", question(mid, mine, entries, changed, mark),
                            ("question", "needs-human"))
        out.append(f"  asked: {url}")
    if mine_open:
        return [*out, f"  the pull request is open already: {mine_open}"]
    clone, title = os.path.join(workspace, repo), "docs: update the decisions digest"
    if branch not in B.branches(clone)[1]:
        F.push(clone, branch, {PATH: text}, title)
    rows = []
    for n, how in changed.items():
        held = [mid for mid, mine in stopped if n in mine]
        rows.append(f"- D-{n} {how}" + (f" (stops {', '.join(held)})" if held else ""))
    body = "\n".join(["What changed since the last digest:", "", *(rows or ["- only the form of the file"]), "",
                      f"`factory digest` generated `{PATH}` from the public summaries. Nothing else changes.", ""])
    return [*out, f"  opened: {gh.create_pull(repo, branch, title, body, draft=False)}"]
