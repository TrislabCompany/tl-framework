# Generated from `tl-product-ideas` (.factory/import_lib.py), do not edit here.
"""`factory plan import`: the old plans become drafts of the central plan (step 3 of
docs/v3/software-factory/build-plan.md). A one-off; step 10 imports the other waves.

It reads the v2 step files, the hand-off items and the adoption backlog in docs/plan/, and writes wave 0 and
construction (wave 3), a README for every other wave, not-planned.md and number-map.md. It also copies the old pages
that stay true to docs/v3/reference/ and marks v1, v2 and docs/decisions/ as deprecated. No file is moved or deleted.
Everything it writes is a draft: `TBD` stands where only a person or plan-wave can tell, and a task with TBD cannot be
approved. No network.

The texts keep the old decision numbers: run `python scripts/product.py renumber --write` after the import.
"""
import os
import posixpath
import re

import yaml

import plan_lib as P
import plan_schema_lib as S

HQ = "tl-product-ideas"
INFRA = "tl-cloud-infrastructure"
AZURE = "go for Azure"
STEPS = "docs/v2/waves"
ADOPTION = "docs/plan"
FACTORY_ITEMS = "docs/v2/factory-handoff.yaml"
REFERENCE = "docs/v3/reference"
MAP = "docs/v3/decisions/map.md"
PRODUCTS = ("product-saas", "product-webapp", "product-website")
OPEN_STATES = ("planned", "in-progress", "pr-open", "blocked")

# What GitHub said on 2026-12-29 and the old records did not: these are finished.
FINISHED_ON_GITHUB = {
    "0.4.1": "docs/plan, read from GitHub",
    "0.4.2": "docs/plan, read from GitHub",
    "node-26-starter-saas": "tl-product-saas, step 0.1.7 of its own backlog",
    "node-26-starter-webapp": "tl-product-webapp, step 0.1.7 of its own backlog",
}
# A repository that an item names and that does not exist: the item is listed, not imported.
NO_REPOSITORY = {"node-26-product-company-webapp": "tl-company-webapp does not exist"}
NOTES = {
    "ui-approved-design": "trislab-saas-construction#26 moved the approved design into the dashboard. "
                          "Check what is left.",
    "ui-prototype-tool": "trislab-saas-construction#23 moved the dashboard prototype onto the package. "
                         "Check whether anything is left.",
}
# What an item waits for that only its note says.
WAITS = {"presentation-page": "old step 0.2.7 is done (wave 1)"}
# Old titles that are longer than a title may be.
TITLES = {"0.4.7": "Merging by itself is switched on and reaches a product",
          "0.4.4": "Cloud infrastructure runs on v3, without auto-merge"}

# wave: (folder, title, kind, repo, product). Waves 0 and 3 are imported; the others get a README.
WAVES = {
    "0": ("w0-non-functional", "Non-functional", "non-functional", HQ, None),
    "1": ("w1-framework", "Framework", "framework", "tl-framework", None),
    "2": ("w2-infrastructure", "Shared infrastructure", "infrastructure", "tl-platform", None),
    "3": ("w3-construction", "Construction", "product", "trislab-saas-construction", "construction"),
    "4": ("w4-finsimple", "finsimple", "product", "trislab-saas-invoicing", "finsimple"),
    "5": ("w5-trislab-billing-hub", "trislab-billing-hub", "product", "trislab-webapp-billing-hub",
          "trislab-billing-hub"),
    "6": ("w6-product-intake", "product-intake", "product", "trislab-webapp-start-project", "product-intake"),
    "7": ("w7-my-storage", "my-storage", "product", "trislab-saas-home-inventory", "my-storage"),
    "8": ("w8-my-fridge", "my-fridge", "product", "trislab-saas-food-inventory", "my-fridge"),
    "9": ("w9-vehicle-service", "vehicle-service", "product", "trislab-saas-workshop", "vehicle-service"),
    "10": ("w10-my-real-estate", "my-real-estate", "product", "trislab-saas-property-ledger", "my-real-estate"),
    "11": ("w11-my-contracts", "my-contracts", "product", "trislab-saas-contract-register", "my-contracts"),
    "12": ("w12-esg-reporting", "esg-reporting", "product", "trislab-saas-esg-reporting", "esg-reporting"),
    "13": ("w13-my-warranties", "my-warranties", "product", "trislab-saas-warranty-vault", "my-warranties"),
    "14": ("w14-my-signins", "my-signins", "product", "trislab-saas-account-register", "my-signins"),
}
SHARED = {"0": ["AGENTS.md", "kits/**", "docs/v3/cutover.md"], "3": ["docs/product/README.md"]}


