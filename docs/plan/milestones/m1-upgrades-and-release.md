---
milestone: m1
title: Upgrades by agents, the next features and their release
steps: [0.2.1, 0.2.2, 0.2.3, 0.2.4]
fixes: []
decisions: [D-39, D-45, D-53]
---

# M1 Upgrades by agents, the next features and their release

## Summary

After it, a framework release reaches the starters by agents, and it holds document exports and party memberships.

- **Scope:** steps 0.2.1 to 0.2.4.
- **Not in it:** what waits for the release (M2); the starters' own parts.
- **Data model changes:** party memberships.
- **Contracts:** none

## Acceptance scenarios

| Step | Scenario |
| --- | --- |
| 0.2.1 | A release that would break a starter's upgrade is blocked |
| 0.2.2 | A report is exported as PDF and as a spreadsheet |
| 0.2.3 | A user's parties are listed |
| 0.2.4 | Both starters are green on the release |

## What to test at UAT

- [ ] Upgrade a starter to the release and start it
- [ ] Export a report as PDF and as a spreadsheet

## Open questions

0.2.2 and 0.2.3 are built in the framework only once three products need them (decisions D-45, D-53). Whether they stay in this milestone before that is for the person who approves it.
