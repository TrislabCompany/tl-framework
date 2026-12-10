# Local ports

This repository opens ports on a developer's machine for the test host (`src/Tests/TestHost`), with its
Postgres and storage, and for the browser tests of the npm packages (`packages/`). They are in
[`ports.json`](../ports.json) at the repository root, so that they run next to everything else on the same machine.

## The block

The framework has block 9. Block `n` owns the host ports `20000 + 100n` to `20099 + 100n`, here 20900 to 20999.
A service has the same position in the block in every Trislab repository.

| Service | Port | Position | Set in |
| --- | --- | --- | --- |
| The test host (`app`) | <http://localhost:20900> | 0 | `compose.yaml` (`TEST_HOST_PORT`), `Properties/launchSettings.json`, `appsettings.json` (`OriginOptions`), `appsettings.Development.json` (`FrontendOptions`), `tests/perf/lib.js`, `.github/workflows/security-scan.yml`; `scripts/test-host.ps1` reads `ports.json` |
| Postgres (`postgres`) | 20922 | 22 | `compose.yaml`, `appsettings.Development.json` (`DatabaseOptions`) |
| File storage (`storage`) | <http://localhost:20912> | 12 | `compose.yaml`, `appsettings.Development.json` (`Storage:S3`) |
| Browser tests of `framework-ui`, project `browser` (`browser_tests`) | 20908 | 8 | `packages/framework-ui/vitest.config.ts` |
| Browser tests of `framework-ui`, project `kit` (`browser_tests_kit`) | 20923 | 23 | `packages/framework-ui/vitest.config.ts` |
| Browser tests of `module-identity` (`browser_tests_identity`) | 20924 | 24 | `packages/module-identity/vitest.config.ts` |
| Browser tests of `module-parties` (`browser_tests_parties`) | 20925 | 25 | `packages/module-parties/vitest.config.ts` |

The files without a path are in `src/Tests/TestHost/`. The Vitest configurations read `ports.json`.

## Rules

- Every port that is opened on this computer is in the block, and published ports are bound to `127.0.0.1`.
- Ports inside containers don't change.
- Tests that start containers (Testcontainers) take random free ports.
- Each Vitest browser project has its own port with `strictPort`: the two of `framework-ui` run side by side, and
  so may the packages. A new browser project gets its own position here, in `ports.json` and in the check.
- Two worktrees can't run the test host, or the browser tests of the same package, at the same time: they share the
  block, and a taken port is an error.
- `appsettings.json` points the OTLP exporter (off by default) at `localhost:14317`, the intake of the shared local
  telemetry of `tl-platform`. The test host connects to that port and never opens it.

`scripts/check-ports.ps1` fails when `ports.json` doesn't match the block, when a place above has another port, when
a browser project has no port of its own, or when a configuration file has any other fixed port. `ci / ci` and `scripts/precheck.ps1` run it.