def _module(name, extra=()):
    folder = "".join(w.capitalize() for w in name.split("-"))
    return [f"src/Modules/{folder}/**", f"clients/dashboard/src/features/{name}/**", f"tests/acceptance/{name}/**",
            *extra]


# lane: (title, module, repo or None for the wave's, paths)
LANES = {
    "0.1": ("Factory", "factory", None, [".factory/**", "scripts/**", "docs/v3/**"]),
    "0.2": ("Skills and rules", "skills", None, [".claude/**", "templates/**"]),
    "0.3": ("Upgrades", "upgrades", None, ["renovate.json", ".github/**"]),
    "0.4": ("Adoption per repository", "adoption", None, ["docs/v3/cutover.md"]),
    "3.1": ("Setup and validation", "setup", None,
            ["clients/dashboard-prototype/**", "clients/admin-prototype/**", "clients/admin/**",
             "clients/dashboard/src/components/**", "clients/dashboard/src/styles/**", "presentation/**"]),
    "3.2": ("Sales", "sales", None, _module("sales")),
    "3.3": ("HR", "hr", None, _module("hr")),
    "3.4": ("Site operations", "site-operations", None, _module("site-operations")),
    "3.5": ("Assets", "assets", None, _module("assets")),
    "3.6": ("Cockpit and later modules", "cockpit", None, _module("cockpit")),
    "3.7": ("Deployment", "deployment", INFRA, ["catalog/**", "global/**", "landing-zones/**", "platform/**"]),
}
# The lane of an old step. The order here is the order of the phases in a lane; needs decide what waits.
STEP_LANES = {
    "0.1": ["0.1.3", "0.1.4", "0.1.10", "0.1.14", "0.1.15", "0.4.5", "0.4.6", "0.4.7", "0.4.8"],
    "0.2": ["0.1.12"],
    "0.3": ["0.1.7"],
    "0.4": ["0.4.3", "0.4.4"],
    "3.1": ["1.1.1", "1.1.4", "1.1.5", "1.1.6"],
    "3.2": ["1.2.1", "1.2.2", "1.2.3", "1.2.4", "1.2.5", "1.2.6", "1.2.8", "1.2.9", "1.2.10", "1.2.11", "1.2.12"],
    "3.3": ["1.3.1", "1.3.2", "1.3.3"],
    "3.4": ["1.4.1", "1.4.2", "1.4.3", "1.4.4", "1.4.5"],
    "3.5": ["1.5.1", "1.5.2"],
    "3.6": ["1.6.1", "1.6.2", "1.6.3"],
    "3.7": ["1.2.7", "1.6.4"],
}
# Items that go to another phase than their step's: construction's use of the prototype tool is part of its prototypes.
ITEM_STEPS = {"ui-prototype-tool": "1.1.5"}
# Where the other old steps go. First match wins; step 10 imports them.
LATER = [("0.2.", "wave 1"), ("0.3.", "wave 2"), ("2.", "wave 4"), ("3.1.3", "wave 1"), ("3.", "wave 5"),
         ("4.", "wave 6"), ("5.1.", "wave 1"), ("5.", "waves 7, 8, 9"), ("6.1.", "wave 1"), ("6.", "waves 10, 11, 12"),
         ("7.1.", "wave 1"), ("7.", "waves 13, 14")]
PRIORITY = {"P0": "high", "P1": "normal", "P2": "normal", "P3": "low"}

# old page: the copy in docs/v3/reference/
COPIES = {
    "docs/v2/contracts.md": "contracts.md",
    "docs/v1/local-ports.md": "local-ports.md",
    "docs/v1/database-migrations.md": "database-migrations.md",
    "docs/v1/product-boundaries.md": "product-boundaries.md",
    "docs/v1/ui-ux.md": "ui-ux.md",
    "docs/v1/release-and-upgrade.md": "release-and-upgrade.md",
}
DEPRECATED = ("docs/v1/", "docs/v2/", "docs/decisions/")
BANNER = "> **Deprecated, use "
GENERATED = ("docs/v1/local-ports.md",)  # a script writes the whole page, so a banner would be gone or wrong


