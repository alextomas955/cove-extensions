// Nothing here contacts the registry.
import { test } from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import path from "node:path";
import { spawnSync } from "node:child_process";

import {
  highestDeclaredFloor,
  main,
  readCoveImageReference,
  readImageRevision,
  splitImageReference,
} from "./cove-versions.mjs";
import { parseMsBuildProperties } from "./repo-files.mjs";

const repoRoot = path.resolve(import.meta.dirname, "..");

test("an image reference splits into its registry host and repository", () => {
  assert.deepEqual(splitImageReference("ghcr.io/yourcove/cove-app"), {
    registry: "ghcr.io",
    repository: "yourcove/cove-app",
  });
});

test("a URL or a host-less reference is refused rather than defaulted to some other registry", () => {
  assert.throws(() => splitImageReference("https://ghcr.io/yourcove/cove-app"), /not a URL/);
  assert.throws(() => splitImageReference("cove-app"), /names no registry host/);
  assert.throws(() => splitImageReference(""), /empty/);
});

test("the real Directory.Build.props declares the image repository", () => {
  // The real file, because a copy would not show a renamed property.
  const propsPath = path.join(repoRoot, "Directory.Build.props");
  const props = parseMsBuildProperties(fs.readFileSync(propsPath, "utf8"));

  assert.ok(
    (props.CoveTestImageRepository ?? "") !== "",
    "Directory.Build.props must declare a non-empty CoveTestImageRepository",
  );

  assert.doesNotThrow(() => readCoveImageReference(propsPath));
});

test("an image's source commit is read from its revision label, for the linux/amd64 image", () => {
  const revision = "f74f4dd2aa42389d0dc689122b2fd842aef62b15";
  let args;
  const found = readImageRevision("ghcr.io/o/app", "1.5.1-dev.3", (passed) => {
    args = passed;
    return `${revision}\n`;
  });

  assert.equal(found, revision);
  assert.equal(args.at(-1), "docker://ghcr.io/o/app:1.5.1-dev.3");
  assert.equal(args[args.indexOf("--override-os") + 1], "linux");
  assert.equal(args[args.indexOf("--override-arch") + 1], "amd64");
});

test("a missing revision label, or one that is not a full commit hash, is refused", () => {
  // skopeo prints an empty line, and exits 0, for an image without the label.
  for (const printed of ["\n", "main\n", "f74f4dd\n"]) {
    assert.throws(
      () => readImageRevision("ghcr.io/o/app", "1.5.1-dev.3", () => printed),
      /no org\.opencontainers\.image\.revision label holding a full commit hash/,
    );
  }
});

test("an unrecognised argument is refused with the usage line rather than ignored", () => {
  assert.throws(() => main(["--not-an-argument"]), /^Error: Usage: cove-versions\.mjs/);
});

// Read from the files and not through the module, which would agree with itself.
function committedFloors() {
  const catalogPath = path.join(repoRoot, "extensions", "catalog.json");
  const catalog = JSON.parse(fs.readFileSync(catalogPath, "utf8"));
  return catalog.extensions.map((entry) => {
    const manifestPath = `${entry.path}/src/${entry.name}/extension.json`;
    const manifest = JSON.parse(fs.readFileSync(path.join(repoRoot, manifestPath), "utf8"));
    return { entry, manifestPath, floor: manifest.minCoveVersion };
  });
}

test("the offline modes print exactly what the workflows read off stdout", () => {
  // The workflows read stdout, so nothing else may be in it.
  const script = path.join(import.meta.dirname, "cove-versions.mjs");
  const run = (flag) => spawnSync(process.execPath, [script, flag], { encoding: "utf8" });
  const declared = committedFloors();

  const ref = run("--cove-ref");
  assert.equal(ref.status, 0, ref.stderr);
  assert.match(ref.stdout, /^ref=v\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?\n$/);
  for (const { entry, floor, manifestPath } of declared) {
    assert.ok(
      ref.stderr.includes(`${entry.name} declares floor ${floor} (from ${manifestPath})`),
      `the per-extension report must reach stderr, got: ${ref.stderr}`,
    );
  }

  const release = spawnSync(process.execPath, [script, "--source-ref", "1.5.0"], {
    encoding: "utf8",
  });
  assert.equal(release.status, 0, release.stderr);
  assert.equal(release.stdout, "ref=v1.5.0\n", "a release reads no registry and is its v-tag");

  const floors = run("--floors-only");
  assert.equal(floors.status, 0, floors.stderr);
  assert.deepEqual(
    JSON.parse(floors.stdout).include.map((leg) => [leg.extension.id, leg.cove]),
    declared.map(({ entry, floor }) => [entry.id, { tag: floor, role: "floor", advisory: false }]),
  );
});

test("highestDeclaredFloor picks the highest declared floor by semver, not by string order", () => {
  const declared = [
    { entry: { name: "a" }, floor: "1.9.9" },
    { entry: { name: "b" }, floor: "1.10.0" },
    { entry: { name: "c" }, floor: "1.2.3" },
  ];
  assert.equal(highestDeclaredFloor(declared).floor, "1.10.0");
});

test("highestDeclaredFloor ranks a release above a prerelease of the same version", () => {
  const declared = [
    { entry: { name: "a" }, floor: "2.0.0-rc.1" },
    { entry: { name: "b" }, floor: "2.0.0" },
  ];
  assert.equal(highestDeclaredFloor(declared).floor, "2.0.0");
  assert.equal(highestDeclaredFloor(declared.toReversed()).floor, "2.0.0");
});

test("highestDeclaredFloor ranks the numbers of two prereleases by value", () => {
  const declared = [
    { entry: { name: "a" }, floor: "2.0.0-rc.10" },
    { entry: { name: "b" }, floor: "2.0.0-rc.9" },
    { entry: { name: "c" }, floor: "1.10.0" },
  ];
  assert.equal(highestDeclaredFloor(declared).floor, "2.0.0-rc.10");
});

test("highestDeclaredFloor throws on an empty list rather than resolving a ref nothing declared", () => {
  assert.throws(() => highestDeclaredFloor([]), /No extension floor was declared/);
});

test("highestDeclaredFloor throws on a floor that is not a version, also when it is the only one", () => {
  assert.throws(
    () => highestDeclaredFloor([{ entry: { name: "solo" }, floor: "not-a-version" }]),
    /solo declares a floor that is not a semver/,
  );
});
