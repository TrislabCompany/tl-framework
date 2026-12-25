# Generated from `tl-product-ideas` (.factory/factory.py), do not edit here.
"""The factory's command line (docs/v3/running-the-factory.md). C3 adds the commands one by one.

  python .factory/factory.py metrics --since <date> [--until <date>] [--usage <file>] [--write <page>]
      Lead time, CI first pass, rework, merged per day and tokens per step, from GitHub's history; the UAT rejections,
      verifier escapes and stops, from the factory log of this computer. In tl-product-ideas of every wave, v2's steps
      too; in another repository of its own. Only reads; --write replaces the part of a page between its metrics markers.
      --usage is the database written by tl-platform's observability/claude-code/usage.py; without it the tokens are
      "not measured".

  python .factory/factory.py next [<wave>]        what can start now, what runs, and why the rest is blocked
  python .factory/factory.py conflicts [<wave>]   the open steps whose paths overlap
  python .factory/factory.py board [<wave>]       every step by milestone, with its state
      Read from origin/main and GitHub each time; nothing is written. In tl-product-ideas they show every wave, in
      another repository its own. They exit with 1 when something could not be read.

  python .factory/factory.py session <step> [--item <id>] [--topic <words>] [--type feat] [--breaking] [--wave <wave>]
      Starts a builder on a ready step: a locked worktree from origin/main, TASK.md, and a draft pull request, which is
      how the step shows as in progress. Prints how to start the builder. It refuses a step that `next` does not list.
  python .factory/factory.py session <step> --resume [--item <id>] [--topic <words>] [--wave <wave>]
      Goes on with a started step, or with a start that failed half way. Nothing is deleted or written over.

  python .factory/factory.py start [<wave> ...] [--dry-run]
      In tl-product-ideas only. Cleans up merged worktrees, updates the clones, and shows the inbox, the ready work and
      the capacity. With waves it also takes away their stop flags and opens a terminal with the lead of each.
      --dry-run only shows: it removes, changes and opens nothing.
  python .factory/factory.py inbox                everything that waits for a person, in every repository
  python .factory/factory.py stop [<wave>]        nothing new starts, in one wave or every wave seen here; what runs ends
  python .factory/factory.py stop --all           the kill switch: no pull request merges by itself, in any repository
  python .factory/factory.py breaker [<wave>] [--dry-run]
      Stops every running item that failed too often: a `blocked` issue holds it until a person closes the issue.
  python .factory/factory.py breaker <wave> --step <id> [--item <id>] --cause <text>
      Stops one item now, for a builder that reports it cannot finish.
  python .factory/factory.py log [add <event> --cause <text> [--repo <repository>] [--step <id>]]
      The last 20 lines of the factory log, or one more line, for an event that no command writes by itself.

  python .factory/factory.py step-done <step> [--wave <wave>]
      Whether a step is done: its `final` pull request has merged and its acceptance tests were green there. Writes
      nothing; it says what is missing and exits with 1 when the step is not done.

  python .factory/factory.py uat start <milestone> --reviews <file> [--wave <wave>] [--dry-run]
      Hands a built milestone to a person: tags main (m1-uat) and opens the `uat` issue with what to test, how, and the
      review results in the file. It refuses a milestone with a step that is not done, or a main that is not green.
  python .factory/factory.py uat approve <milestone> [--wave <wave>]
      Only a person runs this, in a terminal: it asks for the milestone's name. It unlocks the next milestone.
  python .factory/factory.py uat reject <milestone> --fix <step> "<what is wrong>" [--fix ...] [--wave <wave>] [--dry-run]
      Drafts one fix step for each --fix, as a pull request that a person approves; <step> is the one that built what is
      wrong. The texts are public: no client data in them.

  python .factory/factory.py check [--pr <number>]
      Checks the files of this working tree: the backlog, and that no acceptance workflow gets a secret. With --pr also
      the `Step:` line and the branch of a pull request. In tl-product-ideas also that every decision has a public summary,
      and it names each changed go decision, score and priority: those wait for a person, and are no failure.
  python .factory/factory.py check --public
      Before a push: compares what this branch adds to docs/plan/ with the clients, contacts and prices in the clone of
      tl-product-ideas next to this one. Only on this computer. Without that clone it fails.

  python .factory/factory.py digest [--write <repository>]
      In tl-product-ideas only, from its merged decisions. Shows in which repositories the decisions digest is out of date,
      and which milestones rest on a changed decision. --write opens a `question` issue that stops each of those, and then
      the pull request with the new digest.
  python .factory/factory.py request <repository> "<need>" --for <step or milestone> [--wave <wave>] [--dry-run]
      Asks another repository for work: a `work-request` issue there. While it is open, `next` shows the step, or every step
      of the milestone, as blocked. The text is public and is compared with our private data first.
  python .factory/factory.py deps [--write]
      The latest release of every NuGet and npm package and GitHub Action that is at least 7 days old; --write puts the
      versions into the files of this worktree. What breaks, the lock files and container images are the builder's.

  python .factory/factory.py key                  when the keys of the two GitHub Apps were stored, and when to replace them
  python .factory/factory.py key store <app> <file.pem>
      Puts an app's key in the Windows Credential Manager, or on Linux and macOS in a file only this user can read, in place
      of an older one. A person runs it; it prints no key.

  python .factory/factory.py token [factory] [--repo <repository>] [--workflows]
      Prints a token of the trislab-factory app for one repository (this one when --repo is left out): write access to
      contents, pull requests and issues, for an hour. --workflows adds the workflow files, and is refused in
      tl-product-ideas. The verifier's token is never printed: only `verify` makes it.
  python .factory/factory.py identity [<worktree>] [--workflows]
      Makes a worktree (this folder when left out) act as trislab-factory: its commits carry the app's name, and each push
      gets a fresh token. `session` does it by itself. --workflows lets its pushes change workflow files, and is refused
      in tl-product-ideas. Refused for a main clone.
  python .factory/factory.py gh <pr|issue|label> <action> ...
      Runs one writing `gh` command as trislab-factory: pr create|edit|ready|comment|close, issue
      create|edit|comment|close, label create. Reading stays with plain `gh`.
  python .factory/factory.py credential get
      git's credential helper of such a worktree. Not for a person.
  python .factory/factory.py tag <repository> <module>/v<x.y.z>[-rc.<n>] [--sha <commit>] [--dry-run]
      A module's release tag, made as trislab-factory on the merge commit of a merged pull request (main's head when --sha
      is left out). Refused when the pull request's checks were not green, the version is not higher than the last one or
      the tag is there, and for a module that release-please releases, which its release pull request tags.
  python .factory/factory.py update-from-template <repository> [--dry-run]
      Opens the next template update of one product repository as a pull request by trislab-factory: it makes a token with
      workflow rights for that repository only, clones it, runs its scripts/update-from-template.mjs (which waits for the
      canary), pushes the branch and opens the PR, with the label needs-agent when it has conflicts and with auto-merge
      when it is clean. Nothing happens when a PR of that release exists. Replaces the template-update workflow. A
      person or the factory lead runs it; --dry-run only says what it would open. Refused for tl-product-ideas.
  python .factory/factory.py verify <pr> [--repo <repository>]
      The independent check of a pull request, by the wave lead. Fills a folder outside the pull request, runs the verifier
      role in a session of its own, and after it has ended posts its verdict as the verifier app. After pass the factory app
      turns on auto-merge, in a repository with a merge queue and when no path of the pull request belongs to a person.
  python .factory/factory.py gates [--write]
      Reads the changed paths on its input, one a line (`gh pr diff <n> --name-only | python .factory/factory.py gates`),
      and names those that a person owns, from .factory/gates.yaml. Exit 1 when there is one: the pull request waits.
      --write generates .github/CODEOWNERS from gates.yaml; `check` fails when the two differ.
  python .factory/factory.py auto-merge
      Run by .github/workflows/auto-merge.yml of tl-product-ideas, from main's copy. Merges each open pull request of the
      factory that has a green `verifier` status from the verifier app, green CI, an up-to-date branch, a green main, no
      owned path and no changed go decision, score or priority, while FACTORY_AUTO_MERGE is `on`; then starts CI on main.
  python .factory/factory.py rollback <repository> [--dry-run]
      A person's way back: removes the rulesets that the repository's adoption added (named factory-...) and turns off
      the auto-merge of its open pull requests.

  python .factory/factory.py slot [take|release <worktree folder>]    the slots for heavy runs on this computer
"""
import argparse
import datetime as dt
import os
import re
import subprocess
import sys

