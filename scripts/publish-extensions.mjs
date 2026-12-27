// Produces the build output the E2E harness installs, for every catalog entry that has an e2e folder.
// assemble-package.mjs consumes that output and refuses a missing one.
//
// CI downloads the build job's output instead, so without this a fresh clone cannot run the harness.
// It is wired as tests/e2e's `pretest`.
//
// No extension is named below. The selection predicate is the one playwright.config.mjs derives its
// projects from, so an extension that gains an e2e suite gains its publish step with no edit here.
// Catalog names given as arguments narrow the run to those entries.
import fs from "node:fs";
import path from "node:path";
import process from "node:process";
import { spawnSync } from "node:child_process";
import { readCatalog } from "./repo-files.mjs";

// import.meta.dirname, never a filesystem path read off a module URL's path component: on Windows that
// yields a leading-slash form which resolves to a doubled drive prefix.
const repoRoot = path.resolve(import.meta.dirname, "..");

// Where the output lands is not this script's choice: tests/e2e/lib/resolve-extension.mjs derives
// <extension>/artifacts/publish from an extension's own fixtures module, and the harness looks
// nowhere else.
const PUBLISH_SEGMENTS = ["artifacts", "publish"];

// No shell, so an argument stays one argv element and never becomes text something else parses. stdio
// is inherited rather than piped: the child's own output is the log, and a status read off the end of
// a pipe is the pipe's, not the child's.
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

// npm ships as a .cmd shim on Windows and Node refuses to spawn one without a shell, so npm is always
// run as `node <npm-cli.js>`, which needs no shell and no binary on path. npm_execpath is npm's own
// answer and is set whenever npm started this process; the two filesystem candidates cover a direct
// `node scripts/…` invocation and differ only in where each platform's Node puts npm. No candidate
// resolving is a hard failure naming all of them, never a UI build quietly skipped.
function resolveNpmCli() {
  const nodeDir = path.dirname(process.execPath);
  const candidates = [
    process.env.npm_execpath,
    path.join(nodeDir, "node_modules", "npm", "bin", "npm-cli.js"),
    path.join(nodeDir, "..", "lib", "node_modules", "npm", "bin", "npm-cli.js"),
  ].filter((candidate) => typeof candidate === "string" && candidate.endsWith(".js"));

  return { cli: candidates.find((candidate) => fs.existsSync(candidate)) ?? null, candidates };
}

function publishEntry(entry, label) {
  const publishDir = path.resolve(repoRoot, entry.path, ...PUBLISH_SEGMENTS);
  if (!publishDir.startsWith(repoRoot + path.sep)) {
    return `the derived publish directory is outside this repository: ${publishDir}`;
  }

  console.log(`publish-extensions: ${label} -> ${path.relative(repoRoot, publishDir)}`);

  // Emptied before publishing, not merely published into. `dotnet publish` overwrites what it
  // produces and deletes nothing else, so a file from an earlier build survives - and a stale
  // manifest is enough to redden a spec that pins what an extension ships.
  fs.rmSync(publishDir, { recursive: true, force: true });

  // CoveSourceMode is pinned to `none`, as in ci.yml's build job, so the extension compiles against
  // the published Cove packages users receive; without the pin a developer with a local Cove checkout
  // would stage a differently-built assembly than CI does.
  const publishFailure = run(
    "dotnet",
    [
      "publish",
      path.join(repoRoot, entry.projectPath),
      "-c",
      "Release",
      "-o",
      publishDir,
      "-p:CoveSourceMode=none",
    ],
    repoRoot,
    `${label}: dotnet publish`,
  );
  if (publishFailure) return publishFailure;

  // The UI bundle is a declared artifact that the package assembler resolves from <uiPath>/dist and the
  // dotnet publish never produces, so an entry with a uiPath is not publishable without it.
  if (entry.uiPath) {
    const uiDir = path.resolve(repoRoot, entry.uiPath);
    const { cli, candidates } = resolveNpmCli();
    if (cli === null) {
      return `no npm CLI could be located, so the UI bundle cannot be built; looked at: ${candidates.join(", ")}`;
    }

    // `npm ci` only when the UI has no install yet, which is the fresh-checkout case. Running it
    // every time would reinstall a tree the developer already owns and keeps current.
    if (!fs.existsSync(path.join(uiDir, "node_modules"))) {
      const installFailure = run(
        process.execPath,
        [cli, "ci"],
        uiDir,
        `${label}: npm ci in ${entry.uiPath}`,
      );
      if (installFailure) return installFailure;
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

  // Printed on every run, pass or fail: a step whose only output is its exit status cannot be told
  // apart from one that examined nothing.
  console.log(
    `publish-extensions: selected ${selected.length} of ${entries.length} catalog entries.`,
  );

  // The same refusal playwright.config.mjs makes: a publish step that published nothing and exited 0
  // reads as a satisfied prerequisite while providing none.
  if (selected.length === 0) {
    console.error("publish-extensions: nothing to publish - no selected entry has an e2e folder.");
    return 1;
  }

  for (const entry of selected) {
    const label = entry.name;
    // Stops at the first failure, so the reported outcome describes every extension named above it
    // and none below.
    const failure = publishEntry(entry, label);
    if (failure) {
      console.error(`publish-extensions: ${label} FAILED - ${failure}`);
      return 1;
    }
    console.log(`publish-extensions: ${label} OK`);
  }

  console.log(`publish-extensions: published ${selected.length} of ${entries.length} extensions.`);
  return 0;
}

process.exit(main());
