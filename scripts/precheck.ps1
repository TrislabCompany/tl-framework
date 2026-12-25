#!/usr/bin/env pwsh
# What ci / ci runs on a change without building or testing it, run locally
# before a pull request: the local ports (check-ports.ps1) and Markdown lint on
# the changed files. This repository's own check: keep it equal to
# .github/workflows/ci.yml.
#
#   pwsh scripts/precheck.ps1                # against origin/main
#   pwsh scripts/precheck.ps1 -Base <ref>    # against another branch
#
# Exits 1 when a check fails; a missing tool is NOT RUN, never passed. The tests
# are separate: pwsh scripts/affected-tests.ps1.
param([string] $Base = 'origin/main')

$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot)
$markdownlint = 'markdownlint-cli2@0.24.0' # the version ci.yml pins

$failed = $false
$output = pwsh -NoProfile -File scripts/check-ports.ps1
if ($LASTEXITCODE -ne 0) {
    '  FAILED   local ports'
    $output | Select-Object -First 15 | ForEach-Object { "    $_" }
    $failed = $true
} else { '  ok       local ports' }

$python = if (Get-Command python3 -ErrorAction SilentlyContinue) { 'python3' } else { 'python' }
$output = & $python scripts/generate-modules.py --check
if ($LASTEXITCODE -ne 0) {
    '  FAILED   generated module files'
    $output | Select-Object -First 15 | ForEach-Object { "    $_" }
    $failed = $true
} else { '  ok       generated module files' }

$since = git merge-base $Base HEAD
if (-not $since) { throw "precheck: no common commit with $Base" }
$files = @(git diff --name-only --diff-filter=d $since) + @(git ls-files --others --exclude-standard) |
    Where-Object { $_ } | Sort-Object -Unique
if (-not $files) { 'precheck: nothing changed'; exit [int]$failed }
"precheck: $($files.Count) changed files"

$markdown = @($files | Where-Object { $_ -like '*.md' -and $_ -ne 'CHANGELOG.md' }) # written by release-please
if (-not $markdown) { 'No Markdown changed, so there is nothing to lint'; exit [int]$failed }
if (-not (Get-Command npx -ErrorAction SilentlyContinue)) { '  NOT RUN  markdown lint: npx is not installed'; exit [int]$failed }

# ci.yml's config, written inside .git so that it is never committed.
$config = Join-Path (git rev-parse --absolute-git-dir) '.markdownlint-cli2.jsonc'
'{ "config": { "default": true, "MD013": false, "MD024": { "siblings_only": true }, "MD025": { "front_matter_title": "" }, "MD033": false, "MD041": false, "MD060": false } }' |
    Set-Content -LiteralPath $config

$output = npx --yes $markdownlint --config $config @($markdown | ForEach-Object { "./$_" }) 2>&1
if ($LASTEXITCODE -ne 0) {
    '  FAILED   markdown lint'
    $output | Select-Object -Last 15 | ForEach-Object { "    $_" }
    exit 1
}
'  ok       markdown lint'
exit [int]$failed
