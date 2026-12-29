// Prints the Cove versions that each extension is tested against, from the floor in its manifest and the tags of
// the released image. The JSON goes to stdout, because a workflow parses it, and the report to stderr.
import process from "node:process";
import semver from "semver";
import { readCoveImageReference, readExtensionFloors, skopeo } from "./cove-versions.mjs";

/** `semver.valid` also takes `v1.2.0`, which is another tag than `1.2.0`. */
export const isVersion = (tag) => semver.valid(tag) === tag;

/** Throws on a bad value. A default would test a version that nobody chose. */
export function resolveCoveLegs({ floor, tags, source = "the registry tag list" }) {
  if (!isVersion(floor)) {
    throw new Error(
      `The declared floor '${floor}' is not a strict X.Y.Z semver version, so it cannot name an image tag.`,
    );
  }

  if (tags.length === 0) {
    throw new Error(`${source} listed no tags at all, so no version leg can be resolved.`);
  }

  // Tags such as `latest`, `nightly` and `1.9` are no version, so nothing has to list them.
  const versions = semver.sort(tags.filter(isVersion));
  if (versions.length === 0) {
    throw new Error(
      `None of the ${tags.length} tag(s) on ${source} parse as strict X.Y.Z semver, so no version leg can be resolved.`,
    );
  }

  if (!versions.includes(floor)) {
    throw new Error(
      `The declared floor '${floor}' is not published on ${source} as an exact tag (${versions.length} semver tag(s) read). A floor leg pointing at a tag that is not there would fail later, as an image pull or a checkout with no such version.`,
    );
  }

  const ga = versions.filter((version) => semver.prerelease(version) === null);
  const prerelease = versions.filter((version) => semver.prerelease(version) !== null);
  // Below the floor Cove refuses to load the extension, and every route answers 404. So with no release at or
  // above the floor there is no such leg.
  const newestGa = ga.findLast((version) => semver.gte(version, floor));
  // A dev build is numbered after the release before it, so the newest one can be older than the newest
  // release.
  const candidate = prerelease.at(-1);
  const newestPrerelease =
    candidate !== undefined && (newestGa === undefined || semver.gt(candidate, newestGa))
      ? candidate
      : undefined;

  const roles = [{ tag: floor, role: "floor", advisory: false }];
  if (newestGa !== undefined) {
    roles.push({ tag: newestGa, role: "newest-ga", advisory: false });
  }
  // Advisory, because a defect in an unreleased Cove must not block a merge here.
  if (newestPrerelease !== undefined) {
    roles.push({ tag: newestPrerelease, role: "newest-prerelease", advisory: true });
  }

  // Two roles on one tag make one leg. It is advisory only when both roles are.
  const legs = [];
  for (const candidate of roles) {
    const existing = legs.find((leg) => leg.tag === candidate.tag);
    if (existing === undefined) {
      legs.push({ ...candidate });
      continue;
    }
    existing.role = `${existing.role}+${candidate.role}`;
    existing.advisory = existing.advisory && candidate.advisory;
  }

  return {
    legs,
    examined: {
      tags: tags.length,
      parsed: versions.length,
      ga: ga.length,
      prerelease: prerelease.length,
      roles: roles.length,
    },
  };
}

function main() {
  const image = readCoveImageReference();
  const source = `${image.registry}/${image.repository}`;
  const { Tags: tags } = JSON.parse(skopeo(["list-tags", `docker://${source}`]));

  console.error(`${source} lists ${tags.length} tag(s)`);
  const include = [];
  for (const { entry, floor } of readExtensionFloors()) {
    const { legs, examined } = resolveCoveLegs({ floor, tags, source });
    console.error(
      `${entry.name}: floor ${floor} (from ${entry.manifestPath}); of ${examined.tags} tag(s) ${examined.parsed} parse as strict semver (${examined.ga} GA, ${examined.prerelease} pre-release)`,
    );
    for (const leg of legs) {
      const merged = leg.role.split("+");
      console.error(
        `  leg ${leg.role}: ${leg.tag}${leg.advisory ? " (advisory)" : ""}${
          merged.length > 1 ? ` - ${merged.length} roles resolved to this one image` : ""
        }`,
      );
      include.push({ extension: entry, cove: leg });
    }
    console.error(
      `  ${legs.length} distinct image(s) from ${examined.roles} role(s) for ${entry.name}`,
    );
  }
  process.stdout.write(`${JSON.stringify({ include })}\n`);
}

if (import.meta.main) {
  try {
    main();
  } catch (error) {
    console.error(`cove-legs: ${error.message}`);
    process.exitCode = 1;
  }
}
