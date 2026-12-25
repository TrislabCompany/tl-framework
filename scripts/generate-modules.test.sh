#!/usr/bin/env bash
# Tests scripts/generate-modules.py: the generated files are current, a stale one is caught, and two
# throwaway modules added in two worktrees merge without a conflict.
#
#   bash scripts/generate-modules.test.sh
set -euo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT
fail() { echo "FAILED: $*"; exit 1; }

# 1. The repository's own generated files are current.
python3 "$here/scripts/generate-modules.py" --check >/dev/null || fail "the repository's generated files are stale"

# A scratch repository with only what the generator reads (the working tree, committed).
repo="$tmp/repo"
mkdir -p "$repo/scripts" "$repo/src/Tests/TestHost"
cp "$here/scripts/generate-modules.py" "$repo/scripts/"
cp "$here/.gitattributes" "$repo/"
cp "$here/src/App.slnx" "$repo/src/"
cp "$here/src/Tests/TestHost/Modules.g."* "$repo/src/Tests/TestHost/"
cp -r "$here/src/Modules" "$repo/src/Modules"
cp -r "$here/src/BuildingBlocks" "$repo/src/BuildingBlocks"
mkdir -p "$repo/docs" "$repo/packages/framework-ui-prototype"
cp "$here/docs/modules.md" "$repo/docs/"
cp "$here/packages/framework-ui-prototype/BACKEND.md" "$repo/packages/framework-ui-prototype/"
for manifest in "$here"/packages/module-*/package.json; do
  dir="$repo/packages/$(basename "$(dirname "$manifest")")"
  mkdir -p "$dir" && cp "$manifest" "$dir/"
done
cd "$repo"
git init -q -b main
git config user.email test@example.com
git config user.name test
git add -A && git commit -q -m base

# 2. A stale file is caught.
echo "// edited" >> src/Tests/TestHost/Modules.g.cs
python3 scripts/generate-modules.py --check >/dev/null && fail "a stale file passed the check"
git checkout -q -- src/Tests/TestHost/Modules.g.cs

# 3. Two modules, added in two worktrees from the same commit, adjacent in the lists.
add_module() { # <worktree> <Name>
  local dir="$1/src/Modules/$2"
  mkdir -p "$dir/Modules.$2/Features/v1/Make$2" "$dir/Modules.$2.Contracts"
  touch "$dir/Modules.$2/Features/v1/Make$2/.gitkeep"
  echo '<Project Sdk="Microsoft.NET.Sdk" />' > "$dir/Modules.$2/Modules.$2.csproj"
  echo '<Project Sdk="Microsoft.NET.Sdk" />' > "$dir/Modules.$2.Contracts/Modules.$2.Contracts.csproj"
  cat > "$dir/module.json" <<JSON
{
  "moduleType": "Trislab.Modules.$2.${2}Module",
  "mediator": ["Trislab.Modules.$2.Contracts.${2}ContractsMarker", "Trislab.Modules.$2.${2}Module"]
}
JSON
  (cd "$1" && python3 scripts/generate-modules.py >/dev/null && git add -A && git commit -q -m "add $2")
}
git worktree add -q -b mod-a "$tmp/wt-a" main
git worktree add -q -b mod-b "$tmp/wt-b" main
add_module "$tmp/wt-a" Zebraa
add_module "$tmp/wt-b" Zebrab

git checkout -q main
git merge -q --no-edit mod-a
git merge -q --no-edit mod-b || fail "merging the second module conflicted"

# 4. After the merge the generator makes the files right, and they list both modules.
python3 scripts/generate-modules.py >/dev/null
python3 scripts/generate-modules.py --check >/dev/null || fail "the files are stale after regenerating"
for n in Zebraa Zebrab; do
  grep -q "Modules.$n.csproj" src/App.slnx || fail "$n missing from App.slnx"
  grep -q "Modules.$n.csproj" src/Tests/TestHost/Modules.g.props || fail "$n missing from Modules.g.props"
  grep -q "Trislab.Modules.${n}.${n}Module).Assembly" src/Tests/TestHost/Modules.g.cs || fail "$n missing from Modules.g.cs"
  grep -q "^| \`Trislab.Modules.$n\` .*| Make$n |" packages/framework-ui-prototype/BACKEND.md ||
    fail "$n or its feature missing from BACKEND.md"
done

# 5. A new feature folder makes the backend index stale.
mkdir -p src/Modules/Zebraa/Modules.Zebraa/Features/v1/Another
python3 scripts/generate-modules.py --check >/dev/null && fail "a new feature passed the check"

# 6. An operation in a group folder is listed, and a new web package is found, or refused if it fits no module.
mkdir -p src/Modules/Zebraa/Modules.Zebraa/Features/v1/Stripes/PaintStripe packages/module-zebraa
echo '{"name": "@trislabcompany/module-zebraa"}' > packages/module-zebraa/package.json
python3 scripts/generate-modules.py >/dev/null
grep -q "^| \`Trislab.Modules.Zebraa\` .*; Stripes: PaintStripe | \`@trislabcompany/module-zebraa\` |" \
  packages/framework-ui-prototype/BACKEND.md || fail "a grouped operation or a web package is missing"
flat=src/Modules/Zebraa/Modules.Zebraa/Features/v1/Manes
mkdir -p "$flat"
printf 'static void %s(this IEndpointRouteBuilder e) {}\n' MapBraidManeEndpoint MapCutManeEndpoint > "$flat/ManeEndpoints.cs"
python3 scripts/generate-modules.py >/dev/null
grep -q "^| \`Trislab.Modules.Zebraa\` .*Manes: BraidMane, CutMane" packages/framework-ui-prototype/BACKEND.md ||
  fail "the endpoints of a flat folder are missing"
mkdir -p packages/module-nothing
echo '{"name": "@trislabcompany/module-nothing"}' > packages/module-nothing/package.json
python3 scripts/generate-modules.py --check >/dev/null 2>&1 && fail "a web package of no module passed the check"
echo "generate-modules.test.sh: passed"