HERE = os.path.dirname(os.path.abspath(__file__))


def root():
    """The repository's root, the same from staging and from its final place."""
    return subprocess.run(["git", "-C", HERE, "rev-parse", "--show-toplevel"], capture_output=True, text=True,
                          check=True).stdout.strip()


def cmd_metrics(args):
    import github_lib as G
    import log_lib as L
    import metrics_lib as M
    import waves_lib as W
    if args.until < args.since:
        sys.exit("--until is before --since")
    top, items, done = root(), [], set()
    if os.path.isfile(os.path.join(top, "scripts", "factory_lib.py")):  # only in tl-product-ideas, as long as v2 is there
        sys.path.insert(0, os.path.join(top, "scripts"))
        import factory_lib as F
        items, done = [i for _, plan in F.plans(top) for i in plan["items"]], F.done_steps(top)
    repo, workspace = W.here(HERE)
    conf = W.settings(HERE)
    repos = {w["repo"] for w in W.waves(conf, repo)}
    events = L.read(workspace, conf) if L.exists(workspace, conf) else None
    if events and repo != conf["headquarters"]:
        events = [e for e in events if e["repository"] == repo]
    try:
        text = M.measure(repos, items, done, events, conf, G.GitHub().pulls, args.since, args.until, args.usage)
    except RuntimeError as e:
        sys.exit(f"metrics: {e}")
    if not args.write:
        print(text)
        return
    with open(args.write, encoding="utf-8") as f:
        page = M.put(f.read(), text)
    with open(args.write, "w", encoding="utf-8", newline="\n") as f:
        f.write(page)
    print(f"written: {args.write}")


