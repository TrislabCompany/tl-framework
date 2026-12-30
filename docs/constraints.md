# Constraints

What every change to the framework has to stay within. This page only points to the rules and files that hold the
detail; where it disagrees with one of them, they are right.

## Security

- The security model (sign-in, permissions, tokens, BFF, service accounts, product admin):
  [`security.md`](../.claude/rules/security.md).
- Tenant isolation is on by default: [`database.md`](../.claude/rules/database.md).
- The endpoint-authorization test and the ZAP scan on every pull request: [`tests/security`](../tests/security/README.md).
- The repository is public: no secrets, customer names, prices or internal URLs.

## Privacy

- What is never logged, and the redaction of logs and traces: [`logging.md`](../.claude/rules/logging.md).
- A meter or trace tag never holds an e-mail address, a name or an address.

## Cost

- The framework runs no environment of its own; what a product runs costs is decided in the product.
- GitHub Packages limits data transfer, so prereleases of pull requests are kept short-lived:
  [`packages.md`](packages.md), section 3.

## Performance budgets

- The budgets per endpoint are the thresholds in `tests/perf/smoke.js` (every pull request) and `tests/perf/load.js`
  (every night): [`tests/perf`](../tests/perf/README.md). A missed budget fails the run.
- The first-screen texts of a front end have a byte budget:
  [`localization.md`](../.claude/rules/localization.md).

## Accessibility

- WCAG 2.2 AA for every component of `framework-ui`, contrast included, checked with axe in Chromium:
  [`framework-ui`](../packages/framework-ui/README.md).

## Supported versions

| What | Version | Set in |
| --- | --- | --- |
| .NET | 11 | `global.json`, `src/Directory.Build.props` |
| Node.js | 24 | `.github/workflows/` |
| React | 19 | `packages/framework-ui/package.json` |
| PostgreSQL | 17 | `src/Tests/TestHost/compose.yaml` |

Until the first product is in production, breaking changes are allowed
([`AGENTS.md`](../AGENTS.md#development-mode-breaking-changes-are-allowed)).
