// Generates each UI's types and client from the extension's wire/openapi.json. The output is not committed.
import fs from "node:fs";
import path from "node:path";
import process from "node:process";
import { readCatalog } from "./repo-files.mjs";

const scriptRoot = path.resolve(import.meta.dirname, "..");

// Binds Cove's `extensionFetch` into the client. With the global `fetch` a request has no token and gets a
// 401.
const CLIENT_CONFIG_SUBPATH = "src/common/lib/wireClient.ts";

const generatorPlugins = (clientConfigPath) => [
  "@hey-api/typescript",
  { name: "@hey-api/client-fetch", runtimeConfigPath: clientConfigPath },
  "@hey-api/sdk",
  // Through the same index as the operations. Without it the import path looks like the npm package.
  { name: "@tanstack/react-query", exportFromIndex: true },
];

// The generator empties this folder on every run.
const OUTPUT_SUBPATH = "src/wire";
// Checked after a run, because a plugin that writes nothing still exits 0.
const REQUIRED_OUTPUT = [
  "types.gen.ts",
  "sdk.gen.ts",
  "client.gen.ts",
  "@tanstack/react-query.gen.ts",
];
const DOCUMENT_SUBPATH = "wire/openapi.json";

/**
 * Loaded here and not at the top, because the tests run where the package is not installed. The output is
 * renamed, so no import holds a name the generator chose.
 */
async function generateWithHeyApi({ documentPath, outputPath, plugins }) {
  const { createClient } = await import("@hey-api/openapi-ts");

  await createClient({
    input: documentPath,
    output: outputPath,
    plugins,
    logs: { level: "silent" },
  });

  for (const required of REQUIRED_OUTPUT) {
    if (!fs.existsSync(path.join(outputPath, required))) {
      throw new Error(`the generator wrote no ${required} in ${outputPath}`);
    }
  }
}

/**
 * @param {object} opts
 * @param {string} [opts.root] - the repo root.
 * @param {string|null} [opts.extension] - one entry, by `id` or `name`.
 * @param {(step: {documentPath: string, outputPath: string, plugins: string[], entry: object}) => Promise<void>} [opts.generate]
 *        replaced by the tests, which run without the generator.
 * @param {(line: string) => void} [opts.log]
 * @returns {Promise<{ ok: boolean, failures: string[], generated: Array<{id: string, documentPath: string, outputPath: string}>, examined: number }>}
 */
export async function generateWireTypes({
  root = scriptRoot,
  extension = null,
  generate = generateWithHeyApi,
  log = console.log,
} = {}) {
  const failures = [];
  const generated = [];

  const absoluteRoot = path.resolve(root);
  const all = readCatalog(absoluteRoot);

  const selected =
    extension == null
      ? all
      : all.filter((entry) => entry.id === extension || entry.name === extension);

  if (extension != null && selected.length === 0) {
    failures.push(`INVALID: no catalog entry matches id/name: ${extension}`);
    return { ok: false, failures, generated, examined: 0 };
  }

  const withUi = selected.filter((entry) => entry.uiPath);

  for (const entry of withUi) {
    const documentPath = path.join(absoluteRoot, entry.path, DOCUMENT_SUBPATH);
    const outputPath = path.join(absoluteRoot, entry.uiPath, OUTPUT_SUBPATH);

    // Not skipped, because the UI imports what this would generate.
    if (!fs.existsSync(documentPath)) {
      failures.push(
        `MISSING: ${entry.id} has a UI, so ${entry.path}/${DOCUMENT_SUBPATH} must exist; it does not.`,
      );
      continue;
    }

    const clientConfigPath = path.join(absoluteRoot, entry.uiPath, CLIENT_CONFIG_SUBPATH);
    if (!fs.existsSync(clientConfigPath)) {
      failures.push(
        `MISSING: ${entry.id} has a UI, so ${entry.uiPath}/${CLIENT_CONFIG_SUBPATH} must exist; it does not. Without it the generated client calls fetch directly and every request answers 401.`,
      );
      continue;
    }

    await generate({
      documentPath,
      outputPath,
      // Without the extension, because the generator copies this path into an import, and an import of a `.ts`
      // file needs allowImportingTsExtensions.
      plugins: generatorPlugins(clientConfigPath.replace(/\.ts$/, "")),
      entry,
    });

    generated.push({ id: entry.id, documentPath, outputPath });
  }

  log(
    `Examined ${selected.length} catalog entr${selected.length === 1 ? "y" : "ies"}; ` +
      (withUi.length === 0
        ? "no entry has a UI, so nothing was generated."
        : `generated from ${generated.length} of ${withUi.length} declared wire document(s).`),
  );
  for (const item of generated) {
    log(`  ${item.id}: ${path.relative(absoluteRoot, item.outputPath)}`);
  }

  return { ok: failures.length === 0, failures, generated, examined: selected.length };
}

const FLAGS = new Set(["--extension", "--root"]);

function usage() {
  console.error("Usage: node scripts/generate-wire-types.mjs [--extension <id>] [--root <dir>]");
}

async function main(argv) {
  const options = new Map();
  for (let i = 0; i < argv.length; i += 2) {
    if (!FLAGS.has(argv[i]) || argv[i + 1] == null || options.has(argv[i])) {
      usage();
      return 1;
    }
    options.set(argv[i], argv[i + 1]);
  }

  const result = await generateWireTypes({
    root: options.get("--root") ? path.resolve(options.get("--root")) : scriptRoot,
    extension: options.get("--extension") ?? null,
  });

  if (!result.ok) {
    for (const failure of result.failures) console.error(failure);
    console.error("Wire type generation FAILED.");
    return 1;
  }

  return 0;
}

if (import.meta.main) {
  process.exit(await main(process.argv.slice(2)));
}