def cmd_read(args):
    import budget_lib as U
    import github_lib as G
    import run_lib as R
    import state_lib as S
    import waves_lib as W
    repo, workspace = W.here(HERE)
    conf = W.settings(HERE)
    try:
        chosen = W.waves(conf, repo, args.wave)
    except ValueError as e:
        sys.exit(str(e))
    gh, failed, used = G.GitHub(), False, U.today() if args.command == "next" else None
    for wave in chosen:
        plan, state = W.read(wave, workspace, gh)
        if state is None:
            print(f"{wave['name']}: no backlog in the v3 layout yet ({wave['repo']}/{wave['folder']})")
            continue
        failed = failed or bool(state["error"]) or any(u["state"] == S.UNKNOWN for u in state["units"])
        if args.command == "next":
            lines = S.next_lines(wave["name"], state, R.hold(workspace, conf, wave["name"], used))
        elif args.command == "conflicts":
            lines, _ = S.conflict_lines(wave["name"], plan, state)
        else:
            lines = S.board_lines(wave["name"], plan, state)
        print("\n".join(lines))
    sys.exit(1 if failed else 0)


class App:
    """The factory app's identity on this computer (D-59). Without its key everything goes on with the person's login,
    and says so."""

    def __init__(self):
        import key_lib as K
        import waves_lib as W
        self.conf = W.settings(HERE)
        repo, workspace = W.here(HERE)
        script = os.path.join(workspace, repo, ".factory", "factory.py")  # the main clone outlives a worktree
        main = os.path.exists(os.path.join(os.path.dirname(script), "identity_lib.py"))
        self.script = script if main else os.path.abspath(__file__)
        try:
            self.there = bool(K.read("trislab-factory"))
        except K.KeyStoreError:
            self.there = False
        if not self.there:
            print("no key of trislab-factory on this computer: this acts with your own GitHub login", file=sys.stderr)
        self._email = None

    def token(self, repo, workflows=False):
        import github_lib as G
        import key_lib as K
        import token_lib as T
        try:
            return T.mint(T.FACTORY, repo, self.conf, K.read, dt.datetime.now(dt.timezone.utc).timestamp(),
                          workflows=workflows)[0]
        except (T.TokenError, K.KeyStoreError) as e:
            raise G.GitHubError(f"no token of the factory app for {repo}: {e}") from None

    @property
    def email(self):
        import github_lib as G
        import identity_lib as I
        self._email = self._email or I.bot_email(G._gh)
        return self._email

    def github(self):
        import github_lib as G
        import identity_lib as I
        if not self.there:
            return G.GitHub()
        return G.GitHub(app=self.token, git_options=I.options(self.script, self.email))

    def setup(self, folder, workflows=False):
        import identity_lib as I
        I.setup(folder, self.script, self.email, workflows)


def cmd_identity(args):
    import github_lib as G
    import identity_lib as I
    import waves_lib as W
    try:
        app = App()
        if not app.there:
            sys.exit("identity: nothing changed")
        top = W.git(os.path.abspath(args.folder), "rev-parse", "--show-toplevel")
        if args.workflows and W.here(top)[0] == app.conf["headquarters"]:
            sys.exit("identity: the app never changes a workflow file here: a person does")
        app.setup(top, args.workflows)
    except (I.IdentityError, G.GitHubError, OSError) as e:
        sys.exit(f"identity: {e}")
    print(f"{top}: commits and pushes are trislab-factory's")


def cmd_credential(args):
    import github_lib as G
    import identity_lib as I
    try:
        workflows = subprocess.run(["git", "config", "--get", "factory.workflows"], capture_output=True,
                                   text=True).stdout.strip() == "true"
        asked = sys.stdin.read() if args.action == "get" else ""
        sys.stdout.write(I.credential(args.action, asked, workflows, lambda repo, w: App().token(repo, w)))
    except (G.GitHubError, OSError) as e:
        print(f"credential: {e}", file=sys.stderr)
        sys.stdout.write("quit=true\n")


def cmd_gh(rest):
    """Not through argparse: everything after `gh` is gh's."""
    import github_lib as G
    import identity_lib as I
    import waves_lib as W
    try:
        origin = I.repo_of("/".join(re.split(r"[/:]", W.git(".", "remote", "get-url", "origin").rstrip("/"))[-2:]))
        repo = I.gh_target(rest, origin)
        app = App()
        env = dict(os.environ, GH_TOKEN=app.token(repo)) if app.there else None
    except (I.IdentityError, G.GitHubError, OSError) as e:
        sys.exit(f"gh: {e}")
    sys.exit(subprocess.run(["gh", *rest], env=env).returncode)


