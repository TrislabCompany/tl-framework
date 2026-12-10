# Local ports

The only app this repository runs on a developer's machine is the test host (`src/Tests/TestHost`), with its
Postgres and storage. Its ports are in [`ports.json`](../ports.json) at the repository root, so that it runs next to
everything else on the same machine.

## The block

The framework has block 9. Block `n` owns the host ports `20000 + 100n` to `20099 + 100n`, here 20900 to 20999.
A service has the same position in the block in every Trislab repository.

| Service | Port | Position | Set in |
| --- | --- | --- | --- |
| The test host (`app`) | <http://localhost:20900> | 0 | `compose.yaml` (`TEST_HOST_PORT`), `Properties/launchSettings.json`, `appsettings.json` (`OriginOptions`), `appsettings.Development.json` (`FrontendOptions`), `tests/perf/lib.js`, `.github/workflows/security-scan.yml`; `scripts/test-host.ps1` reads `ports.json` |
| Postgres (`postgres`) | 20922 | 22 | `compose.yaml`, `appsettings.Development.json` (`DatabaseOptions`) |
| File storage (`storage`) | <http://localhost:20912> | 12 | `compose.yaml`, `appsettings.Development.json` (`Storage:S3`) |

The files without a path are in `src/Tests/TestHost/`.

## Rules

- Every port that is opened on this computer is in the block, and published ports are bound to `127.0.0.1`.
- Ports inside containers don't change.
- Tests that start containers (Testcontainers) take random free ports.
- Two worktrees can't run the test host at the same time: they share the block.
- `appsettings.json` points the OTLP exporter (off by default) at `localhost:14317`, the intake of the shared local
  telemetry of `tl-platform`. The test host connects to that port and never opens it.

`scripts/check-ports.ps1` fails when `ports.json` doesn't match the block, when a place above has another port, or
when a configuration file has any other fixed port. `ci / ci` and `scripts/precheck.ps1` run it.
