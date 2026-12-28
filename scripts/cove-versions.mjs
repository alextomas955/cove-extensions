// The Cove versions each extension is tested against, from the floor in its manifest and the tags of the
// released image.
import { execFileSync } from "node:child_process";
import fs from "node:fs";
import path from "node:path";
import process from "node:process";
import { parseMsBuildProperties, readCatalog, readJson } from "./repo-files.mjs";

const repoRoot = path.resolve(import.meta.dirname, "..");

const DEFAULT_PROPS_PATH = path.join(repoRoot, "Directory.Build.props");

/** Throws when the reference names no registry, instead of taking Docker Hub. */
export function splitImageReference(reference) {
  const value = String(reference ?? "").trim();
  if (value === "") throw new Error("The Cove test image repository is empty.");
  if (/^[A-Za-z][A-Za-z0-9+.-]*:\/\//.test(value)) {
    throw new Error(
      `The Cove test image repository must be a bare image reference, not a URL: '${value}'.`,
    );
  }
  const slash = value.indexOf("/");
  if (slash <= 0) {
    throw new Error(
      `The Cove test image repository '${value}' names no registry host (expected e.g. ghcr.io/owner/name).`,
    );
  }
  const registry = value.slice(0, slash);
  const repository = value.slice(slash + 1);
  if (!/^[A-Za-z0-9.-]+(?::\d+)?$/.test(registry)) {
    throw new Error(`The Cove test image registry host '${registry}' is not a plain host name.`);
  }
  if (repository === "")
    throw new Error(`The Cove test image reference '${value}' names no repository.`);
  return { registry, repository };
}

// Tags such as `latest`, `nightly` and `1.9` do not parse, so nothing has to list them.
const CORE_NUMBER = /^(?:0|[1-9]\d*)$/;
const PRERELEASE_IDENTIFIER = /^(?:0|[1-9]\d*|\d*[A-Za-z-][0-9A-Za-z-]*)$/;
const BUILD_IDENTIFIER = /^[0-9A-Za-z-]+$/;

/** Null for a tag that is not strict semver. */
export function parseSemver(tag) {
  const text = String(tag ?? "");
  const plus = text.indexOf("+");
  const withoutBuild = plus === -1 ? text : text.slice(0, plus);
  const build = plus === -1 ? [] : text.slice(plus + 1).split(".");
  if (!build.every((id) => BUILD_IDENTIFIER.test(id))) return null;

  // A pre-release identifier can itself contain hyphens.
  const hyphen = withoutBuild.indexOf("-");
  const core = hyphen === -1 ? withoutBuild : withoutBuild.slice(0, hyphen);
  const prerelease = hyphen === -1 ? [] : withoutBuild.slice(hyphen + 1).split(".");
  const numbers = core.split(".");
  if (numbers.length !== 3 || !numbers.every((part) => CORE_NUMBER.test(part))) return null;
  if (!prerelease.every((id) => PRERELEASE_IDENTIFIER.test(id))) return null;

  const [major, minor, patch] = numbers.map(Number);
  return { tag, major, minor, patch, prerelease };
}

/** Ascending, by the precedence rules of semver. */
export function compareSemver(a, b) {
  if (a.major !== b.major) return a.major - b.major;
  if (a.minor !== b.minor) return a.minor - b.minor;
  if (a.patch !== b.patch) return a.patch - b.patch;
  return comparePrerelease(a.prerelease, b.prerelease);
}

function comparePrerelease(left, right) {
  if (left.length === 0 || right.length === 0) return right.length - left.length;
  for (let i = 0; i < Math.min(left.length, right.length); i += 1) {
    const order = comparePrereleaseIdentifier(left[i], right[i]);
    if (order !== 0) return order;
  }
  return left.length - right.length;
}

function comparePrereleaseIdentifier(left, right) {
  const leftNumeric = /^\d+$/.test(left);
  const rightNumeric = /^\d+$/.test(right);
  if (leftNumeric && rightNumeric) return Number(left) - Number(right);
  if (leftNumeric !== rightNumeric) return leftNumeric ? -1 : 1;
  if (left === right) return 0;
  return left < right ? -1 : 1;
}

/** Each list ascending, so the newest is last. */
export function splitReleaseChannels(parsed) {
  const sorted = [...parsed].sort(compareSemver);
  return {
    ga: sorted.filter((version) => version.prerelease.length === 0),
    prerelease: sorted.filter((version) => version.prerelease.length > 0),
  };
}

