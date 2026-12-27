// Builds one extension against a Cove checkout and installs it into a local Cove.
//
//   node scripts/deploy-dev.mjs <Name>
//
// The checkout is COVE_REPO or ../cove, so the extension matches a Cove built from the same source. The
// target is <COVE_HOME>/extensions/<id>. Cove loads an extension only at startup, so restart it after.
import fs from "node:fs";
import path from "node:path";
import process from "node:process";
import { assemblePackage } from "./assemble-package.mjs";
import { publishEntry, PUBLISH_SEGMENTS } from "./publish-extensions.mjs";
import { readCatalog, readJson } from "./repo-files.mjs";

const repoRoot = path.resolve(import.meta.dirname, "..");

/** Cove's extensions folder. A guess could name a folder that is not Cove's, and this script empties one. */
function extensionsDir() {
  const { COVE_HOME, LOCALAPPDATA } = process.env;
  if (!COVE_HOME && process.platform !== "win32") {
    throw new Error("set COVE_HOME to the Cove data directory, which holds the extensions folder");
  }
  const dir = path.resolve(COVE_HOME || path.join(LOCALAPPDATA, "cove"), "extensions");
  if (!fs.existsSync(dir)) {
    throw new Error(`no folder at ${dir}. Has this Cove run once, and is COVE_HOME right?`);
  }
  return dir;
}

function main([name]) {
  const entries = readCatalog(repoRoot);
  const entry = entries.find((candidate) => candidate.name === name);
  if (!entry) {
    throw new Error(`name one extension: ${entries.map((candidate) => candidate.name).join(", ")}`);
  }
  const target = path.join(extensionsDir(), entry.id);

  const failure = publishEntry(entry, "source");
  if (failure) throw new Error(failure);

  const packageDir = path.join(repoRoot, entry.path, "artifacts", "package");
  fs.rmSync(packageDir, { recursive: true, force: true });
  const files = assemblePackage({
    root: repoRoot,
    publishDir: path.join(repoRoot, entry.path, ...PUBLISH_SEGMENTS),
    packageDir,
    id: entry.id,
    version: readJson(path.join(repoRoot, entry.manifestPath)).version,
  });

  fs.rmSync(target, { recursive: true, force: true });
  fs.cpSync(packageDir, target, { recursive: true });
  console.log(`Installed ${files.map((file) => file.name).join(", ")} into ${target}.`);
  console.log("Restart Cove to load it.");
}

try {
  main(process.argv.slice(2));
} catch (error) {
  console.error(`deploy-dev: ${error.message}`);
  process.exitCode = 1;
}
