---
milestone: m2
title: Payments, chat, tickets, presentation pages and own code
steps: [0.2.5, 0.2.6, 0.2.7, 0.2.8]
fixes: []
decisions: [ADR-002, ADR-007, ADR-011, ADR-015, ADR-009]
---

# M2 Payments, chat, tickets, presentation pages and own code

## Summary

After it, a tenant signs up and pays in test mode, chat and issue tracking are packages, a product has the parts of a public page, and the framework holds only own code.

- **Scope:** steps 0.2.5 to 0.2.8.
- **Not in it:** the starters' own parts.
- **Data model changes:** those of payments, chat and issue tracking.
- **Contracts:** none

## Acceptance scenarios

| Step | Scenario |
| --- | --- |
| 0.2.5 | A new tenant signs up and pays in test mode |
| 0.2.6 | Two users chat, and one opens and closes a ticket |
| 0.2.7 | The sections render to static HTML |
| 0.2.8 | The check finds no derived code |

## What to test at UAT

- [ ] Sign up a tenant and pay in test mode
- [ ] Use chat and issue tracking

## Open questions

TBD