class ImportError_(ValueError):
    pass


# ---------------------------------------------------------------- links
LINK = re.compile(r"(\]\()([^)\s#]*)(#[^)\s]*)?(\))")


def relink(text, source, target, moved=None):
    """The relative links of a text of `source`, as they must read in `target`. Paths are from the repository's root.
    `moved` {old path: new path} points a link at a copy."""
    def one(m):
        link = m.group(2)
        if not link or re.match(r"[a-z][a-z0-9+.-]*:", link, re.I):
            return m.group(0)
        path = posixpath.normpath(posixpath.join(posixpath.dirname(source), link))
        path = (moved or {}).get(path, path)
        new = posixpath.relpath(path, posixpath.dirname(target)) + ("/" if link.endswith("/") else "")
        return f"{m.group(1)}{new}{m.group(3) or ''}{m.group(4)}"
    return LINK.sub(one, text)


# ---------------------------------------------------------------- the old records
class Step:
    def __init__(self, number, title, needs, condition, tier, path, body, done=None, paths=(), acceptance=(), own=()):
        self.number, self.title, self.needs, self.condition = number, title, needs, condition
        self.tier, self.path, self.body, self.done = tier, path, body, done
        self.paths, self.acceptance = list(paths), list(acceptance)
        self.own = list(own)  # the items the step file itself lists (backlog-layout.md)
        self.items = []


def read_steps(files):
    """{old number: Step} of {path from the repository's root: text} of step files."""
    out = {}
    for path, text in sorted(files.items()):
        try:
            meta, body = S.front_matter(text)
        except S.PlanError:
            continue
        if "step" not in meta:
            continue
        number = str(meta["step"])
        out[number] = Step(number, str(meta.get("title") or number), [str(n) for n in meta.get("needs") or []],
                           meta.get("condition"), meta.get("tier"), path, body, meta.get("done"),
                           meta.get("paths") or [], meta.get("acceptance") or [], meta.get("items") or [])
    return out


def _old(body, heading):
    """A part of an old step: `## heading`, or a `**Why:** text` line."""
    text = P.section(body, heading)
    if not text:
        m = re.search(rf"^\*\*{re.escape(heading)}:\*\*[ \t]*(.+)$", body, re.M)
        text = m.group(1).strip() if m else ""
    return "" if text == "TBD" else text


def _checks(step):
    return re.findall(r"^- \[[ xX]\] (.+?)\s*$", P.section(step.body, "Done when"), re.M)


def _title(text, limit=60):
    text = " ".join(text.split())
    if len(text) <= limit:
        return text
    return text[:limit + 1].rsplit(" ", 1)[0].rstrip(" ,:;(.")


def _item_title(item):
    words = item["id"].removeprefix("cap-").removeprefix("node-26-")
    if item["id"].startswith("node-26-"):
        return _title(f"Node 26 LTS: {words}")
    text = words.replace("-", " ")
    return _title(text[0].upper() + text[1:])


def _type(step, item):
    ident = item["id"] if item else ""
    repo = item["repo"] if item else ""
    words = f"{ident} {step.title}".lower()
    if repo == INFRA:
        return "infra"
    if ident.startswith("node-26"):
        return "upgrade"
    if "prototype" in words or "design" in ident:
        return "design"
    if "requirements" in words or "docs" in ident or "presentation" in ident:
        return "docs"
    return "frontend" if ident.startswith("ui-") else "backend"


# ---------------------------------------------------------------- the drafts
def _body(level, values, sections):
    out = f"---\n{S._fields(level, values)}---\n\n# {values[level]} {values['title']}\n"
    for spec in S.schema(level)["x-sections"]:
        text = sections.get(spec["heading"], "" if spec.get("may_be_empty") else "TBD").strip()
        out += f"\n## {spec['heading']}\n" + (f"\n{text}\n" if text else "")
    return out


