import { test } from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import os from "node:os";
import path from "node:path";

import {
  checkReleaseTag,
  filterLegs,
  listField,
  registryFile,
  releaseNotes,
  selectEntries,
  shardLegs,
} from "./ci-catalog.mjs";

const renamer = {
  name: "Renamer",
  id: "com.example.renamer",
  path: "extensions/Renamer",
  tagPrefix: "renamer/",
  uiPath: "extensions/Renamer/src/Renamer.Ui",
};
const other = {
  name: "Other",
  id: "com.example.other",
  path: "extensions/Other",
  tagPrefix: "other/",
};

const manifest = {
  id: renamer.id,
  name: "Renamer",
  description: "Renames files.",
  author: "someone",
  url: "https://github.com/someone/extensions",
  iconUrl: "https://example.invalid/renamer.svg",
  categories: ["tools"],
  minCoveVersion: "1.9.0",
  entryDll: "Renamer.dll",
};

const CHANGELOG = `# Changelog

User-facing changes, newest first.

## 1.2.0 - Faster renames

**Run \`npm\` first.** Then
upgrade.

Nothing else changed.

- Renames are faster.

### Before you upgrade

Nothing to do.

## 1.1.0

- Older.

## 1.0.0
`;

function fixture({ manifestVersion = "1.2.0", changelog = CHANGELOG } = {}) {
  const root = fs.mkdtempSync(path.join(os.tmpdir(), "ci-catalog-"));
  const write = (relative, value) => {
    fs.mkdirSync(path.dirname(path.join(root, relative)), { recursive: true });
    fs.writeFileSync(path.join(root, relative), JSON.stringify(value));
  };
  write("extensions/catalog.json", { schemaVersion: 1, extensions: [renamer, other] });
  write("extensions/Renamer/src/Renamer/extension.json", { ...manifest, version: manifestVersion });
  write("extensions/Other/src/Other/extension.json", { id: other.id });
  fs.writeFileSync(path.join(root, renamer.path, "CHANGELOG.md"), changelog);
  return root;
}

test("a branch or pull-request ref selects every entry, a release tag only the one it names", () => {
  const entries = [renamer, other];
  assert.deepEqual(selectEntries(entries, "refs/pull/7/merge"), entries);
  assert.deepEqual(selectEntries(entries, "refs/heads/main"), entries);
  assert.deepEqual(selectEntries(entries, "refs/tags/renamer/v1.2.0"), [renamer]);
});

test("a release tag agreeing with the manifest passes", () => {
  const line = checkReleaseTag(fixture(), "refs/tags/renamer/v1.2.0");
  assert.match(line, /releases com\.example\.renamer 1\.2\.0/);
});

test("a release tag is refused when it matches no prefix or carries no semver version", () => {
  assert.throws(() => checkReleaseTag(fixture(), "refs/tags/nothing/v1.2.0"), /matched 0/);
  assert.throws(() => checkReleaseTag(fixture(), "refs/tags/renamer/v1.2"), /not valid semver/);
});

test("a release tag is refused when the manifest declares a different version", () => {
  assert.throws(
    () => checkReleaseTag(fixture({ manifestVersion: "1.1.0" }), "refs/tags/renamer/v1.2.0"),
    /declares version 1\.1\.0/,
  );
});

test("release notes are the tagged version's own changelog section", () => {
  const root = fixture();
  assert.equal(
    releaseNotes(root, "refs/tags/renamer/v1.2.0"),
    "## 1.2.0 - Faster renames\n\n**Run `npm` first.** Then\nupgrade.\n\nNothing else changed.\n\n- Renames are faster.\n\n### Before you upgrade\n\nNothing to do.",
  );
  assert.equal(releaseNotes(root, "refs/tags/renamer/v1.1.0"), "## 1.1.0\n\n- Older.");
});

test("a release whose changelog section is missing or empty is refused", () => {
  assert.throws(
    () => releaseNotes(fixture(), "refs/tags/renamer/v1.2.1"),
    /extensions\/Renamer\/CHANGELOG\.md has no text under a "## 1\.2\.1" heading/,
  );
  assert.throws(() => releaseNotes(fixture(), "refs/tags/renamer/v1.0.0"), /"## 1\.0\.0" heading/);
  assert.throws(
    () => checkReleaseTag(fixture({ changelog: "# Changelog\n" }), "refs/tags/renamer/v1.2.0"),
    /"## 1\.2\.0" heading/,
  );
});

