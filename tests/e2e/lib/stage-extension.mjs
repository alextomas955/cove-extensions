// Stages the package that install-extension.mjs uploads. The script that a release runs assembles
// it, so a file that would not ship cannot reach a passing test.
import { existsSync, readdirSync, readFileSync, statSync } from "node:fs";
import { dirname, join } from "node:path";
import { assemblePackage } from "../../../scripts/assemble-package.mjs";

// Folders that hold build output.
const NOT_SOURCE = new Set(["bin", "obj", "dist", "node_modules"]);

/** Null when there is none. */
function newestSource(dir) {
  let newest = null;
  for (const item of readdirSync(dir, { withFileTypes: true })) {
    const here = join(dir, item.name);
    if (item.isDirectory()) {
      if (NOT_SOURCE.has(item.name)) continue;
      const found = newestSource(here);
      if (found && (!newest || found.mtimeMs > newest.mtimeMs)) newest = found;
      continue;
    }
    const { mtimeMs } = statSync(here);
    if (!newest || mtimeMs > newest.mtimeMs) newest = { path: here, mtimeMs };
  }
  return newest;
}

export function stageExtension({ id, repoRoot, publishDir, manifestPath }, stagingRoot) {
  if (!existsSync(publishDir)) {
    throw new Error(`stageExtension: publishDir does not exist: ${publishDir}`);
  }

  const manifest = JSON.parse(readFileSync(manifestPath, "utf8"));
  if (!manifest.version) {
    throw new Error(`stageExtension: manifest at ${manifestPath} has no "version" field`);
  }

  // Only the npm pretest refreshes the publish directory, so a run that starts Playwright directly
  // can install an assembly older than its source. That throws nothing, and reads as a Cove that
  // does not do something.
  //
  // The manifest's folder is the project that `entryDll` is built from.
  const sourceRoot = dirname(manifestPath);
  const assembly = join(publishDir, manifest.entryDll);
  const newest = existsSync(assembly) ? newestSource(sourceRoot) : null;
  if (newest && statSync(assembly).mtimeMs < newest.mtimeMs) {
    throw new Error(
      `stageExtension: ${assembly} was built before ${newest.path}, so this run would install a backend that predates its own source. ` +
        `Run "node scripts/publish-extensions.mjs", or run the suite through "npm test" in tests/e2e, whose pretest does it.`,
    );
  }

  const target = join(stagingRoot, id);
  assemblePackage({
    root: repoRoot,
    publishDir,
    packageDir: target,
    id,
    version: manifest.version,
  });

  return target;
}