def cmd_session(args):
    import budget_lib as U
    import builder_lib as B
    import github_lib as G
    import run_lib as R
    import waves_lib as W
    repo, workspace = W.here(HERE)
    conf, app, used = W.settings(HERE), App(), U.today()
    try:
        gh = app.github()
        seen = W.waves(conf, repo, args.wave)
        wave = seen[0] if args.wave else next(w for w in seen if w["repo"] == repo)
        plan, state = W.read(wave, workspace, gh)
        if state is None:
            sys.exit(f"{wave['name']}: no backlog in the v3 layout yet")
        held = None if args.resume else R.hold(workspace, conf, wave["name"], used)
        if held:
            sys.exit(f"session: nothing new starts: {held}")
        def identify(folder, task):
            paths = [line for line in task.splitlines() if "Allowed paths:" in line]
            app.setup(folder, wave["repo"] != conf["headquarters"] and any(".github/workflows" in x for x in paths))

        folder, _ = B.run(plan, state, wave, workspace, gh, args.step, args.item, args.topic, args.resume, args.type,
                          args.breaking, identify=identify if app.there else None)
    except (B.SessionError, G.GitHubError, ValueError, OSError) as e:
        sys.exit(f"session: {e}")
    try:
        R.log_limits(workspace, conf, used)
        R.log_start(workspace, conf, wave["repo"], args.step, args.item)
    except OSError as e:  # the builder is there; only the log is not
        print(f"not in the factory log: {e}")
    print("\n".join(B.commands(folder)))


def _wave(args):
    """(settings, workspace, GitHub, wave, plan, state) for a command about one wave: the named one, else this repository's."""
    import github_lib as G
    import waves_lib as W
    repo, workspace = W.here(HERE)
    conf, gh = W.settings(HERE), G.GitHub()
    seen = W.waves(conf, repo, args.wave)
    wave = seen[0] if args.wave else next(w for w in seen if w["repo"] == repo)
    plan, state = W.read(wave, workspace, gh)
    if state is None:
        raise ValueError(f"{wave['name']}: no backlog in the v3 layout yet")
    return conf, workspace, gh, wave, plan, state


def cmd_step_done(args):
    import finish_lib as F
    import github_lib as G
    try:
        conf, _, gh, wave, plan, state = _wave(args)
        why = F.step_open(plan, state, wave["repo"], args.step, conf["acceptance_check"], gh)
    except (F.FinishError, ValueError, OSError, G.GitHubError) as e:
        sys.exit(f"step-done: {e}")
    print("\n".join([f"{args.step} is not done:", *(f"  {w}" for w in why)]) if why else f"{args.step} is done")
    sys.exit(1 if why else 0)


def confirmed(milestone, wave):
    """Whether a person at a terminal types the milestone's name. An agent's command has no terminal to answer from."""
    if not sys.stdin.isatty():
        return False
    try:
        return input(f"You have tested {milestone} of {wave}. Type {milestone} to approve it: ").strip() == milestone
    except EOFError:
        return False


def cmd_uat(args):
    import finish_lib as F
    import github_lib as G
    if (args.reviews and args.action != "start" or args.fix and args.action != "reject"
            or args.dry_run and args.action == "approve"):
        sys.exit("uat: --reviews belongs to start, --fix to reject, and --dry-run to both of them")
    try:
        conf, workspace, gh, wave, plan, state = _wave(args)
        if args.action != "approve" and not args.dry_run:  # what a person approves stays a person's
            gh = App().github()
        if args.action == "start":
            text = ""
            if args.reviews:
                with open(args.reviews, encoding="utf-8") as f:
                    text = f.read()
            lines = F.start(plan, state, wave, args.milestone, text, conf, gh, args.dry_run)
        elif args.action == "reject":
            lines = F.reject(plan, state, wave, workspace, args.milestone, args.fix or [], conf, gh, args.dry_run)
        elif confirmed(args.milestone, wave["name"]):
            lines = F.approve(plan, state, wave, args.milestone, gh)
        else:
            sys.exit("uat: not approved. Only a person approves a milestone, in a terminal, by typing its name")
    except (F.FinishError, ValueError, OSError, G.GitHubError) as e:
        sys.exit(f"uat: {e}")
    print("\n".join(lines))


def cmd_start(args):
    import github_lib as G
    import start_lib
    import waves_lib as W
    repo, workspace = W.here(HERE)
    conf = W.settings(HERE)
    if repo != conf["headquarters"]:
        sys.exit(f"start runs in {conf['headquarters']}; here a wave is started with: claude --agent wave-lead")
    sys.path.insert(0, os.path.join(root(), "scripts"))
    import workspace_lib  # the cleanup after a merge is still v2's
    try:
        failed = start_lib.start(conf, workspace, G.GitHub(), args.waves, dry=args.dry_run,
                                 clean=lambda remove: workspace_lib.worktrees(workspace, remove=remove, merged=True)[0])
    except (ValueError, OSError) as e:
        sys.exit(f"start: {e}")
    sys.exit(1 if failed else 0)


