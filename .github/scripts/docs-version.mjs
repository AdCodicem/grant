// Snapshots the documentation for a stable release line, as `docusaurus
// docs:version` would, without installing anything: semantic-release runs it in
// the publish job (`@semantic-release/exec`), which must not run third-party code
// next to the release credentials. The line is `0.<minor>` below 1.0, then the
// major; a release on a line that already has a snapshot changes nothing.
//
// Usage: node .github/scripts/docs-version.mjs <version>
import { cpSync, existsSync, mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";

const version = process.argv[2];
const match = /^(\d+)\.(\d+)\.\d+$/.exec(version ?? "");
if (!match) {
  console.error(`Expected a stable version such as 1.2.3, got '${version}'.`);
  process.exit(1);
}

const [, major, minor] = match;
const line = major === "0" ? `0.${minor}` : major;
const site = "docs/website";
const versionsFile = join(site, "versions.json");
const versions = existsSync(versionsFile) ? JSON.parse(readFileSync(versionsFile, "utf8")) : [];

if (versions.includes(line)) {
  console.log(`The documentation of ${line} already has a snapshot.`);
  process.exit(0);
}

cpSync(join(site, "docs"), join(site, "versioned_docs", `version-${line}`), { recursive: true });
mkdirSync(join(site, "versioned_sidebars"), { recursive: true });
cpSync(join(site, "sidebars.json"), join(site, "versioned_sidebars", `version-${line}-sidebars.json`));
writeFileSync(versionsFile, `${JSON.stringify([line, ...versions], null, 2)}\n`);
console.log(`Snapshot of the documentation for ${line}.`);
