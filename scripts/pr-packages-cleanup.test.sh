#!/usr/bin/env bash
# Tests pr_version_matches and pr_packages_cleanup (with a stubbed gh) of scripts/pr-packages-cleanup.sh: run `bash scripts/pr-packages-cleanup.test.sh`.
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
expect yes 0.7.0-pr.54.9 54 newest
expect no 0.7.0-pr.55.9 54 newest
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
# --- pr_packages_cleanup with a stubbed gh: LISTS maps "METHOD path [type]" to its output, FAIL_PATHS lists calls that fail

CALLS=$(mktemp); trap 'rm -f "$CALLS"' EXIT
declare -A LISTS=()
FAIL_PATHS=()
gh() {
  local method=GET a url="" key
  for a in "$@"; do [[ $a == DELETE ]] && method=DELETE; [[ $a == /orgs/* ]] && url=$a; done
  key="$method ${url%%\?*}"
  [[ $url == *package_type=* ]] && key+=" ${url##*package_type=}" && key=${key%%&*}
  echo "$key" >> "$CALLS"
  for a in "${FAIL_PATHS[@]}"; do [[ $key == "$a" ]] && return 1; done
  [[ $method == DELETE ]] && return 0
  printf '%b' "${LISTS[$key]-}"
}
GITHUB_REPOSITORY=TrislabCompany/tl-framework

check() { # check <description> <want> <got>
  [[ $2 == "$3" ]] || { echo "FAIL: $1: got '$3', want '$2'"; failures=$((failures + 1)); }
}
reset() { : > "$CALLS"; LISTS=(); FAIL_PATHS=(); }
deletes() { grep -c '^DELETE' "$CALLS"; }
lastdelete() { grep '^DELETE' "$CALLS" | tr '\n' ';'; }


# older runs only: deletes ids 1 and 2, after the whole listing was read; the other repository's package is left
reset
LISTS["GET /orgs/TrislabCompany/packages nuget"]='Trislab.A	tl-framework
Trislab.Other	other-repo
Trislab.Loose	-
'
LISTS["GET /orgs/TrislabCompany/packages/nuget/Trislab.A/versions"]='1	0.7.0-pr.54.1
2	0.7.0-pr.54.2
3	0.7.0-pr.54.3
4	0.7.0-pr.5.1
5	0.6.0
'
out=$(pr_packages_cleanup 54 3 2>&1); status=$?
check "older: status" 0 "$status"
check "older: deletes" "DELETE /orgs/TrislabCompany/packages/nuget/Trislab.A/versions/1;DELETE /orgs/TrislabCompany/packages/nuget/Trislab.A/versions/2;" "$(lastdelete)"
[[ $out == *"::warning::nuget package Trislab.Loose is not linked"* ]] || { echo "FAIL: unlinked package not warned"; failures=$((failures + 1)); }

# a failed delete warns, goes on, and fails the run at the end
reset; LISTS["GET /orgs/TrislabCompany/packages nuget"]='Trislab.A\ttl-framework\n'
LISTS["GET /orgs/TrislabCompany/packages/nuget/Trislab.A/versions"]='1\t0.7.0-pr.54.1\n2\t0.7.0-pr.54.2\n3\t0.6.0\n'
FAIL_PATHS=("DELETE /orgs/TrislabCompany/packages/nuget/Trislab.A/versions/1")
out=$(pr_packages_cleanup 54 all 2>&1); status=$?
check "failed delete: status" 1 "$status"
check "failed delete: second still attempted" 2 "$(deletes)"
[[ $out == *"::warning::could not delete nuget Trislab.A 0.7.0-pr.54.1"* ]] || { echo "FAIL: no warning for a failed delete"; failures=$((failures + 1)); }

# all versions of a package match: the package is deleted, not its versions
reset; LISTS["GET /orgs/TrislabCompany/packages nuget"]='Trislab.A\ttl-framework\n'
LISTS["GET /orgs/TrislabCompany/packages/nuget/Trislab.A/versions"]='1\t0.7.0-pr.54.1\n2\t0.7.0-pr.54.2\n'
pr_packages_cleanup 54 all >/dev/null 2>&1; status=$?
check "whole package: status" 0 "$status"
check "whole package: deletes" "DELETE /orgs/TrislabCompany/packages/nuget/Trislab.A;" "$(lastdelete)"

# the same in mode "older" deletes versions, never the package
reset; LISTS["GET /orgs/TrislabCompany/packages nuget"]='Trislab.A\ttl-framework\n'
LISTS["GET /orgs/TrislabCompany/packages/nuget/Trislab.A/versions"]='1\t0.7.0-pr.54.1\n2\t0.7.0-pr.54.2\n'
pr_packages_cleanup 54 9 >/dev/null 2>&1
check "older never deletes the package" "DELETE /orgs/TrislabCompany/packages/nuget/Trislab.A/versions/1;DELETE /orgs/TrislabCompany/packages/nuget/Trislab.A/versions/2;" "$(lastdelete)"

# mode "newest" (a merged pull request) keeps the highest run of its prereleases and a release, deletes the older ones
reset; LISTS["GET /orgs/TrislabCompany/packages nuget"]='Trislab.A	tl-framework
'
LISTS["GET /orgs/TrislabCompany/packages/nuget/Trislab.A/versions"]='9	0.7.0
3	0.7.0-pr.54.10
2	0.7.0-pr.54.9
1	0.7.0-pr.54.2
7	0.7.0-pr.55.3
'
pr_packages_cleanup 54 newest >/dev/null 2>&1; status=$?
check "newest: status" 0 "$status"
check "newest: deletes" "DELETE /orgs/TrislabCompany/packages/nuget/Trislab.A/versions/2;DELETE /orgs/TrislabCompany/packages/nuget/Trislab.A/versions/1;" "$(lastdelete)"

# mode "newest" with one version left deletes nothing, never the package
reset; LISTS["GET /orgs/TrislabCompany/packages nuget"]='Trislab.A	tl-framework
'
LISTS["GET /orgs/TrislabCompany/packages/nuget/Trislab.A/versions"]='3	0.7.0-pr.54.10
'
pr_packages_cleanup 54 newest >/dev/null 2>&1
check "newest: single version" 0 "$(deletes)"

# no package of this repository visible: a warning, not silence
reset
out=$(pr_packages_cleanup 54 all 2>&1)
[[ $out == *"::warning::no nuget package linked to tl-framework"* ]] || { echo "FAIL: no warning for an empty package list"; failures=$((failures + 1)); }

# newest: two packages with different run sets each keep their own highest; the PR 5 versions never collide with 54
reset
LISTS["GET /orgs/TrislabCompany/packages nuget"]='Trislab.A	tl-framework
'
LISTS["GET /orgs/TrislabCompany/packages npm"]='framework-ui	tl-framework
'
LISTS["GET /orgs/TrislabCompany/packages/nuget/Trislab.A/versions"]='1	0.7.0-pr.54.10
2	0.7.0-pr.54.9
3	0.7.0-pr.5.20
'
LISTS["GET /orgs/TrislabCompany/packages/npm/framework-ui/versions"]='11	0.7.0-pr.54.9
12	0.7.0-pr.54.2
13	0.7.0-pr.5.1
'
pr_packages_cleanup 54 newest >/dev/null 2>&1; status=$?
check "newest two packages: status" 0 "$status"
check "newest two packages: deletes" "DELETE /orgs/TrislabCompany/packages/nuget/Trislab.A/versions/2;DELETE /orgs/TrislabCompany/packages/npm/framework-ui/versions/12;" "$(lastdelete)"

# sweep before 0.21.0: lower bases go (numeric compare), current and higher bases, releases and rc stay
expect yes 0.20.0-pr.96.58 any before:0.21.0
expect yes 0.9.0-pr.1.1 any before:0.10.0
expect yes 0.20.5-pr.1.1 any before:0.21.0
expect no 0.10.0-pr.1.1 any before:0.9.0
expect no 0.21.0-pr.1.1 any before:0.21.0
expect no 0.22.0-pr.1.1 any before:0.21.0
expect no 1.0.0-pr.1.1 any before:0.21.0
expect no 0.20.0 any before:0.21.0
expect no 0.20.0-rc.1 any before:0.21.0
expect no 0.20.0-pr.96.58 54 before:0.21.0
expect no 0.20.0-pr.96.58 any before:0.21
reset
LISTS["GET /orgs/TrislabCompany/packages nuget"]='Trislab.A	tl-framework
Trislab.B	tl-framework
'
LISTS["GET /orgs/TrislabCompany/packages npm"]='framework-ui	tl-framework
'
LISTS["GET /orgs/TrislabCompany/packages/nuget/Trislab.A/versions"]='1	0.20.0-pr.96.58
2	0.20.0
3	0.21.0-pr.97.1
4	0.9.0-pr.3.2
5	0.20.0-rc.1
'
LISTS["GET /orgs/TrislabCompany/packages/nuget/Trislab.B/versions"]='6	0.20.0-pr.96.58
'
LISTS["GET /orgs/TrislabCompany/packages/npm/framework-ui/versions"]='7	0.20.0-pr.95.53
8	0.22.0-pr.99.1
'
out=$(pr_packages_cleanup any before:0.21.0 2>&1); status=$?
check "sweep: status" 0 "$status"
check "sweep: deletes" "DELETE /orgs/TrislabCompany/packages/nuget/Trislab.A/versions/1;DELETE /orgs/TrislabCompany/packages/nuget/Trislab.A/versions/4;DELETE /orgs/TrislabCompany/packages/npm/framework-ui/versions/7;" "$(lastdelete)"
[[ $out == *"Skipped nuget Trislab.B"* ]] || { echo "FAIL: sweep did not say it skipped a package"; failures=$((failures + 1)); }

# a failed listing fails the run and deletes nothing
reset; FAIL_PATHS=("GET /orgs/TrislabCompany/packages nuget")
pr_packages_cleanup 54 all >/dev/null 2>&1; status=$?
check "failed listing: status" 1 "$status"
check "failed listing: deletes" 0 "$(deletes)"

if (( failures > 0 )); then echo "$failures failed"; exit 1; fi
echo "pr-packages-cleanup: all passed"