def cmd_stop(args):
    import github_lib as G
    import inbox_lib
    import log_lib as L
    import waves_lib as W
    repo, workspace = W.here(HERE)
    conf = W.settings(HERE)
    if args.all and args.wave:
        sys.exit("stop --all is for every repository: it takes no wave")
    if args.all:
        lines, failed = inbox_lib.stop_all(conf, G.GitHub())
        print("\n".join(lines))
        try:
            L.write(workspace, conf, "stop", conf["headquarters"], cause="kill switch" + (", not complete" if failed else ""))
        except OSError as e:
            print(f"not in the factory log: {e}")
        sys.exit(1 if failed else 0)
    try:
        for wave in W.waves(conf, repo, args.wave):
            L.stop(workspace, conf, wave["name"])
            L.write(workspace, conf, "stop", wave["repo"], cause=f"a person stopped the wave {wave['name']}")
            print(f"{wave['name']}: nothing new starts; what runs finishes. `start {wave['name']}` goes on")
    except (ValueError, OSError) as e:
        sys.exit(f"stop: {e}")


def cmd_inbox(args):
    import github_lib as G
    import inbox_lib
    import waves_lib as W
    lines, failed = inbox_lib.inbox(W.settings(HERE), G.GitHub())
    print("\n".join(lines))
    sys.exit(1 if failed else 0)


def cmd_breaker(args):
    import builder_lib as B
    import github_lib as G
    import run_lib as R
    import waves_lib as W
    repo, workspace = W.here(HERE)
    conf, gh, failed = W.settings(HERE), G.GitHub() if args.dry_run else App().github(), False
    if bool(args.step) != bool(args.cause) or args.item and not args.step or args.step and not args.wave:
        sys.exit("breaker: to stop one item, give its wave, --step and --cause")
    try:
        for wave in W.waves(conf, repo, args.wave):
            _, state = W.read(wave, workspace, gh)
            if state is None or state["error"]:
                print(f"{wave['name']}: " + (f"unknown: {state['error']}" if state else "no backlog in the v3 layout yet"))
                failed = failed or bool(state or args.step)
                continue
            if not args.step:
                print("\n".join([wave["name"], *R.breaker(workspace, conf, wave["repo"], state, gh, args.dry_run)]))
                continue
            unit = B.find(state, args.step, args.item)
            if unit["stopped"]:
                print(f"{args.step}: stopped already, #{unit['stopped']}")
            else:
                print(f"{args.step}: " + ("would stop" if args.dry_run else
                                          f"stopped: {R.trip(workspace, conf, wave['repo'], unit, args.cause, gh)}"))
    except (B.SessionError, ValueError, OSError, G.GitHubError) as e:
        sys.exit(f"breaker: {e}")
    sys.exit(1 if failed else 0)


def cmd_log(args):
    import log_lib as L
    import waves_lib as W
    repo, workspace = W.here(HERE)
    conf = W.settings(HERE)
    if args.action == "show":
        print("\n".join(L.lines(L.read(workspace, conf)[-20:]) or ["the factory log is empty"]))
        return
    if not args.event or not args.cause:
        sys.exit("log add needs an event and --cause")
    try:
        L.write(workspace, conf, args.event, args.repo or repo, args.step, args.cause)
    except (ValueError, OSError) as e:
        sys.exit(f"log: {e}")


def cmd_slot(args):
    import slot_lib as L
    import waves_lib as W
    _, workspace = W.here(HERE)
    count = W.settings(HERE)["slots"]
    if args.action == "status":
        print("\n".join(L.status(workspace, count)))
    elif not args.name:
        sys.exit(f"slot {args.action} needs a name: the worktree folder")
    elif args.action == "take":
        line, ok = L.take(workspace, count, args.name)
        print(line)
        sys.exit(0 if ok else 1)
    else:
        print(L.release(workspace, count, args.name))


def cmd_check(args):
    import check_lib as C
    import github_lib as G
    import public_lib
    import waves_lib as W
    if args.public and args.pr:
        sys.exit("check: --public reads this branch, not a pull request: use them one after the other")
    repo, workspace = W.here(HERE)
    conf, top, person = W.settings(HERE), root(), []
    home = repo == conf["headquarters"]
    try:
        if args.public:
            clone, ref = (top, "HEAD") if home else (os.path.join(workspace, conf["headquarters"]), "origin/main")
            if not home:
                W.git(clone, "fetch", "-q", "origin", "main")
            # in the headquarters only the backlogs of products without a repository move to a public one
            folders = [f for f in C.folders(top, conf, repo) if f != W.PLAN] if home else [W.PLAN]
            seen, bad = [f"{f} has no private data" for f in folders] or ["no backlog here becomes public"], []
            for f in folders:
                bad += public_lib.check(top, f, C.base_of(top), public_lib.load(clone, ref, None if home else repo, f))
        else:
            private = public_lib.load(top, "HEAD") if home else None
            pull = G.GitHub().pull(repo, args.pr) if args.pr else None
            seen, bad, person = C.run(top, conf, repo, pull, (lambda text: public_lib.find(text, private)) if home else None,
                                        os.path.join(HERE, "gates.yaml"))
    except (ValueError, OSError, subprocess.TimeoutExpired, G.GitHubError) as e:
        sys.exit(f"check: {e}")
    print("\n".join(bad + [f"a person decides: {p}" for p in person]
                    + ([f"check: {len(bad)} problems"] if bad else [f"check: ok ({'; '.join(seen)})"])))
    sys.exit(1 if bad else 0)


