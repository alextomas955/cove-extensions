// Nothing here contacts the registry.
import { test } from "node:test";
import assert from "node:assert/strict";
import fs from "node:fs";
import path from "node:path";
import { spawnSync } from "node:child_process";

import {
  compareSemver,
  highestDeclaredFloor,
  main,
  parseSemver,
  readCoveImageReference,
  readImageRevision,
  resolveCoveLegs,
  splitImageReference,
  splitReleaseChannels,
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

test("the strict-semver parser is the whole filter: every non-semver tag spelling parses to null", () => {
  for (const spelling of ["latest", "nightly", "sha-deadbeef", "1.1"]) {
    assert.equal(parseSemver(spelling), null, spelling);
  }

  assert.deepEqual(parseSemver("1.1.0"), {
    tag: "1.1.0",
    major: 1,
    minor: 1,
    patch: 0,
    prerelease: [],
  });
  assert.deepEqual(parseSemver("1.3.0-rc.2").prerelease, ["rc", "2"]);
});

test("ranking follows semver precedence, including the three pre-release rules", () => {
  const ranked = [
    "1.1.0",
    "1.0.0-alpha.1",
    "1.2.0-rc.2",
    "1.0.0",
    "1.1.1-dev.179",
    "1.0.0-1",
    "1.3.0-rc.2",
    "1.1.0-rc.1",
    "1.1.1-dev.175",
    "1.0.0-alpha",
  ]
    .map(parseSemver)
    .sort(compareSemver)
    .map((parsed) => parsed.tag);

  assert.deepEqual(ranked, [
    "1.0.0-1", // a numeric identifier ranks BELOW an alphanumeric one
    "1.0.0-alpha",
    "1.0.0-alpha.1", // a longer pre-release outranks a shorter prefix of itself
    "1.0.0", // a release outranks every pre-release of the same version
    "1.1.0-rc.1",
    "1.1.0",
    "1.1.1-dev.175",
    "1.1.1-dev.179",
    "1.2.0-rc.2",
    "1.3.0-rc.2",
  ]);
});

test("the GA/pre-release split puts every tag carrying a pre-release component in the pre-release bucket and nothing else", () => {
  const { ga, prerelease } = splitReleaseChannels(
    ["1.0.0", "1.1.0", "1.3.0-rc.2", "1.1.1-dev.175", "0.9.0"].map(parseSemver),
  );

  assert.deepEqual(
    ga.map((parsed) => parsed.tag),
    ["0.9.0", "1.0.0", "1.1.0"],
    "GA ascending, so the newest is last",
  );
  assert.deepEqual(
    prerelease.map((parsed) => parsed.tag),
    ["1.1.1-dev.175", "1.3.0-rc.2"],
  );
});

const roles = (result) => result.legs.map((leg) => [leg.role, leg.tag, leg.advisory]);

test("the three roles resolve to the floor, the newest GA and a pre-release newer than both", () => {
  const result = resolveCoveLegs({
    floor: "1.1.0",
    tags: ["1.0.0", "1.1.0", "1.2.0", "1.3.0-rc.2"],
  });

  assert.deepEqual(roles(result), [
    ["floor", "1.1.0", false],
    ["newest-ga", "1.2.0", false],
    ["newest-prerelease", "1.3.0-rc.2", true],
  ]);
});

test("the newest GA is the newest at or above the floor, never a newer tag below it", () => {
  // A patch of an older line is the newest tag here, and below the floor.
  const result = resolveCoveLegs({ floor: "1.1.0", tags: ["1.1.0", "1.2.0", "1.0.9"] });

  assert.deepEqual(roles(result), [
    ["floor", "1.1.0", false],
    ["newest-ga", "1.2.0", false],
  ]);
});

test("a pre-release that sorts below the newest GA names no leg", () => {
  // Older than the newest release, so it would test nothing new.
  const result = resolveCoveLegs({ floor: "1.1.0", tags: ["1.1.0", "1.2.0", "1.2.0-dev.9"] });

  assert.deepEqual(roles(result), [
    ["floor", "1.1.0", false],
    ["newest-ga", "1.2.0", false],
  ]);
});

test("roles resolving to one tag merge into one leg, so a leg count is a distinct-image count", () => {
  const result = resolveCoveLegs({ floor: "1.2.0", tags: ["1.1.0", "1.2.0"] });

  // Two legs on one image would look like coverage of two versions.
  assert.deepEqual(roles(result), [["floor+newest-ga", "1.2.0", false]]);
  assert.equal(result.examined.roles, 2);
});

test("a pre-release floor no GA reaches omits the GA role, and the merged leg still gates a merge", () => {
  // 1.9.0 is below the floor, so that role is dropped. The floor is also the newest pre-release, and the leg
  // still blocks.
  const result = resolveCoveLegs({ floor: "2.0.0-rc.1", tags: ["1.9.0", "2.0.0-rc.1"] });

  assert.deepEqual(roles(result), [["floor+newest-prerelease", "2.0.0-rc.1", false]]);
});

test("the examined tally counts what was read, so a report cannot describe a list it never saw", () => {
  const result = resolveCoveLegs({
    floor: "1.1.0",
    tags: ["latest", "1.0.0", "1.1.0", "1.2.0", "1.3.0-rc.2"],
  });

  assert.deepEqual(result.examined, { tags: 5, parsed: 4, ga: 3, prerelease: 1, roles: 3 });
});

test("a floor tag absent from the registry's tag list is refused, never defaulted to something near it", () => {
  // Otherwise this fails much later, when the image is pulled.
  assert.throws(
    () => resolveCoveLegs({ floor: "1.2.0", tags: ["1.1.0", "1.2.0-rc.1", "1.2.0-rc.2"] }),
    (error) => {
      assert.match(error.message, /1\.2\.0/);
      assert.match(error.message, /is not published on .+ as an exact tag/);
      return true;
    },
  );
});

test("a floor that is not strict semver is refused before it can reach a registry URL", () => {
  assert.throws(() => resolveCoveLegs({ floor: "1.2", tags: ["1.1.0"] }), /1\.2/);
});

test("a tag list from which nothing parses as strict semver is refused, naming how many were read", () => {
  // No legs would read as "nothing to test".
  assert.throws(
    () =>
      resolveCoveLegs({
        floor: "1.1.0",
        tags: ["latest", "nightly", "sha-abc123", "1.1"],
        source: "ghcr.io/o/r",
      }),
    (error) => {
      assert.match(error.message, /None of the 4 tag\(s\)/);
      assert.match(error.message, /ghcr\.io\/o\/r/);
      return true;
    },
  );
});

test("an empty tag list is refused, naming the registry and repository that was read", () => {
  assert.throws(() => resolveCoveLegs({ floor: "1.1.0", tags: [], source: "ghcr.io/o/r" }), {
    message: /ghcr\.io\/o\/r listed no tags at all/,
  });
});

// A role with nothing at or above the floor is absent, not counted.
for (const { name, floor, tags, legs, examined } of [
  {
    name: "the floor leg is the exact floor tag, and a newest GA equal to it collapses the two roles onto one image",
    floor: "1.1.0",
    tags: ["latest", "nightly", "1.0.0", "1.1.0", "1.3.0-rc.2"],
    legs: [
      { tag: "1.1.0", role: "floor+newest-ga", advisory: false },
      { tag: "1.3.0-rc.2", role: "newest-prerelease", advisory: true },
    ],
    examined: { tags: 5, parsed: 3, roles: 3 },
  },
  {
    name: "a newest GA above the floor yields three legs and three distinct images",
    floor: "1.1.0",
    tags: ["1.1.0", "1.2.0", "1.3.0-rc.2"],
    legs: [
      { tag: "1.1.0", role: "floor", advisory: false },
      { tag: "1.2.0", role: "newest-ga", advisory: false },
      { tag: "1.3.0-rc.2", role: "newest-prerelease", advisory: true },
    ],
    examined: { roles: 3 },
  },
  {
    name: "a floor above every published GA omits the newest-ga role rather than resolving it below the floor",
    floor: "1.3.0-rc.2",
    tags: ["1.0.0", "1.1.0", "1.2.0-rc.1", "1.3.0-rc.2", "latest"],
    legs: [{ tag: "1.3.0-rc.2", role: "floor+newest-prerelease", advisory: false }],
    examined: { roles: 2 },
  },
  {
    name: "a newest pre-release that sorts below the newest GA is not a leg, since that release superseded it",
    floor: "1.5.0",
    tags: ["1.4.1", "1.4.2-dev.188", "1.5.0"],
    legs: [{ tag: "1.5.0", role: "floor+newest-ga", advisory: false }],
    examined: { roles: 2 },
  },
]) {
  test(name, () => {
    const resolved = resolveCoveLegs({ floor, tags });

    assert.deepEqual(resolved.legs, legs);
    for (const [counter, value] of Object.entries(examined)) {
      assert.equal(resolved.examined[counter], value, counter);
    }
  });
}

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
  assert.throws(() => main(["--not-an-argument"]), /Unrecognised argument/);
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
});

test("highestDeclaredFloor throws on an empty list rather than resolving a ref nothing declared", () => {
  assert.throws(() => highestDeclaredFloor([]), /No extension floor was declared/);
});

test("highestDeclaredFloor throws on a lone unparseable floor, which a reduce alone would return unchecked", () => {
  // A reduce never calls back for a list of one.
  assert.throws(
    () => highestDeclaredFloor([{ entry: { name: "solo" }, floor: "not-a-version" }]),
    /solo declares a floor that is not a semver/,
  );
});