class Draft:
    """The new numbers of every old step and item, then the files."""

    def __init__(self, steps, items):
        """`steps` {old number: Step}; `items` the open and finished items, each with its `source` file."""
        items = list(items)
        for step in steps.values():
            # The last item of a step file waits for all the others (backlog-layout.md).
            ids = [i["id"] for i in step.own]
            items += [{**i, "step": step.number, "repo": HQ, "source": step.path, "state": "planned",
                       "depends_on": ids[:-1] if i["id"] == ids[-1] else []} for i in step.own]
        self.steps, self.items = steps, {i["id"]: i for i in items}
        if len(self.items) != len(items):
            seen = [i["id"] for i in items]
            raise ImportError_("item ids used twice: " + ", ".join(sorted({x for x in seen if seen.count(x) > 1})))
        imported = [n for numbers in STEP_LANES.values() for n in numbers]
        for item in items:
            number = ITEM_STEPS.get(item["id"], str(item.get("step")))
            if number in imported and number in steps and self.is_open(item):
                steps[number].items.append(item)
        self.phase, self.task = {}, {}  # old step -> phase number; old step or item id -> task number
        self.layout = []  # (lane, phase number, Step, [items or None])
        for lane, numbers in STEP_LANES.items():
            count = 0
            for old in numbers:
                step = steps.get(old)
                if not step or step.done or old in FINISHED_ON_GITHUB:
                    continue
                count += 1
                phase = f"{lane}.{count}"
                self.phase[old] = phase
                items_here = step.items or [None]
                for n, item in enumerate(items_here, 1):
                    self.task[item["id"] if item else old] = f"{phase}.{n}"
                self.layout.append((lane, phase, step, items_here))

    def is_open(self, item):
        return (item.get("state") in OPEN_STATES and item["id"] not in FINISHED_ON_GITHUB
                and item["id"] not in NO_REPOSITORY)

    def finished(self, old):
        step, item = self.steps.get(old), self.items.get(old)
        if old in FINISHED_ON_GITHUB:
            return True
        if step:
            return bool(step.done)
        if item:
            return item.get("state") in ("merged", "dropped")
        return True  # a step or item that no file holds any more is in an archive: it was finished

    def step_needs(self, step):
        """(needs of the phase, what only a condition can say)."""
        needs, waits = [], []
        for old in step.needs:
            if old in self.phase:
                needs.append(self.phase[old])
            elif not self.finished(old):
                waits.append(f"old step {old} is done ({later(old)})")
        return needs, waits

    def item_needs(self, item):
        needs, waits = [], []
        for old in (item or {}).get("depends_on") or []:
            if old in self.task:
                needs.append(self.task[old])
            elif not self.finished(old):
                waits.append(f"old item {old} is done")
        return needs, waits

    def files(self):
        out = {}
        folders = {}
        for wave in ("0", "3"):
            out.update(self._wave(wave))
        for lane, (title, module, repo, paths) in LANES.items():
            folder = f"{WAVES[lane.split('.')[0]][0]}/{lane}-{module}"
            folders[lane] = folder
            values = {"lane": lane, "title": title, "module": module, "paths": paths}
            if repo:
                values["repo"] = repo
            out[f"{folder}/README.md"] = _body("lane", values, {})
        for lane, phase, step, items in self.layout:
            out.update(self._phase(folders[lane], lane, phase, step, items))
        return out

    def _wave(self, number):
        folder, title, kind, repo, product = WAVES[number]
        values = {"wave": number, "title": title, "kind": kind, "repo": repo}
        if product:
            values["product"] = product
        if number in SHARED:
            values["shared"] = SHARED[number]
        sections = {}
        if number == "3":
            path = f"{S.PLAN}/{folder}/README.md"
            link = posixpath.relpath("product-saas/business/construction", posixpath.dirname(path))
            sections["Goal"] = f"TBD. The analysis: [definition]({link}/definition.md), [MVP]({link}/mvp.md)."
        return {f"{folder}/README.md": _body("wave", values, sections)}

    def _phase(self, lanes_folder, lane, phase, step, items):
        title = _title(TITLES.get(step.number) or step.title.removeprefix("construction: "))
        title = title[0].upper() + title[1:]
        folder = f"{lanes_folder}/{phase}-{S.slug(title)}"
        source = posixpath.relpath(step.path, f"{S.PLAN}/{folder}")
        needs, waits = self.step_needs(step)
        module = LANES[lane][1]
        releases = lane.startswith("3.") and lane not in ("3.1", "3.7") and "requirements" not in step.title.lower()
        checks = "\n".join(f"- {relink(c, step.path, f'{S.PLAN}/{folder}/README.md')}" for c in _checks(step))
        out = {f"{folder}/README.md": _body(
            "phase", {"phase": phase, "title": title, "needs": needs, "release": module if releases else "none"},
            {"Outcome": f"TBD. Imported from old step [{step.number}]({source}).",
             "What to test together": checks or "TBD"})}
        for item in items:
            path, text = self._task(folder, lane, phase, step, item, waits, len(items))
            out[path] = text
        return out

    def _task(self, folder, lane, phase, step, item, step_waits, count):
        ident = item["id"] if item else None
        number = self.task[ident or step.number]
        title = _item_title(item) if item else _title(TITLES.get(step.number)
                                                      or step.title.removeprefix("construction: "))
        title = title[0].upper() + title[1:]
        path = f"{folder}/{number}-{S.slug(title)}.md"
        lane_repo = LANES[lane][2] or WAVES[lane.split(".")[0]][3]
        repo = item["repo"] if item else lane_repo
        needs, waits = self.item_needs(item)
        conditions = [AZURE] if lane == "3.7" else []
        if step.condition and "(met on" not in str(step.condition):
            conditions.append(str(step.condition))
        if ident in WAITS:
            waits.append(WAITS[ident])
        conditions = list(dict.fromkeys(conditions + step_waits + waits))
        notes = []
        if repo != lane_repo:
            paths = ["**"]
            notes.append("TBD: the paths are the whole repository; narrow them.")
        else:
            allowed = LANES[lane][3] + SHARED.get(lane.split(".")[0], [])
            wanted = (item or {}).get("paths") or step.paths
            paths = [p for p in wanted if any(P.covers(a, p) for a in allowed)] or LANES[lane][3]
            dropped = [p for p in wanted if p not in paths]
            if dropped:
                notes.append("TBD: the old step also changes " + ", ".join(dropped) + ", outside this lane.")
        if item and item["id"] in NOTES:
            notes.append(NOTES[item["id"]])
        if item and item.get("pr"):
            notes.append(f"Old pull request: {item['pr']}")
        values = {"task": number, "title": title, "type": _type(step, item), "priority": PRIORITY.get(step.tier, "normal"),
                  "repo": repo, "needs": needs, "paths": paths, "acceptance": step.acceptance or ["TBD"],
                  "uat": "person", "was": [step.number] if not item else [ITEM_STEPS.get(ident, step.number), ident]}
        if item and ident in ITEM_STEPS:
            values["was"] = [str(item.get("step")), ident]
        if conditions:
            values["condition"] = "; ".join(conditions)
        checks = [relink(c, step.path, f"{S.PLAN}/{path}") for c in _checks(step)] if count == 1 else []
        said = str((item or {}).get("note") or (item or {}).get("goal") or "").strip()
        step_what = relink(_old(step.body, "What"), step.path, f"{S.PLAN}/{path}")
        what = "\n\n".join(filter(None, [said, f"The old step said:\n\n{step_what}" if said and step_what
                                         else step_what]))
        if item and item.get("decision"):
            what += f"\n\nOld decision or source: {item['decision']}"
        old_notes = _old(step.body, "Notes")
        if old_notes:
            notes.append(f"The old step's notes:\n\n{relink(old_notes, step.path, f'{S.PLAN}/{path}')}")
        why = _old(step.body, "Why")
        return path, _body("task", values, {
            "Why": relink(why, step.path, f"{S.PLAN}/{path}") if why else "TBD",
            "Done when": "\n".join(f"- [ ] {c}" for c in checks) or "- [ ] TBD",
            "What": what or "TBD",
            "Notes": "\n\n".join(notes)})


