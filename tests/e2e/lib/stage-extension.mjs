// Stages the package that install-extension.mjs uploads. The script that a release runs assembles
// it, so a file that would not ship cannot reach a passing test.
import { existsSync, readdirSync, readFileSync, statSync } from "node:fs";
import { dirname, join } from "node:path";
import { assemblePackage } from "../../../scripts/assemble-package.mjs";

// Build output, and the wire types, which a type check or a test run writes again.
const NOT_SOURCE = new Set(["bin", "obj", "wire"]);

const isCSharpSource = (name) => /\.(cs|csproj)$/.test(name);
const isUiSource = (name) => !name.includes(".test.");

/** Null when there is none. */
function newestSource(dir, isSource) {
  let newest = null;
  for (const item of readdirSync(dir, { withFileTypes: true })) {
    const here = join(dir, item.name);
    let found = null;
    if (item.isDirectory()) {
      if (!NOT_SOURCE.has(item.name)) found = newestSource(here, isSource);
    } else if (isSource(item.name)) {
      found = { path: here, mtimeMs: statSync(here).mtimeMs };
    }
    if (found && (!newest || found.mtimeMs > newest.mtimeMs)) newest = found;
  }
  return newest;
}

function refuseOlderThanSource(built, sourceDir, isSource) {
  if (!existsSync(built)) return;
  const newest = newestSource(sourceDir, isSource);
  if (newest && statSync(built).mtimeMs < newest.mtimeMs) {
    throw new Error(
      `stageExtension: ${built} was built before ${newest.path}, so this run would install a build that predates its own source. ` +
        `Run "node scripts/publish-extensions.mjs", or run the suite through "npm test" in tests/e2e, whose pretest does it.`,
    );
  }
}

export function stageExtension({ id, repoRoot, publishDir, manifestPath, uiDir }, stagingRoot) {
  if (!existsSync(publishDir)) {
    throw new Error(`stageExtension: publishDir does not exist: ${publishDir}`);
  }

  const manifest = JSON.parse(readFileSync(manifestPath, "utf8"));
  if (!manifest.version) {
    throw new Error(`stageExtension: manifest at ${manifestPath} has no "version" field`);
  }

  // Only the npm pretest builds, so a run that starts Playwright directly can install a build older
  // than its source. That throws nothing, and reads as a Cove that does not do something.
  //
  // Each file is compared only with what it is built from. MSBuild leaves an assembly alone when a
  // change does not reach it, such as one to extension.json, or one inside a method of the shared
  // assembly it uses.
  const sharedDir = join(repoRoot, "shared");
  refuseOlderThanSource(join(publishDir, manifest.entryDll), dirname(manifestPath), isCSharpSource);
  refuseOlderThanSource(
    join(publishDir, "Cove.Extensions.Shared.dll"),
    join(sharedDir, "Cove.Extensions.Shared"),
    isCSharpSource,
  );
  if (uiDir) {
    const bundle = join(uiDir, "dist", manifest.jsBundle);
    refuseOlderThanSource(bundle, join(uiDir, "src"), isUiSource);
    refuseOlderThanSource(bundle, join(sharedDir, "ui-shared", "src"), isUiSource);
    // Decides which imports the bundle leaves to Cove.
    refuseOlderThanSource(bundle, join(sharedDir, "ui-shared", "vite"), isUiSource);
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
