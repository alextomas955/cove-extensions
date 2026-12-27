#!/usr/bin/env node
// Writes type declarations for `@cove/runtime/components` and `@cove/runtime/api` into `.host-types/`, from a
// Cove checkout. Cove ships no types for them.
//
// They are generated because Cove's own .ts files do not pass this repo's stricter compiler options.
// `skipLibCheck` covers a .d.ts and not those.

import { existsSync, mkdtempSync, rmSync, writeFileSync } from "node:fs";
import { spawnSync } from "node:child_process";
import { tmpdir } from "node:os";
import path from "node:path";

const repoRoot = path.resolve(import.meta.dirname, "..");
const coveRepo = process.env.COVE_REPO ?? path.resolve(repoRoot, "../cove");
const coveUi = path.join(coveRepo, "ui");
const barrel = path.join(coveUi, "src/components/extension-shared.ts");

if (!existsSync(barrel)) {
  console.error(
    `generate-host-types: no Cove checkout at ${coveRepo} (looked for ${barrel}). ` +
      `Set COVE_REPO or add a ../cove sibling.`,
  );
  process.exit(1);
}

const tsc = path.join(coveUi, "node_modules/typescript/bin/tsc");
if (!existsSync(tsc)) {
  console.error(
    `generate-host-types: ${coveUi} has no installed TypeScript at ${tsc}. The declarations name types ` +
      `from react, lucide-react and react-query, so run "npm ci" there first.`,
  );
  process.exit(1);
}

const outDir = path.join(repoRoot, ".host-types");
const posix = (p) => p.replaceAll("\\", "/");

// Extends Cove's own tsconfig, limited to the two entry points. Cove's generated runtime files re-export
// whole packages and cannot be emitted. `vite-env.d.ts` is there because Cove's components use `import.meta`.
//
// `types` is empty because type packages are looked up from this file's own folder, which is a temp folder.
const emitConfig = {
  extends: posix(path.join(coveUi, "tsconfig.json")),
  compilerOptions: {
    noEmit: false,
    declaration: true,
    emitDeclarationOnly: true,
    skipLibCheck: true,
    types: [],
    tsBuildInfoFile: null,
    outDir: posix(outDir),
    rootDir: posix(path.join(coveUi, "src")),
  },
  include: [
    posix(path.join(coveUi, "src/vite-env.d.ts")),
    posix(barrel),
    posix(path.join(coveUi, "src/extensions/extension-api.ts")),
  ],
};

const configDir = mkdtempSync(path.join(tmpdir(), "cove-host-types-"));
const configPath = path.join(configDir, "tsconfig.json");

try {
  rmSync(outDir, { recursive: true, force: true });
  writeFileSync(configPath, JSON.stringify(emitConfig, null, 2));

  // Cove's own TypeScript, started through node, so no shell splits an argument.
  const result = spawnSync(process.execPath, [tsc, "-p", configPath], {
    cwd: coveUi,
    stdio: "inherit",
  });

  if (result.status !== 0) {
    console.error(`generate-host-types: declaration emit failed for ${coveUi}.`);
    process.exit(result.status ?? 1);
  }
} finally {
  rmSync(configDir, { recursive: true, force: true });
}

// The emit also succeeds when it wrote neither of these.
for (const required of ["components/extension-shared.d.ts", "extensions/extension-api.d.ts"]) {
  if (!existsSync(path.join(outDir, required))) {
    console.error(`generate-host-types: the emit produced no ${required} under ${outDir}.`);
    process.exit(1);
  }
}

console.log(`generate-host-types: wrote host declarations to ${outDir} from ${coveRepo}`);
