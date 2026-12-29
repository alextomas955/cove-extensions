// The script finds the repo from its own location, so each fixture has a copy of it. Every case stops before
// `dotnet publish`. One of the refusals protects a recursive delete.
import { test } from "node:test";
import assert from "node:assert/strict";
import { spawnSync } from "node:child_process";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";

const SCRIPT = "publish-extensions.mjs";

const renamer = {
  name: "Renamer",
  id: "com.example.renamer",
  path: "extensions/Renamer",
  tagPrefix: "renamer/",
};
const other = {
  name: "Other",
  id: "com.example.other",
  path: "extensions/Other",
  tagPrefix: "other/",
};

function write(file, content) {
  fs.mkdirSync(path.dirname(file), { recursive: true });
  fs.writeFileSync(file, content);
}

// Puts a file where the delete would hit it, and reports whether it is still there.
function run(entries, { names = [] } = {}) {
  const parent = fs.mkdtempSync(path.join(os.tmpdir(), "publish-extensions-"));
  try {
    const repo = path.join(parent, "repo");
    for (const module of [SCRIPT, "repo-files.mjs"]) {
      write(
        path.join(repo, "scripts", module),
        fs.readFileSync(path.join(import.meta.dirname, module)),
      );
    }
    write(path.join(repo, "extensions", "catalog.json"), JSON.stringify({ extensions: entries }));
    for (const entry of entries) {
      write(path.join(repo, entry.path, "src", entry.name, "extension.json"), "{}");
      write(path.join(repo, entry.path, "artifacts", "publish", "keep.txt"), "");
    }
    const result = spawnSync(process.execPath, [path.join(repo, "scripts", SCRIPT), ...names], {
      encoding: "utf8",
    });
    const kept = entries.every((entry) =>
      fs.existsSync(path.join(repo, entry.path, "artifacts", "publish", "keep.txt")),
    );
    return { ...result, kept };
  } finally {
    fs.rmSync(parent, { recursive: true, force: true });
  }
}

test("a name that is not in the catalog stops the run before anything is deleted", () => {
  const result = run([renamer, other], { names: ["Renamer", "Othre"] });
  assert.equal(result.status, 1, result.stdout + result.stderr);
  assert.match(result.stderr, /no catalog entry is named Othre, only Renamer, Other/);
  assert.ok(result.kept, "the publish emptied an entry");
});

test("a catalog path climbing out of the repository is refused before anything is deleted", () => {
  const outside = { ...renamer, path: "../outside-the-repo" };
  const result = run([outside]);
  assert.equal(result.status, 1, result.stdout + result.stderr);
  assert.match(result.stderr, /path must be repo-relative/);
  assert.ok(result.kept, "the publish emptied a directory outside the repository");
});
