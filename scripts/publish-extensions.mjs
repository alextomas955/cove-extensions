// Builds what the browser tests install, for every catalog entry or for the names given as arguments. It is
// the `pretest` of tests/e2e. CI downloads the output of its build job instead.
import fs from "node:fs";
import path from "node:path";
import process from "node:process";
import { spawnSync } from "node:child_process";
import { readCatalog } from "./repo-files.mjs";

// Not from the path of the module's URL, which starts with a slash on Windows.
const repoRoot = path.resolve(import.meta.dirname, "..");

// deploy-dev.mjs and tests/e2e/lib/resolve-extension.mjs read this. ci.yml writes the same path itself,
// so a change here needs one there.
export const PUBLISH_SEGMENTS = ["artifacts", "publish"];

function run(command, args, options, label) {
  const result = spawnSync(command, args, { ...options, stdio: "inherit" });
  if (result.error) {
    return `${label} could not start (${command}): ${result.error.message}`;
  }
  if (result.status !== 0) {
    const how = result.status === null ? `signal ${result.signal}` : `exit status ${result.status}`;
    return `${label} failed with ${how}`;
  }
  return null;
}

/**
 * Returns why it failed, or null. `none` builds against the published Cove packages, as CI does. Without a
 * mode the build would use a local checkout.
 */
export function publishEntry(entry, coveSourceMode = "none") {
  const label = entry.name;
  const publishDir = path.resolve(repoRoot, entry.path, ...PUBLISH_SEGMENTS);

  console.log(`publish-extensions: ${label} -> ${path.relative(repoRoot, publishDir)}`);

  // `dotnet publish` deletes nothing, so a file of an earlier build would stay.
  fs.rmSync(publishDir, { recursive: true, force: true });

  const publishFailure = run(
    "dotnet",
    [
      "publish",
      path.join(repoRoot, entry.projectPath),
      "-c",
      "Release",
      "-o",
      publishDir,
      `-p:CoveSourceMode=${coveSourceMode}`,
    ],
    { cwd: repoRoot },
    `${label}: dotnet publish`,
  );
  if (publishFailure) return publishFailure;

  if (entry.uiPath) {
    // Node cannot start npm's .cmd file on Windows without a shell.
    const buildFailure = run(
      "npm run build",
      [],
      { cwd: path.join(repoRoot, entry.uiPath), shell: true },
      `${label}: npm run build in ${entry.uiPath}`,
    );
    if (buildFailure) return buildFailure;
  }

  return null;
}

function main() {
  const entries = readCatalog(repoRoot);
  const named = process.argv.slice(2);
  const names = entries.map((entry) => entry.name);
  const unknown = named.filter((name) => !names.includes(name));
  if (unknown.length > 0) {
    console.error(
      `publish-extensions: no catalog entry is named ${unknown.join(", ")}, only ${names.join(", ")}`,
    );
    return 1;
  }
  const selected = entries.filter((entry) => named.length === 0 || named.includes(entry.name));

  for (const entry of selected) {
    const label = entry.name;
    const failure = publishEntry(entry);
    if (failure) {
      console.error(`publish-extensions: ${label} FAILED - ${failure}`);
      return 1;
    }
    console.log(`publish-extensions: ${label} OK`);
  }

  console.log(`publish-extensions: published ${selected.length} of ${entries.length} extensions.`);
  return 0;
}

if (import.meta.main) process.exitCode = main();
