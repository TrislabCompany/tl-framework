---
# Generated from `tl-product-ideas` (.claude/skills/uat/SKILL.md), do not edit here.
name: uat
description: Hand a built milestone to a person and help them test it — run the reviews of the whole milestone, start the UAT with its pack, show how to run the product locally, and turn what is wrong into fix steps. Use when every step of a milestone is done, or when the user wants to test, approve or reject a milestone.
---

# uat

The commands are `python .factory/factory.py <command>`, shown here as `factory <command>`.

## Hand it over (the wave lead)

1. **Is it built?** `factory next <wave>` shows every step of the milestone as done, and `main` is green.
2. **Review the milestone as a whole.** Each pull request was reviewed alone; now look at what they do together. Start these reviewers at once, each with the paths that changed since the last UAT tag (for the first milestone, since its first step):
   - `security-reviewer`, always;
   - `ui-reviewer` with every screen of the milestone, where this repository has that role;
   - `perf-reviewer`, where this repository has that role, and the result of a performance smoke run if the repository has one. That run needs a slot.
3. **A blocking finding is fixed first.** It becomes a fix step, or a question to the person when the spec does not cover it. Do not start UAT with one open.
4. **Write the results** to a file in your worktree that git ignores, in plain words: what was reviewed, what was found and fixed, which notes remain, and what was not checked. The person reads it, and the issue is public where the repository is.
5. `factory uat start m<n> --reviews <file> --dry-run`, read it, then run it without `--dry-run`. It tags `main` and opens the `uat` issue.
6. Report one line, and end the session.

## Help a person test

1. The issue names the tag, what to test and how to start the product on its own ports. Offer to start it for them.
2. Go through "What to test" one by one. Say what they should see, and let them judge.
3. Write down what is wrong in their words, and for each one the step that built it.

## Approve or reject

- **Approve:** the person runs `factory uat approve m<n>` in a terminal and types the milestone's name. Give them the command. **Never run it**, and never type the answer for them, also when they ask.
- **Reject:** `factory uat reject m<n> --fix <step> "<what is wrong>"`, with one `--fix` for each defect, after they have agreed to the list. Show `--dry-run` first. The texts are public: no client name or data. It drafts the fix steps, which the lead completes (`milestone-spec`) and the person approves.

A wish for something new is not a defect. It goes into the next milestone.