def later(old):
    """The new wave of an old step that is not imported yet."""
    for head, wave in LATER:
        if old == head or (head.endswith(".") and old.startswith(head)):
            return wave
    return "no wave"


def other_wave(number):
    folder, title, kind, repo, product = WAVES[number]
    values = {"wave": number, "title": title, "kind": kind, "repo": repo}
    if product:
        values["product"] = product
    old = sorted({head.rstrip(".") for head, waves in LATER
                  if number in re.findall(r"\d+", waves)}, key=P.step_key)
    note = ("Not planned yet: its lanes are imported at step 10 of the build plan."
            + (f" Old steps: {', '.join(old)}." if old else ""))
    return {f"{folder}/README.md": _body("wave", values, {"Goal": f"TBD. {note}"})}


def not_planned(catalogs):
    """The SaaS products and webapps without a wave. `catalogs` {folder: entries}."""
    planned = {w[4] for w in WAVES.values() if w[4]}
    out = ["# Products without a wave", "",
           "Generated by `factory plan import`. A product gets a wave when it gets a go. Client websites have no wave."]
    for folder in ("product-saas", "product-webapp"):
        rows = sorted(e["id"] for e in catalogs.get(folder, []) if e["id"] not in planned)
        if rows:
            out += ["", f"## {folder}", "", *(f"- {i}" for i in rows)]
    return "\n".join(out) + "\n"


