<#
.SYNOPSIS
The test of the local ports: ports.json, every place that repeats a port, and no other fixed port.

.DESCRIPTION
Fails (exit 1) when
- ports.json is not block 9 with the ports of that block (20000 + 100 * block + the service's position);
- a place that has to repeat a port (compose.yaml, the launch profile, the settings, the scripts, the
  performance and security runs, docs/local-ports.md) has another one;
- a browser project of an npm package's Vitest configuration does not take a port of its own from
  ports.json with strictPort (browser_tests*);
- a configuration, script, workflow or document of the test host names any other fixed port of this
  computer, or a compose file publishes one that is not bound to 127.0.0.1.

The libraries (src/BuildingBlocks, src/Modules, packages/*/src) and the unit tests are not scanned: their
addresses are defaults and sample values, which open nothing. Ports inside containers don't count.

Run by ci / ci and scripts/precheck.ps1. See docs/local-ports.md.

.EXAMPLE
pwsh scripts/check-ports.ps1
#>
[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot)

$block = 9
$positions = [ordered]@{
    app = 0; postgres = 22; storage = 12
    # One per browser project of the npm packages: they run side by side.
    browser_tests = 8; browser_tests_kit = 23; browser_tests_identity = 24; browser_tests_parties = 25
}
# Connected to, never opened here: the shared local telemetry of tl-platform (OTLP).
$outside = @(14317)

$errors = [Collections.Generic.List[string]]::new()
$config = Get-Content ports.json -Raw | ConvertFrom-Json -AsHashtable
if ($config.block -ne $block) { $errors.Add("ports.json: block is $($config.block), not $block") }
$names = @($config.ports.Keys | Sort-Object) -join ', '
$expected = @($positions.Keys | Sort-Object) -join ', '
if ($names -ne $expected) { $errors.Add("ports.json: has the ports '$names', not '$expected'") }
foreach ($name in $positions.Keys) {
    $port = 20000 + 100 * $block + $positions[$name]
    if ($config.ports[$name] -ne $port) { $errors.Add("ports.json: $name is $($config.ports[$name]), not $port") }
}
$app = $config.ports['app']
$postgres = $config.ports['postgres']
$storage = $config.ports['storage']

# The places that repeat a port (or read ports.json), as the text each must hold.
$testHost = 'src/Tests/TestHost'
$places = @(
    @("$testHost/compose.yaml", "`"127.0.0.1:$($postgres):5432`""),
    @("$testHost/compose.yaml", "`"127.0.0.1:$($storage):9000`""),
    @("$testHost/compose.yaml", "`"127.0.0.1:`${TEST_HOST_PORT:-$app}:8080`""),
    @("$testHost/Properties/launchSettings.json", "`"applicationUrl`": `"http://localhost:$app`""),
    @("$testHost/appsettings.json", "`"OriginUrl`": `"http://localhost:$app`""),
    @("$testHost/appsettings.Development.json", "`"AllowedOrigins`": [ `"http://localhost:$app`" ]"),
    @("$testHost/appsettings.Development.json", "`"DefaultOrigin`": `"http://localhost:$app`""),
    @("$testHost/appsettings.Development.json", "Host=localhost;Port=$postgres;"),
    @("$testHost/appsettings.Development.json", "`"ServiceUrl`": `"http://localhost:$storage`""),
    @('scripts/test-host.ps1', "'../ports.json') -Raw | ConvertFrom-Json).ports.app"),
    @('tests/perf/lib.js', "'http://localhost:$app'"),
    @('.github/workflows/security-scan.yml', "http://localhost:$app/openapi/v1.json"),
    @('docs/local-ports.md', "| The test host (``app``) | <http://localhost:$app> |"),
    @('docs/local-ports.md', "| Postgres (``postgres``) | $postgres |"),
    @('docs/local-ports.md', "| File storage (``storage``) | <http://localhost:$storage> |")
) + @($positions.Keys -like 'browser_tests*' | ForEach-Object {
        , @('docs/local-ports.md', "(``$_``) | $($config.ports[$_]) |")
    }
)
foreach ($place in $places) {
    $file, $text = $place
    if (-not (Test-Path $file) -or -not (Get-Content $file -Raw).Contains($text)) { $errors.Add("$($file): expected $text") }
}

# Every Vitest browser project takes its own port from ports.json, and a taken one is an error.
$used = @(foreach ($file in @(git ls-files --cached --others --exclude-standard -- 'packages/*vite.config.*' 'packages/*vitest.config.*')) {
        if (-not (Test-Path $file -PathType Leaf)) { continue }
        # Without the comment lines, so that a commented-out line counts for nothing.
        $text = (Get-Content $file -Raw) -replace '(?m)^\s*//.*$', ''
        # `browser: {`, `browser: browser()` or the shorthand `browser`; not an instance's `browser: "chromium"`.
        $projects = [regex]::Matches($text, '\bbrowser\s*:\s*(?![\s"''])|(?m)(?:^|[{,])[ \t]*browser[ \t]*(?=[,}\r]|$)').Count
        $taken = [regex]::Matches($text, '(?m)^\s*api:\s*\{\s*port:\s*ports\.ports\.(browser_tests\w*),\s*strictPort:\s*true\s*\}')
        if ($projects -ne $taken.Count) {
            $errors.Add("$($file): $projects browser projects, $($taken.Count) with 'api: { port: ports.ports.browser_tests..., strictPort: true }'")
        }
        $taken | ForEach-Object { $_.Groups[1].Value }
    })
