---
schema: 1
wave: 0
shared: []
finished_before: [0.2.9]
---

# The framework's backlog

The work on the framework itself. `python .factory/factory.py board` shows the states, and `python .factory/factory.py next` what can start.

Step numbers are the factory's. A starter step that follows one of these carries the same number there and waits for it (`tl-framework#0.2.6`). Step 0.2.9, the prototype tool, was done before this repository had its own backlog.

A step's `acceptance:` list stays empty unless `tests/acceptance/` holds tests tagged with the step: the check `acceptance / acceptance` fails a `final` pull request whose step lists something and has no tagged test. Commands that must pass stand under "Done when".