def _denied(clone):
    """Finds our private data in a text that becomes public, from the merged records in a clone of the headquarters."""
    import public_lib
    private = public_lib.load(clone, "origin/main")
    return lambda text: public_lib.find(text, private)


def cmd_digest(args):
    import digest_lib as D
    import finish_lib as F
    import github_lib as G
    import plan_lib as P
    import waves_lib as W
    repo, workspace = W.here(HERE)
    conf, top, gh = W.settings(HERE), root(), G.GitHub()
    if repo != conf["headquarters"]:
        sys.exit(f"digest runs in {conf['headquarters']}, where the decisions are")
    waves = {w["repo"]: w for w in W.waves(conf, repo) if w["repo"] != repo}
    if args.write and args.write not in waves:
        sys.exit(f"digest: no repository {args.write}; there are: {', '.join(waves)}")
    try:
        W.git(top, "fetch", "-q", "origin", "main")
        entries = D.decisions(P.read_ref(top, "origin/main", D.DECISIONS), _denied(top))
        lines = D.write(waves[args.write], workspace, gh, entries) if args.write else D.show(
            waves.values(), workspace, gh, entries)
    except (D.DigestError, F.FinishError, ValueError, OSError, subprocess.TimeoutExpired, G.GitHubError) as e:
        sys.exit(f"digest: {e}")
    print("\n".join(lines))


def cmd_request(args):
    import github_lib as G
    import request_lib
    import waves_lib as W
    try:
        conf, workspace, gh, wave, plan, state = _wave(args)
        if state["error"]:
            raise ValueError(state["error"])
        home = os.path.join(workspace, conf["headquarters"])
        W.git(home, "fetch", "-q", "origin", "main")
        lines = request_lib.run(plan, wave, conf, gh, args.repo, args.need, args.target, _denied(home), args.dry_run)
    except (request_lib.RequestError, ValueError, OSError, subprocess.TimeoutExpired, G.GitHubError) as e:
        sys.exit(f"request: {e}")
    print("\n".join(lines))


def cmd_deps(args):
    import deps_lib as D
    import github_lib as G
    import waves_lib as W
    conf, top = W.settings(HERE), root()
    today, days = dt.datetime.now(dt.timezone.utc).date(), conf["deps_min_age_days"]
    try:
        if args.write and W.git(top, "branch", "--show-current") in ("", "main"):
            sys.exit("deps: --write changes files: run it in the worktree of the step")
        rows, by_hand, failed = D.plan(top, D.Registry(conf, G.GitHub()), today, days)
        if args.write:
            D.write(top, rows)
    except (D.DepsError, OSError, subprocess.TimeoutExpired) as e:
        sys.exit(f"deps: {e}")
    print("\n".join(D.lines(rows, by_hand, today - dt.timedelta(days=days), args.write)))
    sys.exit(1 if failed else 0)


def cmd_key(args):
    import key_lib as K
    try:
        if args.action == "store":
            if not args.app or not args.file:
                sys.exit("key store needs the app and its .pem file")
            K.store(args.app, args.file)
            print(f"the key of {args.app} is stored and reads back the same. Now delete {args.file}, also from the recycle bin")
            return
        lines, good = K.status(dt.datetime.now(dt.timezone.utc))
    except K.KeyStoreError as e:
        sys.exit(str(e))
    print("\n".join(lines))
    sys.exit(0 if good else 1)


def cmd_token(args):
    import key_lib as K
    import token_lib as T
    import waves_lib as W
    repo, _ = W.here(HERE)
    conf = W.settings(HERE)
    app = T.VERIFIER if args.app == "verifier" else T.FACTORY
    try:
        token, _ = T.mint(app, args.repo or repo, conf, K.read, dt.datetime.now(dt.timezone.utc).timestamp(),
                          workflows=args.workflows)
    except (T.TokenError, K.KeyStoreError) as e:
        sys.exit(f"token: {e}")
    print(token)


def cmd_tag(args):
    import github_lib as G
    import tag_lib
    try:
        app = App()
        if not app.there:
            sys.exit("tag: not made. Only the factory app tags, never a person's login")
        lines = tag_lib.make(args.repo, args.name, app.github(), args.sha, args.dry_run)
    except (tag_lib.TagError, G.GitHubError, ValueError) as e:
        sys.exit(f"tag: {e}")
    print("\n".join(lines))


