import fs from "node:fs";
import path from "node:path";

/** Some Windows editors write a byte-order mark. */
export function readJson(filePath) {
  return JSON.parse(fs.readFileSync(filePath, "utf8").replace(/^\uFEFF/, ""));
}

/** The last declaration of a name wins, and `$(Other)` is replaced from what came before. */
export function parseMsBuildProperties(content) {
  const props = {};
  const pattern = /<([A-Za-z_][A-Za-z0-9_.-]*)(?:\s[^>]*)?>([^<]*)<\/\1>/g;
  for (const match of content.matchAll(pattern)) {
    const [, name, rawValue] = match;
    props[name] = rawValue
      .trim()
      .replace(/\$\(([^)]+)\)/g, (_, propertyName) => props[propertyName] ?? `$(${propertyName})`);
  }
  return props;
}

/**
 * Adds `uiPath` when the manifest declares a `jsBundle`, and `e2ePath` when there is an `e2e` folder.
 *
 * @returns {Record<string, any>[]}
 */
export function readCatalog(root) {
  const { extensions } = readJson(path.join(root, "extensions", "catalog.json"));
  if (!extensions?.length) throw new Error("extensions/catalog.json has no extensions");
  return extensions.map((entry) => withDerivedPaths(root, entry));
}

function withDerivedPaths(root, entry) {
  const { name, id, tagPrefix } = entry;
  for (const field of ["name", "id", "path", "tagPrefix"]) {
    if (!entry[field]) throw new Error(`catalog entry ${id ?? name}: missing ${field}`);
  }
  // publish-extensions.mjs empties a directory under this path.
  if (!/^[\w-]+(\/[\w-]+)*$/.test(entry.path)) {
    throw new Error(`catalog entry ${id}: path must be repo-relative, found ${entry.path}`);
  }

  const sourcePath = `${entry.path}/src/${name}`;
  const manifestPath = `${sourcePath}/extension.json`;
  if (!fs.existsSync(path.join(root, manifestPath))) {
    throw new Error(`catalog entry ${id}: ${manifestPath} does not exist`);
  }
  const e2ePath = `${entry.path}/e2e`;
  return {
    ...entry,
    projectPath: `${sourcePath}/${name}.csproj`,
    testProjectPath: `${sourcePath}.Tests/${name}.Tests.csproj`,
    manifestPath,
    uiPath: readJson(path.join(root, manifestPath)).jsBundle ? `${sourcePath}.Ui` : undefined,
    registryManifestPath: `${entry.path}/registry/${id}.json`,
    e2ePath: fs.existsSync(path.join(root, e2ePath)) ? e2ePath : undefined,
    e2eProject: tagPrefix.replace(/\/$/, ""),
  };
}