def _cell(text):
    """A table cell: no bar, and a bare address in angle brackets."""
    return re.sub(r"(?<![<(])(https?://[^\s,;)]+)", r"<\1>", str(text).replace("|", "/"))


def number_map(draft, other_items):
    """Every old step and item, once: where it is now, or why it is not. `other_items` [(owner, item)] of the products
    and factory items of the waves that are not imported."""
    rows, listed = [], set()
    for number in sorted(draft.steps, key=P.step_key):
        step = draft.steps[number]
        if number in draft.phase:
            new = draft.phase[number]
        elif draft.finished(number):
            new = f"finished: {step.done or FINISHED_ON_GITHUB.get(number, '')}".rstrip(": ")
        else:
            new = f"not imported: {later(number)}"
        rows.append((number, "step", "", new))
    for ident, item in sorted(draft.items.items()):
        step = str(item.get("step") or "")
        if ident in draft.task:
            new = draft.task[ident]
        elif ident in NO_REPOSITORY:
            new = f"not imported: {NO_REPOSITORY[ident]}"
        elif ident in FINISHED_ON_GITHUB:
            new = f"finished: {FINISHED_ON_GITHUB[ident]}"
        elif item.get("state") in ("merged", "dropped"):
            new = f"finished: {item['state']}"
        else:
            new = f"not imported: {later(step)}"
        rows.append((ident, "item", item["source"], new))
        listed.add((item["source"], ident))
    for owner, item, wave in other_items:
        if (owner, item["id"]) not in listed:
            rows.append((item["id"], "item", owner, f"not imported: {wave}"))
    out = ["# Old number to new number", "",
           "Generated by `factory plan import`. Every open step of the old roadmap and every open hand-off item is here",
           "once. A step becomes a phase (three parts), an item a task (four parts). Finished work is only listed.", "",
           "| Old | Kind | Recorded in | New |", "| --- | --- | --- | --- |"]
    out += [f"| {' | '.join(_cell(c) for c in row)} |" for row in rows]
    return "\n".join(out) + "\n"


# ---------------------------------------------------------------- reference copies and banners
def reference(pages):
    """{path: text} of the copies, from {old path: text}."""
    moved = {old: f"{REFERENCE}/{name}" for old, name in COPIES.items()}
    out = {}
    for old, name in COPIES.items():
        if old not in pages:
            continue
        target = moved[old]
        source = posixpath.relpath(old, REFERENCE)
        note = f"> Copied from [{old}]({source}). This copy is the one that holds."
        if old.endswith("contracts.md"):
            note = (f"> Copied from [{old}]({source}). Construction's wave 1 works from the old page until it adopts "
                    "v3; a change made there belongs here too.")
        elif old.endswith("local-ports.md"):
            note = (f"> Copied from [{old}]({source}). Until step 10 of the build plan the script writes the old page "
                    "and [local-ports.yaml](../../v1/local-ports.yaml), which hold.")
        text = relink(unmark(pages[old]), old, target, moved)
        out[target] = _after_title(text, note)
    out[f"{REFERENCE}/README.md"] = "\n".join([
        "# Reference", "",
        "Pages of v1 and v2 that are still true, copied so that nothing has to read the old folders.", "",
        *(f"- [{name}]({name})" for name in COPIES.values())]) + "\n"
    return out


def _after_title(text, note):
    m = re.search(r"^# .*\n", text, re.M)
    head, rest = (text[:m.end()] + "\n", text[m.end():]) if m else ("", "\n" + text)
    if rest.startswith("\n>"):  # one quote with the one that is there, or Markdown sees a blank line inside it
        rest = ">" + rest[1:] if rest.startswith("\n>\n") else ">\n" + rest[1:]
    return f"{head}{note}\n{rest}"