def cmd_update_from_template(args):
    import key_lib as K
    import token_lib as T
    import update_lib as U
    import waves_lib as W
    conf = W.settings(HERE)
    try:
        token, _ = T.mint(T.FACTORY, args.repo, conf, K.read, dt.datetime.now(dt.timezone.utc).timestamp(),
                          workflows=True)
        lines = U.update(args.repo, token, args.dry_run)
    except (T.TokenError, K.KeyStoreError, U.UpdateError) as e:
        sys.exit(f"update-from-template: {e}")
    print("\n".join(lines))


def cmd_verify(args):
    import github_lib as G
    import key_lib as K
    import token_lib as T
    import verify_lib as V
    import waves_lib as W
    repo, workspace = W.here(HERE)
    conf = W.settings(HERE)
    try:
        lines, ok = V.verify(args.repo or repo, args.pr, conf, G.GitHub(), workspace,
                             dt.datetime.now(dt.timezone.utc).timestamp(), K.read)
    except (V.VerifyError, T.TokenError, K.KeyStoreError, G.GitHubError, OSError, subprocess.SubprocessError) as e:
        sys.exit(f"verify: {e}")
    print("\n".join(lines))
    sys.exit(0 if ok else 1)


def cmd_gates(args):
    import gates_lib
    import github_lib as G
    path = os.path.join(HERE, "gates.yaml")
    try:
        with open(path, encoding="utf-8") as f:
            team, entries = gates_lib.load(f.read())
        if args.write:
            target = os.path.join(root(), ".github", "CODEOWNERS")
            os.makedirs(os.path.dirname(target), exist_ok=True)
            with open(target, "w", encoding="utf-8", newline="\n") as f:
                f.write(gates_lib.codeowners(team, entries, G.ORG))
            print(f"{target}: {len(entries)} owned paths")
            return
    except (ValueError, OSError) as e:
        sys.exit(f"gates: {e}")
    lines = gates_lib.report(entries, [x.strip() for x in sys.stdin.read().splitlines() if x.strip()])
    print("\n".join(lines) if lines else "gates: no path of a person is touched")
    sys.exit(1 if lines else 0)


def cmd_auto_merge(args):
    import automerge_lib
    import gates_lib
    import github_lib as G
    import waves_lib as W
    repo, _ = W.here(HERE)
    conf = W.settings(HERE)
    if repo != conf["headquarters"]:
        sys.exit(f"auto-merge runs in {conf['headquarters']}; other repositories use the merge queue")
    try:
        with open(os.path.join(HERE, "gates.yaml"), encoding="utf-8") as f:
            entries = gates_lib.load(f.read())[1]
        lines, failed = automerge_lib.auto_merge(repo, conf, G.GitHub(), root(), entries)
    except (ValueError, OSError, subprocess.SubprocessError, G.GitHubError) as e:
        sys.exit(f"auto-merge: {e}")
    print("\n".join(lines))
    sys.exit(1 if failed else 0)


def cmd_rollback(args):
    import github_lib as G
    import rollback_lib
    import waves_lib as W
    lines, failed = rollback_lib.rollback(args.repo, W.settings(HERE), G.GitHub(), args.dry_run)
    print("\n".join(lines))
    sys.exit(1 if failed else 0)


