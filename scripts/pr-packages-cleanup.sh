#!/usr/bin/env bash
# Deletes the prerelease versions that .github/workflows/pr-packages.yml published for one pull request, from
# every GitHub package of this repository (NuGet and npm), to stay inside the GitHub Packages data-transfer
# quota (docs/packages.md, section 3, item 5).
#
#   scripts/pr-packages-cleanup.sh <pr-number> <older-than-run|all>
#
#   <older-than-run>  deletes the versions 0.x.0-pr.<pr>.<run> with <run> lower than the number: the newest stays.
#   all               deletes every version of that pull request (used when it is closed).
#
# Needs gh with a token that has packages: write, and GITHUB_REPOSITORY. Only a version that matches
# pr_version_matches is ever deleted: a release, another pull request's prerelease (-pr.5. never matches 54)
# and a version of a package of another repository are left alone.
# `source` it to use pr_version_matches alone (scripts/pr-packages-cleanup.test.sh does).

# pr_version_matches <version> <pr> <older-than-run|all>: exit 0 when <version> is a prerelease of exactly pull
# request <pr> and, unless the mode is "all", of a run lower than the mode's number.
pr_version_matches() {
  local version=$1 pr=$2 mode=$3
  [[ $pr =~ ^[1-9][0-9]*$ ]] || return 1
  [[ $mode == all || $mode =~ ^[1-9][0-9]*$ ]] || return 1
  [[ $version =~ ^[0-9]+\.[0-9]+\.[0-9]+-pr\.([0-9]+)\.([0-9]+)$ ]] || return 1
  [[ ${BASH_REMATCH[1]} == "$pr" ]] || return 1
  [[ $mode == all ]] && return 0
  (( 10#${BASH_REMATCH[2]} < 10#$mode ))
}

pr_packages_cleanup() {
  local pr=$1 mode=$2 owner=${GITHUB_REPOSITORY%%/*} repo=${GITHUB_REPOSITORY#*/}
  local type name id version deleted=0
  for type in nuget npm; do
    while IFS= read -r name; do
      [[ -n $name ]] || continue
      while IFS=$'\t' read -r id version; do
        if pr_version_matches "$version" "$pr" "$mode"; then
          gh api -X DELETE "/orgs/$owner/packages/$type/$name/versions/$id" --silent
          echo "Deleted $type $name $version"
          deleted=$((deleted + 1))
        fi
      done < <(gh api --paginate "/orgs/$owner/packages/$type/$name/versions?per_page=100" --jq '.[] | [.id, .name] | @tsv')
    done < <(gh api --paginate "/orgs/$owner/packages?package_type=$type&per_page=100" \
      --jq ".[] | select(.repository.name == \"$repo\") | .name")
  done
  echo "Deleted $deleted prerelease versions of pull request #$pr (mode: $mode)"
}

if [[ ${BASH_SOURCE[0]} == "$0" ]]; then
  set -euo pipefail
  [[ $# -eq 2 ]] || { echo "usage: $0 <pr-number> <older-than-run|all>" >&2; exit 2; }
  pr_version_matches "0.1.0-pr.$1.1" "$1" all || { echo "invalid pull request number: $1" >&2; exit 2; }
  pr_packages_cleanup "$1" "$2"
fi
