#!/usr/bin/env bash
# Deletes the prerelease versions that .github/workflows/pr-packages.yml published for one pull request, from
# every GitHub package of this repository (NuGet and npm), to stay inside the GitHub Packages data-transfer
# quota (docs/packages.md, section 3, item 5).
#
#   scripts/pr-packages-cleanup.sh <pr-number> <older-than-run|newest|all>
#   scripts/pr-packages-cleanup.sh sweep <X.Y.Z>
#
#   <older-than-run>  deletes the versions 0.x.0-pr.<pr>.<run> with <run> lower than the number: the newest stays.
#   newest            deletes every version of that pull request except its highest run, per package (used when it
#                     is merged: a starter's main may pin that prerelease, docs/packages.md).
#   all               deletes every version of that pull request (used when it is closed without a merge).
#   sweep <X.Y.Z>     deletes the prereleases of EVERY pull request whose base version is lower than X.Y.Z (numeric
#                     compare), so v0.21.0 deletes 0.20.0-pr.*.* and keeps 0.21.0-pr.* (used on a release tag: a merged
#                     pull request's prerelease lives until the next release). A package whose versions would all go
#                     is skipped, never deleted.
#
# Needs gh with a token that has packages: write, and GITHUB_REPOSITORY. Only a version that matches
# pr_version_matches is ever deleted: a release, another pull request's prerelease (-pr.5. never matches 54)
# and a version of a package of another repository are left alone.
# `source` it to use pr_version_matches alone (scripts/pr-packages-cleanup.test.sh does).

