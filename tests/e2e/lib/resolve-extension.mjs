import { join } from "node:path";
import { PUBLISH_SEGMENTS } from "../../../scripts/publish-extensions.mjs";
import { readCatalog } from "../../../scripts/repo-files.mjs";

const repoRoot = join(import.meta.dirname, "..", "..", "..");

/**
 * What the harness installs for the catalog entry `name`, and where Cove then mounts its routes.
 *
 * @param {string} name - the entry's `name` in extensions/catalog.json.
 * @returns {{ id: string, route: string, repoRoot: string, publishDir: string, manifestPath: string,
 *   uiDir: string|undefined }}
 */
export function extensionFromCatalog(name) {
  const entries = readCatalog(repoRoot);
  const entry = entries.find((candidate) => candidate.name === name);
  if (!entry) {
    const names = entries.map((candidate) => candidate.name).join(", ");
    throw new Error(`extensions/catalog.json has no entry named ${name}, only ${names}`);
  }
  return {
    id: entry.id,
    route: `/api/extensions/${entry.id}`,
    repoRoot,
    publishDir: join(repoRoot, entry.path, ...PUBLISH_SEGMENTS),
    manifestPath: join(repoRoot, entry.manifestPath),
    uiDir: entry.uiPath && join(repoRoot, entry.uiPath),
  };
}
