// Only the files that a catalog entry's `artifacts` names go into a package.
import fs from "node:fs";
import path from "node:path";
import process from "node:process";
import { parseArgs } from "node:util";
import { readCatalog, readJson } from "./repo-files.mjs";

const repoRoot = path.resolve(import.meta.dirname, "..");
const MANIFEST = "extension.json";

/**
 * Writes nothing when it throws.
 *
 * @param {object} opts
 * @param {string} opts.root - the repo root.
 * @param {string} opts.publishDir - the output of `dotnet publish`.
 * @param {string} opts.packageDir - created if absent, refused if not empty.
 * @param {string} opts.id
 * @param {string} opts.version
 * @returns {Array<{ name: string, source: string }>}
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

  // These two have one source each. An old copy in the publish output must not replace it.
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
    const lookedAt = missing.map(
      ({ name }) => `${name} (looked at ${candidates(name).join(", ")})`,
    );
    throw new Error(`declared files not found: ${lookedAt.join("; ")}`);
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

/** The workflow publishes each extension to `artifacts/publish/<name>`, and zips `artifacts/<name>`. */
function main() {
  const text = { type: "string" };
  const { values } = parseArgs({ options: { extension: text, version: text } });
  const entry = readCatalog(repoRoot).find((candidate) => candidate.id === values.extension);
  if (!entry || !values.version) {
    throw new Error(
      "Usage: node scripts/assemble-package.mjs --extension <catalog id> --version <version>",
    );
  }
  const packageDir = path.join(repoRoot, "artifacts", entry.name);
  const files = assemblePackage({
    root: repoRoot,
    publishDir: path.join(repoRoot, "artifacts", "publish", entry.name),
    packageDir,
    id: entry.id,
    version: values.version,
  });
  console.log(
    `Assembled ${entry.id} ${values.version} into ${packageDir} - ${files.length} file(s):`,
  );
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
