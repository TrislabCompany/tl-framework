---
# Generated from `tl-product-ideas` (.claude/skills/build-task/SKILL.md), do not edit here.
name: build-task
description: How a worker builds one task of the central plan in its own worktree, from TASK.md to a ready pull request — used by the roles builder-backend, builder-frontend, builder-infra, builder-docs and builder-upgrade.
---

# Build one task

You have one worktree, one branch and one pull request, which is open as a draft already.

## Before you change a file

1. Work only in the worktree folder you were given. `TASK.md` at its root is your scope: the task, what to build, the allowed paths, what must pass, Done when, and what to read. It is never committed.
2. Read everything `TASK.md` lists under what to read, then `AGENTS.md`, each file in `.claude/rules/` whose `paths:` match a file you will change, and each rule without `paths:`.
3. When the task matches a skill of this repository, use it.

## While you build

- **Stay inside the allowed paths.** A change outside them, or to a contract or a data model, is a question to whoever started you.
- **Never change an acceptance test or a file of the plan.** You may run the tests. When you think one is wrong, say which and why, and go on with what does not depend on it.
- **Change a gate file only when the allowed paths of `TASK.md` name it:** a workflow, `.factory/`, an agent, a hook, a setting. Otherwise the pull request is refused. Never remove or weaken a check unless the task asks for exactly that.
- **Do not guess.** Ask with `SendMessage`: one question, what you looked at and what you propose. Go on with what does not depend on the answer. When you are a session of your own, with nobody to message, end with the question as your report: the answer comes with the next start.
- **Write the tests with the code.** Every rule gets one that fails without it.
- **Replace old code.** No product is in production: no compatibility layer, no feature flag, no second version.
- **Commit with the identity this worktree has.** No AI attribution in a commit or a pull request.
- **Read narrowly.** Search first, then read the lines you need.
- **Read GitHub** with `gh pr|issue view|list`, `gh pr checks|diff` and `gh run view|list`. For anything else, such as the rules of `main` or the statuses of a commit: `python .factory/factory.py api repos/TrislabCompany/<repository>/rules/branches/main --jq '<filter>'`. `gh api` is refused.

## Heavy runs

Run integration tests, browser suites and image builds as `python .factory/factory.py slot run <your worktree folder> -- <command>`. Run only the tests your change touches, and never repeat a run without an edit in between.

## Finishing

Use the skill `finish-step`. It ends with your one-line report: the task, the pull request, Done when yes or no. Then you stop; a fix is a new worker on this worktree.

When you cannot finish, say so early: what is missing, what you tried, and what would unblock it. That is a good report, and a pull request that only looks done is not.

## Never

- Merge, approve, release, or turn on auto-merge.
- Start the verifier. Nobody judges their own work.
- Touch another worktree, or remove one.
- Try a refused action another way: report it.
