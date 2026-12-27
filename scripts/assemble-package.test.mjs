// The fixture's file names differ from any real extension's, so a passing case proves the resolution
// came from the catalog rather than from a name baked into the packer.
import { test } from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import { spawnSync } from "node:child_process";

import { assemblePackage } from "./assemble-package.mjs";

const ID = "com.example.fixture";
const EXTENSION = "extensions/Fixture";
const DECLARED = [
  "extension.json",
  "bundle.mjs",
  "Fixture.dll",
  "Fixture.deps.json",
  "README.md",
  "LICENSE",
];

function fixture({ artifacts = DECLARED } = {}) {
  const root = fs.mkdtempSync(path.join(os.tmpdir(), "assemble-package-"));
  const files = {
    "extensions/catalog.json": JSON.stringify({
      extensions: [{ name: "Fixture", id: ID, path: EXTENSION, tagPrefix: "fixture/", artifacts }],
    }),
    [`${EXTENSION}/src/Fixture/extension.json`]: JSON.stringify({
      id: ID,
      version: "0.1.0",
      entryDll: "Fixture.dll",
      jsBundle: "bundle.mjs",
    }),
    [`${EXTENSION}/src/Fixture.Ui/dist/bundle.mjs`]: "from the UI build",
    [`${EXTENSION}/README.md`]: "# Fixture",
    LICENSE: "from the repo root",
    "publish/Fixture.dll": "MZ",
    "publish/Fixture.deps.json": "{}",
    "publish/Fixture.pdb": "symbols",
    "publish/bundle.mjs": "stale",
    "publish/extension.json": "stale",
  };
  for (const [name, content] of Object.entries(files)) write(path.join(root, name), content);
  return { root, publishDir: path.join(root, "publish"), packageDir: path.join(root, "package") };
}

function write(file, content) {
  fs.mkdirSync(path.dirname(file), { recursive: true });
  fs.writeFileSync(file, content);
}

function assemble(dirs) {
  return assemblePackage({ ...dirs, id: ID, version: "4.5.6" });
}

const packaged = (dirs, name) => fs.readFileSync(path.join(dirs.packageDir, name), "utf8");

test("ships exactly the declared files, so debug symbols beside them stay out", () => {
  const dirs = fixture();
  assert.deepEqual(
    assemble(dirs).map((file) => file.name),
    DECLARED,
  );
  assert.deepEqual(fs.readdirSync(dirs.packageDir).sort(), [...DECLARED].sort());
});

test("the bundle comes from the UI build and the licence from the repo root", () => {
  const dirs = fixture();
  assemble(dirs);
  assert.equal(packaged(dirs, "bundle.mjs"), "from the UI build");
  assert.equal(packaged(dirs, "LICENSE"), "from the repo root");
});

test("the packaged manifest is the source one with the release version", () => {
  const dirs = fixture();
  assemble(dirs);
  assert.deepEqual(JSON.parse(packaged(dirs, "extension.json")), {
    id: ID,
    version: "4.5.6",
    entryDll: "Fixture.dll",
    jsBundle: "bundle.mjs",
  });
});

test("every declared file that is missing is named, and nothing is written", () => {
  // No other file may come from the repo root, or an unrelated one there would ship.
  const dirs = fixture({ artifacts: [...DECLARED, "Absent.dll", "settings.json"] });
  write(path.join(dirs.root, "settings.json"), "{}");
  assert.throws(() => assemble(dirs), /not found: Absent\.dll .*; settings\.json /);
  assert.equal(fs.existsSync(dirs.packageDir), false);
});

test("a package without the manifest, the entry assembly or the UI bundle is refused", () => {
  for (const name of ["extension.json", "Fixture.dll", "bundle.mjs"]) {
    const dirs = fixture({ artifacts: DECLARED.filter((declared) => declared !== name) });
    assert.throws(() => assemble(dirs), new RegExp(`do not name ${name}`));
  }
});

test("a package directory that is not empty is refused and left as it was", () => {
  const dirs = fixture();
  write(path.join(dirs.packageDir, "Leftover.dll"), "MZ");
  assert.throws(() => assemble(dirs), /package directory is not empty/);
  assert.deepEqual(fs.readdirSync(dirs.packageDir), ["Leftover.dll"]);
});

test("the command line assembles a package, and fails without its arguments", () => {
  const dirs = fixture();
  // The script takes the repo from its own location.
  for (const module of ["assemble-package.mjs", "repo-files.mjs"]) {
    write(
      path.join(dirs.root, "scripts", module),
      fs.readFileSync(path.join(import.meta.dirname, module)),
    );
  }
  const run = (args) =>
    spawnSync(process.execPath, ["scripts/assemble-package.mjs", ...args], {
      cwd: dirs.root,
      encoding: "utf8",
    });

  const usage = run([]);
  assert.equal(usage.status, 1);
  assert.match(usage.stderr, /Usage:/);

  const args = ["--publish-dir", "publish", "--package-dir", "package", "--version", "4.5.6"];
  const result = run([...args, "--extension", ID]);
  assert.equal(result.status, 0, result.stderr);
  assert.deepEqual(fs.readdirSync(dirs.packageDir).sort(), [...DECLARED].sort());
});
