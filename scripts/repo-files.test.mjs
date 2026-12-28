import { test } from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";

import { parseMsBuildProperties, readCatalog } from "./repo-files.mjs";

test("the property reader expands a $(Name) reference to the value already read", () => {
  const props = parseMsBuildProperties(`
    <Project><PropertyGroup>
      <CoveMinVersion>1.1.0</CoveMinVersion>
      <CoveSdkVersion Condition="'$(CoveSdkVersion)' == ''">$(CoveMinVersion)</CoveSdkVersion>
    </PropertyGroup></Project>
  `);

  assert.equal(props.CoveSdkVersion, "1.1.0");
});

const entry = {
  name: "Foo",
  id: "com.example.foo",
  path: "extensions/Foo",
  tagPrefix: "foo-bar/",
  artifacts: ["extension.json"],
};

function catalogFixture(extensions, files = {}) {
  const root = fs.mkdtempSync(path.join(os.tmpdir(), "repo-files-"));
  const write = (relative, value) => {
    fs.mkdirSync(path.dirname(path.join(root, relative)), { recursive: true });
    fs.writeFileSync(path.join(root, relative), JSON.stringify(value));
  };
  write("extensions/catalog.json", { extensions });
  for (const [relative, value] of Object.entries(files)) write(relative, value);
  return root;
}

test("a catalog entry gets every path that follows from its name and id", () => {
  const root = catalogFixture([entry], {
    "extensions/Foo/src/Foo/extension.json": { jsBundle: "index.mjs" },
    "extensions/Foo/e2e/package.json": {},
  });

  assert.deepEqual(readCatalog(root), [
    {
      ...entry,
      projectPath: "extensions/Foo/src/Foo/Foo.csproj",
      testProjectPath: "extensions/Foo/src/Foo.Tests/Foo.Tests.csproj",
      manifestPath: "extensions/Foo/src/Foo/extension.json",
      uiPath: "extensions/Foo/src/Foo.Ui",
      registryManifestPath: "extensions/Foo/registry/com.example.foo.json",
      e2ePath: "extensions/Foo/e2e",
      e2eProject: "foo-bar",
    },
  ]);
});

test("an entry with no jsBundle has no uiPath, and one with no e2e folder has no e2ePath", () => {
  const [read] = readCatalog(
    catalogFixture([entry], { "extensions/Foo/src/Foo/extension.json": {} }),
  );
  assert.equal(read.uiPath, undefined);
  assert.equal(read.e2ePath, undefined);
});

test("a catalog that cannot name an extension's files is refused with the reason", () => {
  for (const [extensions, reason] of [
    [[], /has no extensions/],
    [[{ ...entry, id: undefined }], /Foo: missing id/],
    [[{ ...entry, path: undefined }], /com\.example\.foo: missing path/],
    [[entry], /extensions\/Foo\/src\/Foo\/extension\.json does not exist/],
    ...["/etc/extensions", "C:/extensions", "extensions/../../outside", "..\\outside"].map(
      (value) => [[{ ...entry, path: value }], /path must be repo-relative/],
    ),
  ]) {
    assert.throws(() => readCatalog(catalogFixture(extensions)), reason);
  }
});
