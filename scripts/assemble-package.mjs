// Copies the files that a catalog entry's `artifacts` array names into an empty package directory and
// writes the release version into the packaged extension.json. Nothing else the build emits ships.
import fs from "node:fs";
import path from "node:path";
import process from "node:process";
import { parseArgs } from "node:util";
import { readCatalog, readJson } from "./repo-files.mjs";

const repoRoot = path.resolve(import.meta.dirname, "..");
const MANIFEST = "extension.json";

/**
 * Assembles the package of the catalog entry `id`, or throws before it writes anything.
 *
 * @param {object} opts
 * @param {string} opts.root - the repo root holding `extensions/catalog.json`.
 * @param {string} opts.publishDir - the output of `dotnet publish`.
 * @param {string} opts.packageDir - created if absent, refused if not empty.
 * @param {string} opts.id
 * @param {string} opts.version
 * @returns {Array<{ name: string, source: string }>} the files the package holds.
 */
export function assemblePackage({ root, publishDir, packageDir, id, version }) {
  const entry = readCatalog(root).find((candidate) => candidate.id === id);
  if (!entry) throw new Error(`no catalog entry has the id ${id}`);
  const names = entry.artifacts ?? [];
  const manifest = readJson(path.join(root, entry.manifestPath));

  for (const required of [MANIFEST, manifest.entryDll, manifest.jsBundle]) {
    if (required && !names.includes(required)) {
      throw new Error(`the artifacts of ${id} do not name ${required}, so Cove cannot load it`);
    }
  }
  if (fs.existsSync(packageDir) && fs.readdirSync(packageDir).length > 0) {
    throw new Error(`the package directory is not empty: ${packageDir}`);
  }

  // Each of the first two has one source. A stale copy in the publish output must not replace it.
  const candidates = (name) => {
    if (name === MANIFEST) return [path.join(root, entry.manifestPath)];
    if (name === manifest.jsBundle) return [path.join(root, entry.uiPath, "dist", name)];
    const own = [path.join(publishDir, name), path.join(root, entry.path, name)];
    return name === "LICENSE" ? [...own, path.join(root, name)] : own;
  };
  const files = names.map((name) => ({
    name,
    source: candidates(name).find((candidate) => fs.existsSync(candidate)),
  }));
  const missing = files.filter((file) => !file.source);
  if (missing.length > 0) {
    throw new Error(
      `declared files not found: ${missing.map(({ name }) => `${name} (looked at ${candidates(name).join(", ")})`).join("; ")}`,
    );
  }

  fs.mkdirSync(packageDir, { recursive: true });
  for (const { name, source } of files) {
    const target = path.join(packageDir, name);
    if (name === MANIFEST) {
      fs.writeFileSync(target, `${JSON.stringify({ ...manifest, version }, null, 2)}\n`);
    } else {
      fs.copyFileSync(source, target);
    }
  }
  return files;
}

function main() {
  const text = { type: "string" };
  const { values } = parseArgs({
    options: { "publish-dir": text, "package-dir": text, extension: text, version: text },
  });
  const { "publish-dir": publishDir, "package-dir": packageDir, extension: id, version } = values;
  if (!publishDir || !packageDir || !id || !version) {
    throw new Error(
      "Usage: node scripts/assemble-package.mjs --publish-dir <dir> --package-dir <dir> --extension <id> --version <version>",
    );
  }
  const files = assemblePackage({ root: repoRoot, publishDir, packageDir, id, version });
  console.log(`Assembled ${id} ${version} into ${packageDir} - ${files.length} file(s):`);
  for (const { name, source } of files) {
    console.log(`  ${name}  <- ${path.relative(repoRoot, source)}`);
  }
}

if (import.meta.main) {
  try {
    main();
  } catch (error) {
    console.error(`assemble-package: ${error.message}`);
    process.exitCode = 1;
  }
}