def main(argv=None):
    parser = argparse.ArgumentParser(prog="factory", description=__doc__,
                                     formatter_class=argparse.RawDescriptionHelpFormatter)
    commands = parser.add_subparsers(dest="command", required=True)
    m = commands.add_parser("metrics", help="delivery metrics from GitHub's history")
    m.add_argument("--since", type=dt.date.fromisoformat, required=True)
    m.add_argument("--until", type=dt.date.fromisoformat, default=dt.datetime.now(dt.timezone.utc).date())
    m.add_argument("--usage")
    m.add_argument("--write")
    m.set_defaults(run=cmd_metrics)
    for name, text in (("next", "what can start now"), ("conflicts", "open steps whose paths overlap"),
                       ("board", "every step with its state")):
        c = commands.add_parser(name, help=text)
        c.add_argument("wave", nargs="?")
        c.set_defaults(run=cmd_read)
    s = commands.add_parser("session", help="start a builder on a step, or continue it")
    s.add_argument("step")
    s.add_argument("--item")
    s.add_argument("--topic")
    s.add_argument("--wave")
    s.add_argument("--type", default="feat")
    s.add_argument("--breaking", action="store_true")
    s.add_argument("--resume", action="store_true")
    s.set_defaults(run=cmd_session)
    a = commands.add_parser("start", help="clean up, show what waits and what is ready, and start waves")
    a.add_argument("waves", nargs="*")
    a.add_argument("--dry-run", action="store_true")
    a.set_defaults(run=cmd_start)
    commands.add_parser("inbox", help="everything that waits for a person").set_defaults(run=cmd_inbox)
    x = commands.add_parser("stop", help="start nothing new, or with --all merge nothing by itself")
    x.add_argument("wave", nargs="?")
    x.add_argument("--all", action="store_true")
    x.set_defaults(run=cmd_stop)
    b = commands.add_parser("breaker", help="stop the items that failed too often")
    b.add_argument("wave", nargs="?")
    b.add_argument("--step")
    b.add_argument("--item")
    b.add_argument("--cause")
    b.add_argument("--dry-run", action="store_true")
    b.set_defaults(run=cmd_breaker)
    g = commands.add_parser("log", help="the factory log")
    g.add_argument("action", nargs="?", choices=("show", "add"), default="show")
    g.add_argument("event", nargs="?")
    g.add_argument("--cause")
    g.add_argument("--repo")
    g.add_argument("--step")
    g.set_defaults(run=cmd_log)
    d = commands.add_parser("step-done", help="whether a step is done, and what is missing")
    d.add_argument("step")
    d.add_argument("--wave")
    d.set_defaults(run=cmd_step_done)
    u = commands.add_parser("uat", help="hand a built milestone to a person, approve it or reject it")
    u.add_argument("action", choices=("start", "approve", "reject"))
    u.add_argument("milestone")
    u.add_argument("--wave")
    u.add_argument("--reviews")
    u.add_argument("--fix", nargs=2, action="append", metavar=("STEP", "TEXT"))
    u.add_argument("--dry-run", action="store_true")
    u.set_defaults(run=cmd_uat)
    c = commands.add_parser("check", help="the backlog, the acceptance workflows, a pull request; --public: private data")
    c.add_argument("--pr", type=int)
    c.add_argument("--public", action="store_true")
    c.set_defaults(run=cmd_check)
    i = commands.add_parser("digest", help="the decisions digest of the other repositories")
    i.add_argument("--write", metavar="REPOSITORY")
    i.set_defaults(run=cmd_digest)
    r = commands.add_parser("request", help="ask another repository for work")
    r.add_argument("repo")
    r.add_argument("need")
    r.add_argument("--for", dest="target", required=True, metavar="STEP_OR_MILESTONE")
    r.add_argument("--wave")
    r.add_argument("--dry-run", action="store_true")
    r.set_defaults(run=cmd_request)
    e = commands.add_parser("deps", help="the latest release of every dependency that is old enough")
    e.add_argument("--write", action="store_true")
    e.set_defaults(run=cmd_deps)
    k = commands.add_parser("key", help="the keys of the two GitHub Apps")
    k.add_argument("action", nargs="?", choices=("status", "store"), default="status")
    k.add_argument("app", nargs="?", choices=("trislab-factory", "trislab-verifier"))
    k.add_argument("file", nargs="?")
    k.set_defaults(run=cmd_key)
    o = commands.add_parser("token", help="a token of the factory app for one repository")
    o.add_argument("app", nargs="?", choices=("factory", "verifier"), default="factory")
    o.add_argument("--repo")
    o.add_argument("--workflows", action="store_true")
    o.set_defaults(run=cmd_token)
    i = commands.add_parser("identity", help="make a worktree act as the factory app")
    i.add_argument("folder", nargs="?", default=".")
    i.add_argument("--workflows", action="store_true")
    i.set_defaults(run=cmd_identity)
    c = commands.add_parser("credential", help="git's credential helper of such a worktree")
    c.add_argument("action")
    c.set_defaults(run=cmd_credential)
    commands.add_parser("gh", help="a writing gh command as the factory app: gh pr|issue|label ...")
    g = commands.add_parser("tag", help="a module's release tag, made by the factory app")
    g.add_argument("repo")
    g.add_argument("name")
    g.add_argument("--sha")
    g.add_argument("--dry-run", action="store_true")
    g.set_defaults(run=cmd_tag)
    u2 = commands.add_parser("update-from-template", help="open the next template update of a product repository")
    u2.add_argument("repo")
    u2.add_argument("--dry-run", action="store_true")
    u2.set_defaults(run=cmd_update_from_template)
    v = commands.add_parser("verify", help="the independent check of a pull request")
    v.add_argument("pr", type=int)
    v.add_argument("--repo")
    v.set_defaults(run=cmd_verify)
    h = commands.add_parser("gates", help="which paths belong to a person")
    h.add_argument("--write", action="store_true")
    h.set_defaults(run=cmd_gates)
    commands.add_parser("auto-merge", help="merge the pull requests that nothing speaks against").set_defaults(
        run=cmd_auto_merge)
    w = commands.add_parser("rollback", help="remove the rulesets that an adoption added")
    w.add_argument("repo")
    w.add_argument("--dry-run", action="store_true")
    w.set_defaults(run=cmd_rollback)
    t = commands.add_parser("slot", help="the slots for heavy runs")
    t.add_argument("action", nargs="?", choices=("status", "take", "release"), default="status")
    t.add_argument("name", nargs="?")
    t.set_defaults(run=cmd_slot)
    argv = sys.argv[1:] if argv is None else argv
    if argv[:1] == ["gh"]:
        cmd_gh(argv[1:])
    args = parser.parse_args(argv)
    args.run(args)


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    main()
