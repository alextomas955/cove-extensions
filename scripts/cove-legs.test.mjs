// Nothing here contacts the registry.
import { test } from "node:test";
import assert from "node:assert/strict";
import { resolveCoveLegs } from "./cove-legs.mjs";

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
        tags: ["latest", "nightly", "sha-abc123", "v1.1.0", "1.1"],
        source: "ghcr.io/o/r",
      }),
    (error) => {
      assert.match(error.message, /None of the 5 tag\(s\)/);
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
