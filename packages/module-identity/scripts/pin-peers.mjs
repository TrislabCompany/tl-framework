// Runs before npm pack: framework-ui and this package are released together at one version
// (docs/packages.md), so the published peer range is that version's, `^0.13.0` for a release and the
// exact version for a prerelease (`0.13.0-pr.72.1`). In the repository it stays "*", next to the
// file: link the tests use. Run by CI after `npm version`; a local `npm pack` changes package.json too.
import { readFileSync, writeFileSync } from "node:fs";

const pkg = JSON.parse(readFileSync("package.json", "utf8"));
const version = pkg.version;
if (!/^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$/.test(version)) throw new Error(`Not a version: ${version}`);
const range = version.includes("-") ? version : `^${version}`;
pkg.peerDependencies["@trislabcompany/framework-ui"] = range;
writeFileSync("package.json", JSON.stringify(pkg, null, 2) + "\n");
console.log(`peer @trislabcompany/framework-ui: ${range}`);