test("the registry file of a first release takes every field from the manifest and the changelog", () => {
  assert.deepEqual(registryFile(fixture(), "refs/tags/renamer/v1.2.0", null), {
    id: "com.example.renamer",
    sourceManifestUrl:
      "https://raw.githubusercontent.com/someone/extensions/main/extensions/Renamer/src/Renamer/extension.json",
    name: "Renamer",
    description: "Renames files.",
    author: "someone",
    iconUrl: "https://example.invalid/renamer.svg",
    repositoryUrl: "https://github.com/someone/extensions",
    categories: ["tools"],
    versions: [
      {
        version: "1.2.0",
        changelog: "Run npm first. Then upgrade. Nothing else changed.",
        minCoveVersion: "1.9.0",
        downloadUrl:
          "https://github.com/someone/extensions/releases/download/renamer/v1.2.0/com.example.renamer-1.2.0.zip",
      },
    ],
  });
});

test("the registry file of a later release keeps the published file and adds one row on top", () => {
  const older = { version: "1.1.0", checksum: "sha256:00", releasedAt: "2026-01-01T00:00:00Z" };
  const published = { id: renamer.id, screenshots: [], versions: [older] };
  const file = registryFile(fixture(), "refs/tags/renamer/v1.2.0", published);
  assert.deepEqual({ ...file, versions: file.versions.slice(1) }, published);
  assert.equal(file.versions[0].version, "1.2.0");
});

test("the registry file stays as published when it already has the version", () => {
  const published = { id: renamer.id, versions: [{ version: "1.2.0", checksum: "sha256:00" }] };
  assert.deepEqual(registryFile(fixture(), "refs/tags/renamer/v1.2.0", published), published);
});

// Its floor would be the one of another version.
test("the registry file is refused in a checkout of another version", () => {
  assert.throws(
    () => registryFile(fixture({ manifestVersion: "1.3.0" }), "refs/tags/renamer/v1.2.0", null),
    /declares version 1\.3\.0/,
  );
});

test("a release whose changelog section has no introduction is refused", () => {
  assert.throws(
    () => checkReleaseTag(fixture({ manifestVersion: "1.1.0" }), "refs/tags/renamer/v1.1.0"),
    /"## 1\.1\.0" must start with a paragraph/,
  );
});

test("legs are filtered to the tagged entry, and an empty result is refused", () => {
  const legs = {
    include: [
      { extension: renamer, cove: { tag: "1.4.1", role: "floor", advisory: false } },
      { extension: other, cove: { tag: "1.4.1", role: "floor", advisory: false } },
    ],
  };
  assert.equal(filterLegs(legs, [renamer, other], "refs/pull/1/merge").include.length, 2);
  assert.deepEqual(
    filterLegs(legs, [renamer, other], "refs/tags/renamer/v1.0.0").include.map(
      (leg) => leg.extension.id,
    ),
    [renamer.id],
  );
  assert.throws(() => filterLegs({ include: [] }, [renamer], "refs/pull/1/merge"), /no leg/);
});

test("a leg is split into the declared shards, except the smoke leg and an entry declaring none", () => {
  const sharded = { ...renamer, e2eShards: 3 };
  const legs = {
    include: [
      { extension: sharded, cove: { tag: "1.4.1", role: "floor", advisory: false } },
      { extension: sharded, cove: { tag: "1.5.0", role: "newest-ga", advisory: false } },
      { extension: other, cove: { tag: "1.4.1", role: "floor", advisory: false } },
    ],
  };
  assert.deepEqual(
    shardLegs(legs).include.map(
      (leg) => `${leg.extension.name} ${leg.cove.tag} ${leg.shard.index}/${leg.shard.total}`,
    ),
    [
      "Renamer 1.4.1 1/3",
      "Renamer 1.4.1 2/3",
      "Renamer 1.4.1 3/3",
      "Renamer 1.5.0 1/1",
      "Other 1.4.1 1/1",
    ],
  );
});

test("a shard count that would drop the browser tests is refused", () => {
  const legs = { include: [{ extension: { ...renamer, e2eShards: 0 }, cove: { role: "floor" } }] };
  assert.throws(() => shardLegs(legs), /Renamer declares e2eShards 0/);
});

test("a field list skips entries without the field and refuses an empty list", () => {
  assert.deepEqual(listField([renamer, other], "uiPath"), [renamer.uiPath]);
  assert.throws(() => listField([other], "uiPath"), /No catalog entry has uiPath/);
});