# pr_version_matches <version> <pr> <older-than-run|newest|all|before:X.Y.Z>: exit 0 when <version> is a prerelease of exactly pull
# request <pr> and, unless the mode is "all" or "newest", of a run lower than the mode's number. "newest" only
# selects the pull request's prereleases; pr_packages_cleanup then spares the highest run of each package.
pr_version_matches() {
  local version=$1 pr=$2 mode=$3
  if [[ $mode == before:* ]]; then
    # sweep: any pull request, base version lower than the mode's X.Y.Z
    [[ $pr == any ]] || return 1
    local limit=${mode#before:}
    [[ $limit =~ ^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$ ]] || return 1
    local l1=${BASH_REMATCH[1]} l2=${BASH_REMATCH[2]} l3=${BASH_REMATCH[3]}
    [[ $version =~ ^([0-9]+)\.([0-9]+)\.([0-9]+)-pr\.[0-9]+\.[0-9]+$ ]] || return 1
    local v1=$((10#${BASH_REMATCH[1]})) v2=$((10#${BASH_REMATCH[2]})) v3=$((10#${BASH_REMATCH[3]}))
    (( v1 < 10#$l1 )) && return 0
    (( v1 > 10#$l1 )) && return 1
    (( v2 < 10#$l2 )) && return 0
    (( v2 > 10#$l2 )) && return 1
    (( v3 < 10#$l3 ))
    return
  fi
  [[ $pr =~ ^[1-9][0-9]*$ ]] || return 1
  [[ $mode == all || $mode == newest || $mode =~ ^[1-9][0-9]*$ ]] || return 1
  [[ $version =~ ^[0-9]+\.[0-9]+\.[0-9]+-pr\.([0-9]+)\.([0-9]+)$ ]] || return 1
  [[ ${BASH_REMATCH[1]} == "$pr" ]] || return 1
  [[ $mode == all || $mode == newest ]] && return 0
  (( 10#${BASH_REMATCH[2]} < 10#$mode ))
}

# pr_packages_cleanup <pr|any> <older-than-run|newest|all|before:X.Y.Z>: every listing is read into a variable first, so a failed call
# (a 403) fails the script instead of looking like "nothing to delete", and the versions of a package are all
# collected before the first delete, so a delete cannot shift the pages of a listing. A failed delete is a warning
# and the next one runs; the exit status is 1 when any failed. GitHub refuses to delete the last version of a
# package: in mode "all", when every version of a package matches, the package itself is deleted instead of its
# versions (only a package first published by that pull request); in the sweep such a package is skipped.
pr_packages_cleanup() {
  local pr=$1 mode=$2 owner=${GITHUB_REPOSITORY%%/*} repo=${GITHUB_REPOSITORY#*/}
  local type packages name linked id version versions total matches line keep run best deleted=0 failed=0 seen=0
  for type in nuget npm; do
    packages=$(gh api --paginate "/orgs/$owner/packages?package_type=$type&per_page=100" \
      --jq '.[] | [.name, (.repository.name // "-")] | @tsv') || { echo "::error::could not list the $type packages"; return 1; }
    while IFS=$'\t' read -r name linked; do
      [[ -n $name ]] || continue
      if [[ $linked == - ]]; then
        echo "::warning::$type package $name is not linked to a repository, so its prereleases are not cleaned"
        continue
      fi
      [[ $linked == "$repo" ]] || continue
      seen=$((seen + 1))
      versions=$(gh api --paginate "/orgs/$owner/packages/$type/$name/versions?per_page=100" \
        --jq '.[] | [.id, .name] | @tsv') || { echo "::error::could not list the versions of $type $name"; return 1; }
      total=0
      matches=()
      while IFS=$'\t' read -r id version; do
        [[ -n $id ]] || continue
        total=$((total + 1))
        if pr_version_matches "$version" "$pr" "$mode"; then matches+=("$id"$'\t'"$version"); fi
      done <<< "$versions"
      (( ${#matches[@]} > 0 )) || continue
      if [[ $mode == newest ]]; then
        # spare the highest run (the newest prerelease); the others are deleted below
        keep="" best=-1
        for line in "${matches[@]}"; do
          run=${line##*.}
          (( 10#$run > best )) && { best=$((10#$run)); keep=$line; }
        done
        local rest=()
        for line in "${matches[@]}"; do [[ $line == "$keep" ]] || rest+=("$line"); done
        matches=("${rest[@]}")
        (( ${#matches[@]} > 0 )) || continue
      fi
      if [[ $mode == before:* && ${#matches[@]} -eq $total ]]; then
        echo "Skipped $type $name: every version would be deleted"
        continue
      fi
      if [[ $mode == all && ${#matches[@]} -eq $total ]]; then
        if gh api -X DELETE "/orgs/$owner/packages/$type/$name" --silent; then
          echo "Deleted $type $name (all its versions were prereleases of #$pr)"
          deleted=$((deleted + ${#matches[@]}))
        else
          echo "::warning::could not delete the package $type $name"; failed=$((failed + 1))
        fi
        continue
      fi
      for line in "${matches[@]}"; do
        IFS=$'\t' read -r id version <<< "$line"
        if gh api -X DELETE "/orgs/$owner/packages/$type/$name/versions/$id" --silent; then
          echo "Deleted $type $name $version"
          deleted=$((deleted + 1))
        else
          echo "::warning::could not delete $type $name $version"; failed=$((failed + 1))
        fi
      done
    done <<< "$packages"
    (( seen > 0 )) || echo "::warning::no $type package linked to $repo is visible to this token, so nothing was cleaned"
    seen=0
  done
  echo "Deleted $deleted prerelease versions of pull request #$pr (mode: $mode), $failed failed"
  (( failed == 0 ))
}

if [[ ${BASH_SOURCE[0]} == "$0" ]]; then
  set -euo pipefail
  usage="usage: $0 <pr-number> <older-than-run|newest|all> | $0 sweep <X.Y.Z>"
  [[ $# -eq 2 ]] || { echo "$usage" >&2; exit 2; }
  if [[ $1 == sweep ]]; then
    [[ $2 =~ ^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$ ]] || { echo "invalid version: $2. $usage" >&2; exit 2; }
    pr_packages_cleanup any "before:$2"
    exit
  fi
  pr_version_matches "0.1.0-pr.$1.1" "$1" all || { echo "invalid pull request number: $1" >&2; exit 2; }
  [[ $2 == all || $2 == newest || $2 =~ ^[1-9][0-9]*$ ]] || { echo "unknown mode: $2. $usage" >&2; exit 2; }
  pr_packages_cleanup "$1" "$2"
fi