/** Throws on a bad value. A default would test a version that nobody chose. */
export function resolveCoveLegs({ floor, tags, source = "the registry tag list" }) {
  const parsedFloor = parseSemver(floor);
  if (parsedFloor === null) {
    throw new Error(
      `The declared floor '${floor}' is not a strict X.Y.Z semver version, so it cannot name an image tag.`,
    );
  }

  const list = Array.isArray(tags) ? tags : [];
  if (list.length === 0) {
    throw new Error(`${source} listed no tags at all, so no version leg can be resolved.`);
  }

  const parsed = list.map(parseSemver).filter((version) => version !== null);
  if (parsed.length === 0) {
    throw new Error(
      `None of the ${list.length} tag(s) on ${source} parse as strict X.Y.Z semver, so no version leg can be resolved.`,
    );
  }

  if (!parsed.some((version) => version.tag === floor)) {
    throw new Error(
      `The declared floor '${floor}' is not published on ${source} as an exact tag (${parsed.length} semver tag(s) read). A floor leg pointing at a tag that is not there would fail later, as an image pull or a checkout with no such version.`,
    );
  }

  const { ga, prerelease } = splitReleaseChannels(parsed);
  // Below the floor Cove refuses to load the extension, and every route answers 404. So with no release at or
  // above the floor there is no such leg.
  const newestGa = ga.findLast((version) => compareSemver(version, parsedFloor) >= 0);
  // A dev build is numbered after the release before it, so the newest one can be older than the newest
  // release.
  const candidate = prerelease.at(-1);
  const newestPrerelease =
    candidate !== undefined && (newestGa === undefined || compareSemver(candidate, newestGa) > 0)
      ? candidate
      : undefined;

  const roles = [{ tag: floor, role: "floor", advisory: false }];
  if (newestGa !== undefined) {
    roles.push({ tag: newestGa.tag, role: "newest-ga", advisory: false });
  }
  // Advisory, because a defect in an unreleased Cove must not block a merge here.
  if (newestPrerelease !== undefined) {
    roles.push({ tag: newestPrerelease.tag, role: "newest-prerelease", advisory: true });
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
      tags: list.length,
      parsed: parsed.length,
      ga: ga.length,
      prerelease: prerelease.length,
      roles: roles.length,
    },
  };
}

/** Throws on an empty list or a bad floor. A default would check out a version that nothing declares. */
export function highestDeclaredFloor(declared) {
  if (!Array.isArray(declared) || declared.length === 0) {
    throw new Error("No extension floor was declared, so there is no Cove ref to resolve.");
  }
  // Parsed before the reduce, which never calls back for a list of one.
  const parsed = declared.map((candidate) => {
    const version = parseSemver(candidate.floor);
    if (version === null) {
      throw new Error(
        `${candidate.entry.name} declares a floor that is not a semver: ${candidate.floor}`,
      );
    }
    return { candidate, version };
  });
  return parsed.reduce(
    (left, right) => (compareSemver(left.version, right.version) >= 0 ? left : right),
    parsed[0],
  ).candidate;
}

/** @param {(entry: object) => boolean} [select] Leaves out entries whose floor must not be required. */
export function readExtensionFloors(select = () => true) {
  return readCatalog(repoRoot)
    .filter(select)
    .map((entry) => {
      const floor = readJson(path.join(repoRoot, entry.manifestPath)).minCoveVersion;
      if (!floor) {
        throw new Error(
          `${entry.manifestPath} declares no minCoveVersion, so the floor leg for '${entry.id}' has no version to resolve against.`,
        );
      }
      return { entry, floor };
    });
}

export function readCoveImageReference(propsPath = DEFAULT_PROPS_PATH) {
  if (!fs.existsSync(propsPath)) {
    throw new Error(
      `${propsPath} does not exist, so the Cove test image reference cannot be read.`,
    );
  }
  const props = parseMsBuildProperties(fs.readFileSync(propsPath, "utf8"));
  const repository = props.CoveTestImageRepository ?? "";
  if (repository === "") {
    throw new Error(`${propsPath} must declare CoveTestImageRepository.`);
  }
  return splitImageReference(repository);
}

/** Where GitHub's Ubuntu runners have skopeo. */
function skopeo(args) {
  return execFileSync("/usr/bin/skopeo", args, {
    encoding: "utf8",
    stdio: ["ignore", "pipe", "inherit"],
  });
}

const REVISION_LABEL = "org.opencontainers.image.revision";

/**
 * The Cove commit an image was built from. A dev build has an image tag and no git tag. The platform is
 * named, because skopeo otherwise asks for the one it runs on.
 */
