---
# Generated from `tl-product-ideas` (.claude/skills/finish-step/SKILL.md), do not edit here.
name: finish-step
description: Finish the work of a builder — check it against TASK.md, run the precheck, the tests and the pre-check reviewers, mark the draft pull request as ready with a link to its CI run, and report in one line. Use when the build of a step or item is done, or after a fix on its worktree.
---

# finish-step

Run by the **builder** in its worktree.

1. **Compare with `TASK.md`.** Every point of Done when holds and has a test. `git diff --stat origin/main...HEAD` shows only allowed paths. In a product repository, what a user can see is also in `docs/product/`.
2. **Merge `origin/main`** into the branch. Generated files are generated again, never merged by hand.
3. **Run the checks, in this order:** the precheck that `AGENTS.md` names, then the tests that `TASK.md` and your change call for, with a slot for a heavy run. Fix every failure, also an older one in a file you touched.
4. **Run the pre-check reviewers that this repository has** (`code-reviewer`, `architecture-guard`, `iac-reviewer`) on the diff, as subagents. Fix each finding that is real, then run the precheck again. Where there is none, read the diff yourself against the rules in `.claude/rules/`.
5. **Push.** The pull request keeps its title, its `Step:` line and the task in its text: the checks read them.
6. **Mark it as ready** (`python .factory/factory.py gh pr ready <n>`; every write to the pull request goes through `factory gh`), and wait for CI with `gh pr checks <n> --watch` in the background, never with `sleep`. Fix a red check and push again. One check is not yours: `verify-gate` is red until the verifier has answered.
7. **Add the evidence** to the text of the pull request, above the task: `Evidence: <link to the CI run>`. Its summary shows the tests and, for a change of a screen, the screenshots. Without a run to link to, the step is not finished.
8. **Release the slot**, if you hold one.
9. **Report one line** to the lead: the step, the pull request, Done when yes or no. With "no", add what is missing. Then stop.

Never merge, never turn on auto-merge, and never start the verifier. No AI attribution in the commits or the pull request.

**After a merge** there is nothing for a builder to do: the state is read from GitHub, and `factory start` removes the worktree.
