---
milestone: m3
title: Framework index for AI agents
steps: [0.2.10, 0.2.11]
fixes: []
decisions: [ADR-012]
---

# M3 Framework index for AI agents

## Summary

After it, an AI agent in a product lists what the framework already has before it builds, and the list cannot go out of date unnoticed.

- **Scope:** steps 0.2.10 and 0.2.11.
- **Not in it:** updating existing prototypes and products' own indexes.
- **Data model changes:** none
- **Contracts:** none

## Acceptance scenarios

| Step | Scenario |
| --- | --- |
| 0.2.10 | A new prototype has an index that passes its own check and links to the framework's |
| 0.2.11 | A pull request with a stale module list fails `ci / ci` |

## What to test at UAT

- [ ] After a release, create a prototype and ask an agent for a feature the framework already has: it names it instead of building it

## Open questions

TBD