export function readImageRevision(image, tag, run = skopeo) {
  const revision = run([
    "inspect",
    "--no-tags",
    "--override-os",
    "linux",
    "--override-arch",
    "amd64",
    "--format",
    `{{index .Labels "${REVISION_LABEL}"}}`,
    `docker://${image}:${tag}`,
  ]).trim();
  if (!/^[0-9a-f]{40}$/.test(revision)) {
    throw new Error(
      `${image}:${tag} carries no ${REVISION_LABEL} label holding a full commit hash, so its source cannot be checked out.`,
    );
  }
  return revision;
}

/** Only the JSON goes to stdout, because a workflow parses it. */
function resolveTags({ report }) {
  const image = readCoveImageReference();
  const floors = readExtensionFloors();
  const source = `${image.registry}/${image.repository}`;

  const { Tags: tags } = JSON.parse(skopeo(["list-tags", `docker://${source}`]));

  const lines = [`${source} lists ${tags.length} tag(s)`];
  const include = [];

  for (const { entry, floor } of floors) {
    const resolved = resolveCoveLegs({ floor, tags, source });
    lines.push(
      `${entry.name}: floor ${floor} (from ${entry.manifestPath}); of ${resolved.examined.tags} tag(s) ${resolved.examined.parsed} parse as strict semver (${resolved.examined.ga} GA, ${resolved.examined.prerelease} pre-release)`,
    );
    for (const leg of resolved.legs) {
      const merged = leg.role.split("+");
      lines.push(
        `  leg ${leg.role}: ${leg.tag}${leg.advisory ? " (advisory)" : ""}${
          merged.length > 1 ? ` - ${merged.length} roles resolved to this one image` : ""
        }`,
      );
      include.push({ extension: entry, cove: leg });
    }
    lines.push(
      `  ${resolved.legs.length} distinct image(s) from ${resolved.examined.roles} role(s) for ${entry.name}`,
    );
  }

  process.stdout.write(`${JSON.stringify({ include })}\n`);
  if (report) {
    for (const line of lines) console.error(line);
  }
  return 0;
}

/** Reads no registry, so a pull request tests the same versions on every run. */
function floorLegs() {
  const include = [];
  for (const { entry, floor } of readExtensionFloors()) {
    console.error(`floor leg: ${entry.name} ${floor} (from ${entry.manifestPath})`);
    include.push({ extension: entry, cove: { tag: floor, role: "floor", advisory: false } });
  }
  process.stdout.write(`${JSON.stringify({ include })}\n`);
  return 0;
}

/** The highest floor, as a `ref=v<floor>` line for $GITHUB_OUTPUT. */
function coveRef() {
  const declared = readExtensionFloors();
  const highest = highestDeclaredFloor(declared);
  for (const { entry, floor } of declared) {
    console.error(`${entry.name} declares floor ${floor} (from ${entry.manifestPath})`);
  }
  const distinct = new Set(declared.map((d) => d.floor));
  if (distinct.size > 1) {
    console.error(
      `::notice::${distinct.size} distinct floors are declared; using the highest, ${highest.floor}.`,
    );
  }
  process.stdout.write(`ref=v${highest.floor}\n`);
  return 0;
}

/** A `ref=` line for $GITHUB_OUTPUT: the tag of a release, or the commit a pre-release was built from. */
function sourceRef(version) {
  const parsed = parseSemver(version);
  if (parsed === null) {
    throw new Error(`'${version}' is not a semver version, so it names no Cove source.`);
  }
  if (parsed.prerelease.length === 0) {
    process.stdout.write(`ref=v${version}\n`);
    return 0;
  }
  const image = readCoveImageReference();
  const revision = readImageRevision(`${image.registry}/${image.repository}`, version);
  process.stdout.write(`ref=${revision}\n`);
  return 0;
}

const USAGE =
  "Usage: cove-versions.mjs [--report] | --floors-only | --cove-ref | --source-ref <version>";

export function main(argv) {
  if (argv.length === 1 && argv[0] === "--floors-only") return floorLegs();
  if (argv.length === 1 && argv[0] === "--cove-ref") return coveRef();
  if (argv.length === 2 && argv[0] === "--source-ref") return sourceRef(argv[1]);
  const unknown = argv.filter((argument) => argument !== "--report");
  if (unknown.length > 0) {
    throw new Error(`Unrecognised argument '${unknown[0]}'. ${USAGE}`);
  }
  return resolveTags({ report: argv.includes("--report") });
}

if (import.meta.main) {
  try {
    process.exitCode = main(process.argv.slice(2));
  } catch (error) {
    console.error(`cove-versions: ${error.message}`);
    process.exitCode = 1;
  }
}