def unmark(text):
    return re.sub(rf"\n?^{re.escape(BANNER)}.*\n", "", text, flags=re.M)


def banner(path, text):
    """An old page with its deprecation banner; the page unchanged when it has one."""
    if not path.startswith(DEPRECATED) or path in GENERATED or "**Deprecated" in text:
        return text
    if path in COPIES:
        target, name = f"{REFERENCE}/{COPIES[path]}", "the copy in v3"
    elif path.startswith("docs/decisions/"):
        target, name = MAP, "the decisions of v3"
    elif path.startswith(f"{STEPS}/") or "roadmap" in path:
        target, name = f"{S.PLAN}/README.md", "the plan of v3"
    else:
        target, name = "docs/v3/README.md", "v3"
    link = posixpath.relpath(target, posixpath.dirname(path))
    still = " Construction's wave 1 runs on this until it adopts v3." if path.startswith("docs/v2/") else ""
    return _after_title(text, f"{BANNER}[{name}]({link}).**{still}")


# ---------------------------------------------------------------- the files of a working tree
def _read(top, path):
    with open(os.path.join(top, path), encoding="utf-8") as f:
        return f.read()


def _pages(top, folder):
    """{path from the root: text} of the Markdown files of a folder of the tree."""
    return {f"{folder}/{p}": t for p, t in S.read_files(os.path.join(top, folder), (".md",)).items()}


def _items(top, path):
    return [{**i, "source": path} for i in (yaml.safe_load(_read(top, path)) or {}).get("items") or []]


def _handoffs(top):
    """[(path of a handoff.yaml, item, the wave of its step)] of every open item of every product."""
    out = []
    for folder in PRODUCTS:
        for base, _, names in sorted(os.walk(os.path.join(top, folder))):
            if "handoff.yaml" in names:
                path = os.path.relpath(os.path.join(base, "handoff.yaml"), top).replace(os.sep, "/")
                out += [(path, i, later(str(i.get("step")))) for i in _items(top, path)
                        if i.get("state") in OPEN_STATES]
    return out


def build(top):
    """({path in the plan: text}, {path from the root: text} of the copies and the marked old pages)."""
    steps = read_steps({**_pages(top, STEPS), **_pages(top, ADOPTION)})
    construction = "product-saas/business/construction/handoff.yaml"
    items = _items(top, FACTORY_ITEMS) + _items(top, construction)
    draft = Draft(steps, items)
    plan = draft.files()
    for wave in WAVES:
        if wave not in ("0", "3"):
            plan.update(other_wave(wave))
    catalogs = {p.split("/")[0]: (yaml.safe_load(_read(top, p)) or {}).get(key) or [] for p, key in S.CATALOGS.items()}
    plan["not-planned.md"] = not_planned(catalogs)
    others = [o for o in _handoffs(top) if o[0] != construction]
    plan["number-map.md"] = number_map(draft, others)
    old = {}
    for folder in DEPRECATED:
        old.update(_pages(top, folder.rstrip("/")))
    pages = reference(old)
    for path, text in old.items():
        marked = banner(path, text)
        if marked != text:
            pages[path] = marked
    return plan, pages


def run(top, names, dry_run=False):
    """The lines to print. Refused when the plan has a wave already: the import runs once."""
    folder = os.path.join(top, S.PLAN)
    have = S.read_files(folder)
    waves = sorted({p.split("/")[0] for p in have if "/" in p})
    if waves:
        raise ImportError_(f"the plan has waves already ({waves[0]}, ...): the import runs once")
    plan, pages = build(top)
    errors = S.check({**have, **plan}, {}, names)
    if errors:
        raise ImportError_("the drafts do not pass plan check, nothing written:\n  " + "\n  ".join(errors))
    if not dry_run:
        for path, text in plan.items():
            S._write(os.path.join(folder, path), text)
        for path, text in pages.items():
            S._write(os.path.join(top, path), text)
    levels = [S._level(p)[0] for p in plan]
    counts = ", ".join(f"{levels.count(level)} {level}s" for level in S.LEVELS)
    said = "would be written" if dry_run else "written"
    return [f"plan: {counts} {said}", f"{len(pages)} pages outside the plan {said}"]
