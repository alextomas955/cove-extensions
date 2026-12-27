import { test } from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";

import {
  checkManifest,
  checkRegistry,
  checkSolution,
  checkUnique,
  validate,
} from "./validate-extension-repo.mjs";

const entry = {
  name: "Foo",
  id: "com.example.foo",
  path: "extensions/Foo",
  tagPrefix: "foo/",
  projectPath: "extensions/Foo/src/Foo/Foo.csproj",
  testProjectPath: "extensions/Foo/src/Foo.Tests/Foo.Tests.csproj",
  registryManifestPath: "extensions/Foo/registry/com.example.foo.json",
};
const manifest = {
  id: "com.example.foo",
  version: "0.3.0",
  minCoveVersion: "1.1.0",
  url: "https://example.invalid/foo",
  categories: ["utility"],
  entryDll: "Foo.dll",
  jsBundle: "index.mjs",
};
const SOLUTION = `<Solution>
  <Project Path="${entry.projectPath}" />
  <Project Path="extensions\\Foo\\src\\Foo.Tests\\Foo.Tests.csproj" />
</Solution>
`;

test("an id or tag prefix that two entries share is refused", () => {
  const other = { ...entry, name: "Bar", id: "com.example.bar", tagPrefix: "bar/" };
  assert.deepEqual(checkUnique([entry, other]), []);
  assert.deepEqual(checkUnique([entry, { ...other, id: entry.id }]), [
    "Bar: duplicate id com.example.foo",
  ]);
  assert.deepEqual(checkUnique([entry, { ...other, tagPrefix: entry.tagPrefix }]), [
    "Bar: duplicate tagPrefix foo/",
  ]);
});

test("each malformed manifest field is refused with its own reason", () => {
  assert.deepEqual(checkManifest(entry, manifest, "1.1.0"), []);
  for (const [overrides, reason] of [
    [{ id: "com.example.other" }, /does not match extension\.json id com\.example\.other/],
    [{ version: undefined }, /missing version/],
    [{ entryDll: undefined }, /missing entryDll/],
    [{ url: undefined }, /missing url/],
    [{ categories: [] }, /missing categories/],
    [{ categories: undefined }, /missing categories/],
    [{ categories: ["Utility"] }, /lowercase kebab-case: Utility/],
    [{ categories: ["file tools"] }, /lowercase kebab-case: file tools/],
    [{ minCoveVersion: undefined }, /must be a semantic version, found undefined/],
    [{ minCoveVersion: "1.0.0" }, /minCoveVersion 1\.0\.0 is below repo CoveMinVersion 1\.1\.0/],
  ]) {
    const errors = checkManifest(entry, { ...manifest, ...overrides }, "1.1.0");
    assert.equal(errors.length, 1, `${JSON.stringify(overrides)}: ${errors.join("; ")}`);
    assert.match(errors[0], reason);
  }
});

test("a tag prefix without its slash is refused, and so is a repo with no minimum Cove version", () => {
  assert.match(
    checkManifest({ ...entry, tagPrefix: "foo" }, manifest, "1.1.0")[0],
    /tagPrefix must end with \//,
  );
  assert.match(checkManifest(entry, manifest, undefined)[0], /CoveMinVersion must be a semantic/);
});

test("only the registry row for the current version is compared with the manifest's floor", () => {
  const current = { version: "0.3.0", minCoveVersion: "1.1.0" };
  const older = { version: "0.2.0", minCoveVersion: "1.0.0" };
  assert.deepEqual(checkRegistry(entry, manifest, { versions: [] }), []);
  assert.deepEqual(checkRegistry(entry, manifest, { versions: [current, older] }), []);

  const stale = { versions: [{ ...current, minCoveVersion: "1.0.0" }, older] };
  const errors = checkRegistry(entry, manifest, stale);
  assert.equal(errors.length, 1);
  assert.match(errors[0], /row 0\.3\.0 declares minCoveVersion 1\.0\.0, but .* declares 1\.1\.0/);
});

test("a project missing from the solution is refused, whichever separator the solution uses", () => {
  assert.deepEqual(checkSolution([entry], SOLUTION), []);
  assert.deepEqual(checkSolution([entry], SOLUTION.replace("Foo.Tests.csproj", "Bar.csproj")), [
    "com.example.foo: extensions/Foo/src/Foo.Tests/Foo.Tests.csproj is not declared in CoveExtensions.slnx",
  ]);
  // The attribute is not `Path`, so neither project may count as found.
  assert.equal(checkSolution([entry], SOLUTION.replaceAll("Path=", "Include=")).length, 2);
});

test("a whole repo passes, and fails once a project, the UI or the browser suite is missing", () => {
  const root = fs.mkdtempSync(path.join(os.tmpdir(), "validate-"));
  const write = (relative, content) => {
    fs.mkdirSync(path.dirname(path.join(root, relative)), { recursive: true });
    fs.writeFileSync(path.join(root, relative), content);
  };
  const { name, id, path: entryPath, tagPrefix } = entry;
  const uiPath = "extensions/Foo/src/Foo.Ui";
  write(
    "extensions/catalog.json",
    JSON.stringify({ extensions: [{ name, id, path: entryPath, tagPrefix }] }),
  );
  write("extensions/Foo/src/Foo/extension.json", JSON.stringify(manifest));
  write("Directory.Build.props", "<Project><CoveMinVersion>1.1.0</CoveMinVersion></Project>");
  write("CoveExtensions.slnx", SOLUTION);
  write(entry.projectPath, "<Project />");
  write(entry.testProjectPath, "<Project />");
  write(`${uiPath}/package.json`, "{}");
  const suitePath = "extensions/Foo/e2e";
  write(`${suitePath}/package.json`, "{}");
  write(entry.registryManifestPath, JSON.stringify({ versions: [] }));
  assert.deepEqual(validate(root), []);

  write(
    entry.registryManifestPath,
    JSON.stringify({ versions: [{ version: "0.3.0", minCoveVersion: "1.0.0" }] }),
  );
  const paths = [entry.projectPath, entry.testProjectPath, uiPath, suitePath];
  for (const missing of paths) {
    fs.rmSync(path.join(root, missing), { recursive: true });
  }
  const errors = validate(root);
  assert.equal(errors.length, 5, errors.join("; "));
  for (const missing of paths) {
    assert.ok(errors.includes(`${id}: ${missing} does not exist`), errors.join("; "));
  }
});
