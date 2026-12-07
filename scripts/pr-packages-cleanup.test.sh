#!/usr/bin/env bash
# Tests pr_version_matches of scripts/pr-packages-cleanup.sh: run `bash scripts/pr-packages-cleanup.test.sh`.
# pr-packages.yml runs it before it deletes anything.
set -u
source "$(dirname "${BASH_SOURCE[0]}")/pr-packages-cleanup.sh"

failures=0
expect() { # expect <yes|no> <version> <pr> <mode>
  local want=$1; shift
  if pr_version_matches "$@"; then got=yes; else got=no; fi
  [[ $got == "$want" ]] || { echo "FAIL: pr_version_matches $* is $got, want $want"; failures=$((failures + 1)); }
}

# the pull request's own prereleases
expect yes 0.7.0-pr.54.3 54 all
expect yes 0.7.0-pr.54.3 54 4
expect yes 0.7.0-pr.54.9 54 10
expect yes 0.7.0-pr.54.9 54 100
# the newest (and a newer run) stays
expect no 0.7.0-pr.54.3 54 3
expect no 0.7.0-pr.54.4 54 3
# another pull request, including one that shares a prefix or a suffix
expect no 0.7.0-pr.5.3 54 all
expect no 0.7.0-pr.540.3 54 all
expect no 0.7.0-pr.154.3 54 all
expect no 0.7.0-pr.54.3 5 all
expect no 0.7.0-pr.54.3 540 all
# releases and other prerelease kinds
expect no 0.7.0 54 all
expect no 0.7.0-rc.1 54 all
expect no 0.7.0-beta.54.3 54 all
expect no 0.7.0-pr.54 54 all
expect no 0.7.0-pr.54.3.1 54 all
expect no 0.7.0-pr.54.3-x 54 all
expect no 0.7.0-pr.54.3+meta 54 all
expect no v0.7.0-pr.54.3 54 all
expect no latest 54 all
expect no "" 54 all
# invalid arguments never match
expect no 0.7.0-pr.54.3 "" all
expect no 0.7.0-pr.54.3 abc all
expect no 0.7.0-pr.54.3 "5.*" all
expect no 0.7.0-pr.54.3 0 all
expect no 0.7.0-pr.54.3 54 ""
expect no 0.7.0-pr.54.3 54 abc
expect no 0.7.0-pr.54.3 54 0

if (( failures > 0 )); then echo "$failures failed"; exit 1; fi
echo "pr_version_matches: all passed"