foreach ($name in $positions.Keys -like 'browser_tests*') {
    $times = @($used -eq $name).Count
    if ($times -ne 1) { $errors.Add("ports.json: $name is used by $times browser projects, not 1") }
}
foreach ($name in $used | Where-Object { $_ -notin $positions.Keys }) { $errors.Add("ports.json: has no '$name'") }

# Any other fixed port of this computer.
$scanned = @(git ls-files --cached --others --exclude-standard -- $testHost tests scripts docs .github .devcontainer .vscode `
        README.md 'packages/*.config.*' 'packages/*package.json' '*compose*.y*ml' '*launchSettings.json' '*appsettings*.json' '.env*') |
    Sort-Object -Unique |
    # Not scanned: this script, the upstream log (history) and the images (their ports are inside containers).
    Where-Object { $_ -notin 'scripts/check-ports.ps1', 'docs/upstream.md' -and $_ -notmatch '(^|/)Dockerfile[^/]*$' }
$patterns = @(
    '(?:localhost|127\.0\.0\.1|0\.0\.0\.0|host\.docker\.internal|\[::1?\]|//[*+]):(\d{2,5})',
    '(?:localhost|127\.0\.0\.1);Port=(\d+)',
    '[A-Z_]*PORT:-(\d+)',
    '(?:--port|\s-Port)[ =](\d+)',
    '\$Port\s*=\s*(\d+)',
    '(?:\s-p|--publish)[ =](?:[\d.]+:)?(\d+):\d+',
    '(?-i)\bport["'']?\s*:\s*(\d{2,5})',
    '"forwardPorts"\s*:\s*\[\s*(\d+)'
)
foreach ($file in $scanned) {
    if (-not (Test-Path $file -PathType Leaf)) { continue }
    $compose = $file -match 'compose[^/]*\.ya?ml$'
    $number = 0
    foreach ($line in Get-Content $file) {
        $number++
        # A health check runs inside its container.
        if ($compose -and $line -match '^\s*test:') { continue }
        $found = @(foreach ($pattern in $patterns) {
                foreach ($match in [regex]::Matches($line, $pattern, 'IgnoreCase')) { [int]$match.Groups[1].Value }
            })
        # A published port of a compose file: "[address:]host:container".
        if ($compose -and $line -match '^\s*-\s*["'']?(?<address>[\d.]+:)?(?<host>\d+|\$\{\w+:-\d+\}):\d+(/\w+)?["'']?\s*(#.*)?$') {
            if ($Matches['address'] -ne '127.0.0.1:') { $errors.Add("$($file):$($number): a published port is not bound to 127.0.0.1") }
            if ($Matches['host'] -match '(\d+)') { $found += [int]$Matches[1] }
        }
        foreach ($port in $found | Sort-Object -Unique) {
            if ($port -notin $config.ports.Values -and $port -notin $outside) {
                $errors.Add("$($file):$($number): port $port is not in ports.json")
            }
        }
    }
}

if ($errors.Count) {
    "Local ports: $($errors.Count) problems (docs/local-ports.md)"
    $errors | ForEach-Object { "  $_" }
    exit 1
}
"Local ports: ok ($($scanned.Count) files)"
