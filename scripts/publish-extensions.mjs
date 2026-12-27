// Builds what the browser tests install, for every catalog entry with an e2e folder, or for the names given
// as arguments. It is the `pretest` of tests/e2e. CI downloads the output of its build job instead.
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

// No shell, so an argument is never parsed again.
function run(command, args, cwd, label) {
  const result = spawnSync(command, args, { cwd, stdio: "inherit" });
  if (result.error) {
    return `${label} could not start (${command}): ${result.error.message}`;
  }
  if (result.status !== 0) {
    const how = result.status === null ? `signal ${result.signal}` : `exit status ${result.status}`;
    return `${label} failed with ${how}`;
  }
  return null;
}

// Node cannot start npm's .cmd file on Windows without a shell, so npm runs as `node <npm-cli.js>`.
// npm_execpath is set when npm started this process, and the other two are where Node puts npm.
function resolveNpmCli() {
  const nodeDir = path.dirname(process.execPath);
  const candidates = [
    process.env.npm_execpath,
    path.join(nodeDir, "node_modules", "npm", "bin", "npm-cli.js"),
    path.join(nodeDir, "..", "lib", "node_modules", "npm", "bin", "npm-cli.js"),
  ].filter((candidate) => typeof candidate === "string" && candidate.endsWith(".js"));

  return { cli: candidates.find((candidate) => fs.existsSync(candidate)) ?? null, candidates };
}

/**
 * Returns why it failed, or null. `none` builds against the published Cove packages, as CI does. Without a
 * mode the build would use a local checkout.
 */
export function publishEntry(entry, coveSourceMode = "none") {
  const label = entry.name;
  const publishDir = path.resolve(repoRoot, entry.path, ...PUBLISH_SEGMENTS);
  if (!publishDir.startsWith(repoRoot + path.sep)) {
    return `the derived publish directory is outside this repository: ${publishDir}`;
  }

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
    repoRoot,
    `${label}: dotnet publish`,
  );
  if (publishFailure) return publishFailure;

  if (entry.uiPath) {
    const uiDir = path.resolve(repoRoot, entry.uiPath);
    const { cli, candidates } = resolveNpmCli();
    if (cli === null) {
      return `no npm CLI could be located, so the UI bundle cannot be built; looked at: ${candidates.join(", ")}`;
    }

    const buildFailure = run(
      process.execPath,
      [cli, "run", "build"],
      uiDir,
      `${label}: npm run build in ${entry.uiPath}`,
    );
    if (buildFailure) return buildFailure;
  }

  return null;
}

function main() {
  const entries = readCatalog(repoRoot);
  const named = process.argv.slice(2);
  const selected = entries.filter(
    (entry) => entry.e2ePath && (named.length === 0 || named.includes(entry.name)),
  );

  console.log(
    `publish-extensions: selected ${selected.length} of ${entries.length} catalog entries.`,
  );

  // Publishing nothing must not look like a success.
  if (selected.length === 0) {
    console.error("publish-extensions: nothing to publish - no selected entry has an e2e folder.");
    return 1;
  }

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
