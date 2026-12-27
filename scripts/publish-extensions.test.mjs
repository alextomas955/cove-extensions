// Drives the real publish-extensions.mjs as a child process against a fixture repository. The script
// resolves the repository from its own location, so each fixture gets a copy of it, and of the module
// it imports, under its own `scripts/`.
//
// Every case here stops before `dotnet publish` is reached, so the suite stays offline and needs no
// SDK. What a publish does once it starts is the end-to-end tier's subject; what is only checkable
// here is the selection it makes and the refusals it makes first - one of which stands in front of a
// recursive delete.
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

// Plants a file at the exact place the entry's recursive delete is aimed at, runs the script, and
// reports whether the file survived.
function run(entries, { names = [], withSuite = [] } = {}) {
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
      if (withSuite.includes(entry))
        write(path.join(repo, entry.path, "e2e", "package.json"), "{}");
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

test("a run that selects no entry with an e2e folder fails rather than reporting a publish", () => {
  // The harness reads what this step produced. Exiting 0 having published nothing reads as a
  // satisfied prerequisite while providing none, and the install then fails far from the cause.
  const result = run([renamer, other]);
  assert.equal(result.status, 1, result.stdout + result.stderr);
  assert.match(result.stdout, /selected 0 of 2 catalog entries/);
  assert.match(result.stderr, /nothing to publish/);
});

test("a named run leaves every other entry alone", () => {
  const result = run([renamer, other], { names: ["Other"], withSuite: [renamer] });
  assert.equal(result.status, 1, result.stdout + result.stderr);
  assert.match(result.stderr, /nothing to publish/);
  assert.ok(result.kept, "the publish emptied an entry the run did not name");
});

test("a catalog path climbing out of the repository is refused before anything is deleted", () => {
  const outside = { ...renamer, path: "../outside-the-repo" };
  const result = run([outside], { withSuite: [outside] });
  assert.equal(result.status, 1, result.stdout + result.stderr);
  assert.match(result.stderr, /path must be repo-relative/);
  assert.ok(result.kept, "the publish emptied a directory outside the repository");
});
