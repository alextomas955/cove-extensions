// Checks what no build reports: that the catalog, each extension.json, the solution and the registry
// manifests agree with each other.
import fs from "node:fs";
import path from "node:path";
import process from "node:process";
import { compareSemver, parseSemver } from "./cove-versions.mjs";
import { parseMsBuildProperties, readCatalog, readJson } from "./repo-files.mjs";

const SOLUTION = "CoveExtensions.slnx";

export function checkUnique(entries) {
  return ["id", "tagPrefix"].flatMap((field) =>
    entries
      .filter((entry, index) => entries.findIndex((other) => other[field] === entry[field]) < index)
      .map((entry) => `${entry.name}: duplicate ${field} ${entry[field]}`),
  );
}

export function checkManifest(entry, manifest, coveMinVersion) {
  const errors = [];
  if (!entry.tagPrefix.endsWith("/")) errors.push("tagPrefix must end with /");
  if (manifest.id !== entry.id) {
    errors.push(`catalog id does not match extension.json id ${manifest.id}`);
  }
  for (const field of ["version", "entryDll", "url"]) {
    if (!manifest[field]) errors.push(`extension.json missing ${field}`);
  }
  if (!manifest.categories?.length) errors.push("extension.json missing categories");
  for (const category of manifest.categories ?? []) {
    if (category !== category.toLowerCase() || category.includes(" ")) {
      errors.push(`category must be lowercase kebab-case: ${category}`);
    }
  }

  const floor = parseSemver(manifest.minCoveVersion);
  const minimum = parseSemver(coveMinVersion);
  if (floor === null) {
    errors.push(
      `extension.json minCoveVersion must be a semantic version, found ${manifest.minCoveVersion}`,
    );
  } else if (minimum === null) {
    errors.push(
      `Directory.Build.props CoveMinVersion must be a semantic version, found ${coveMinVersion}`,
    );
  } else if (compareSemver(floor, minimum) < 0) {
    errors.push(
      `extension.json minCoveVersion ${manifest.minCoveVersion} is below repo CoveMinVersion ${coveMinVersion}`,
    );
  }
  return errors.map((error) => `${entry.id}: ${error}`);
}

/**
 * Only the row for the version extension.json declares is compared. An older row describes a
 * published zip, so its floor is that zip's. No row yet is an ordinary state between two releases.
 */
export function checkRegistry(entry, manifest, registry) {
  return registry.versions
    .filter((row) => row.version === manifest.version)
    .filter((row) => row.minCoveVersion !== manifest.minCoveVersion)
    .map(
      (row) =>
        `${entry.id}: ${entry.registryManifestPath} row ${row.version} declares minCoveVersion ${row.minCoveVersion}, but extension.json declares ${manifest.minCoveVersion}. A raised floor reaches the registry in a new row for the next release. Do not edit the row of a published version.`,
    );
}

/** The format and analyzer checks read their projects from the solution, so one missing there is never compiled. */
export function checkSolution(entries, solution) {
  const declared = new Set(
    [...solution.matchAll(/<Project\b[^>]*\bPath\s*=\s*"([^"]*)"/g)].map((match) =>
      match[1].replaceAll("\\", "/"),
    ),
  );
  return entries.flatMap((entry) =>
    [entry.projectPath, entry.testProjectPath]
      .filter((project) => !declared.has(project))
      .map((project) => `${entry.id}: ${project} is not declared in ${SOLUTION}`),
  );
}

export function validate(root) {
  const read = (relative) => fs.readFileSync(path.join(root, relative), "utf8");
  const exists = (relative) => fs.existsSync(path.join(root, relative));

  const entries = readCatalog(root);
  const { CoveMinVersion } = parseMsBuildProperties(read("Directory.Build.props"));
  const errors = [...checkUnique(entries), ...checkSolution(entries, read(SOLUTION))];
  for (const entry of entries) {
    const manifest = readJson(path.join(root, entry.manifestPath));
    errors.push(...checkManifest(entry, manifest, CoveMinVersion));
    for (const required of [entry.projectPath, entry.testProjectPath, entry.uiPath]) {
      if (required && !exists(required)) errors.push(`${entry.id}: ${required} does not exist`);
    }
    // Without a suite the extension's e2e job in ci.yml has no tests to run, and fails.
    if (!entry.e2ePath) errors.push(`${entry.id}: ${entry.path}/e2e does not exist`);
    if (exists(entry.registryManifestPath)) {
      const registry = readJson(path.join(root, entry.registryManifestPath));
      errors.push(...checkRegistry(entry, manifest, registry));
    }
  }
  return errors;
}

if (import.meta.main) {
  const errors = validate(path.resolve(import.meta.dirname, ".."));
  for (const error of errors) console.error(`ERROR: ${error}`);
  if (errors.length > 0) process.exitCode = 1;
  else console.log("The extension catalog is valid.");
}
