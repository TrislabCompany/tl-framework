---
# Generated from `tl-product-ideas` (.claude/skills/next-step/SKILL.md), do not edit here.
name: next-step
description: Start the ready steps of a wave and bring their pull requests to the merge — read what is ready, start builders up to the free slots, have each pull request verified, and start a fix builder where one failed. Use when the wave lead looks for work, or when the user asks what is next or wants a step started.
---

# next-step

Run by the **wave lead**. The commands are `python .factory/factory.py <command>`, shown here as `factory <command>`.

## 1. Choose

1. `factory next <wave>` lists what is ready, what runs, and why the rest waits. Start only what it lists as ready.
2. Take P0 before P1, then the step that the most other steps need. Start items that were cut off (`factory session <step> --resume`) before new ones.
3. Start as many as there are free slots (`factory slot`), and at most four builders. More only wait for each other.

When nothing is ready, go back to the wave lead's loop: a spec, UAT, or stop.

## 2. Start

1. `factory session <step>`, with `--item <id>` for one item of a step. It makes the worktree, `TASK.md` and the draft pull request. Use `--type` when the change is not a feature (`fix`, `docs`, `refactor`, …), and `--breaking` when a contract breaks.
2. Start a `builder` teammate with the name and the prompt that it prints, unchanged.

If it refuses, read why. Do not make the worktree by hand.

## 3. Verify

When a builder reports and CI is green:

1. `factory verify <pr>`. Only you run it, never the builder. It starts the verifier in a session of its own and posts the verdict.
2. **Green:** there is nothing to do. The pull request merges by itself, or waits for a person where one owns a path.
3. **Red:** go to 4.

A new commit needs a new verdict: run it again after every push.

## 4. When something failed

This is for red CI, a red verdict, a merge conflict, or a pull request that the merge queue dropped.

1. `factory breaker <wave>`. It counts the failures, and after too many it stops the item with a `blocked` issue. A stopped item stays stopped until a person closes the issue; go on with steps that do not need it.
2. Otherwise `factory session <step> --resume`, with `--item <id>` for an item, and start a **new** builder on that worktree. Add to its prompt only the blocking findings or the failing check with its link.
3. When a builder says that it cannot finish: `factory breaker <wave> --step <id> --cause "<why>"`.

Do not argue with the verdict, and do not ask the verifier again without a change. If a finding is wrong because the spec is, see `milestone-spec`.

When `main` is red, nothing merges. The fix goes before every other step.

A session cut off by a used-up subscription window has not failed: resume it after the reset.

## 5. After a merge

`factory next <wave>` again. For the last pull request of a step, `factory step-done <step>` says whether the step counts as done, and what is missing if not.
