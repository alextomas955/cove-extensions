// Resolves which Cove versions each extension is tested against, from the floor its manifest declares
// and the tags the released `cove-app` image publishes. CI fans the result out as its version matrix
// and checks Cove's source out at the highest declared floor; the e2e harness imports the floor and
// semver helpers.
//
// The image repository comes from Directory.Build.props and is never a literal here.
import { execFileSync } from "node:child_process";
import fs from "node:fs";
import path from "node:path";
import process from "node:process";
import { parseMsBuildProperties, readJson } from "./repo-files.mjs";

const repoRoot = path.resolve(import.meta.dirname, "..");

const DEFAULT_PROPS_PATH = path.join(repoRoot, "Directory.Build.props");
const DEFAULT_CATALOG_PATH = path.join(repoRoot, "extensions", "catalog.json");

/**
 * Splits `ghcr.io/yourcove/cove-app` into its registry host and repository path.
 *
 * A reference with no host component throws rather than defaulting to Docker Hub.
 */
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

// ---- Tag resolution. ----

// The identifier grammar of strict X.Y.Z[-pre][+build]. The parser below is the only filter on the
// registry's tag list: `latest`, `nightly`, `sha-<hex>` digests and truncated `X.Y` aliases fall out
// by not parsing, so no denylist has to track upstream's tag conventions.
const CORE_NUMBER = /^(?:0|[1-9]\d*)$/;
const PRERELEASE_IDENTIFIER = /^(?:0|[1-9]\d*|\d*[A-Za-z-][0-9A-Za-z-]*)$/;
const BUILD_IDENTIFIER = /^[0-9A-Za-z-]+$/;

/** Parses a strict semver tag, or returns null for anything that is not one. */
export function parseSemver(tag) {
  const text = String(tag ?? "");
  const plus = text.indexOf("+");
  const withoutBuild = plus === -1 ? text : text.slice(0, plus);
  const build = plus === -1 ? [] : text.slice(plus + 1).split(".");
  if (!build.every((id) => BUILD_IDENTIFIER.test(id))) return null;

  // The first hyphen ends the core: a pre-release identifier may itself contain hyphens.
  const hyphen = withoutBuild.indexOf("-");
  const core = hyphen === -1 ? withoutBuild : withoutBuild.slice(0, hyphen);
  const prerelease = hyphen === -1 ? [] : withoutBuild.slice(hyphen + 1).split(".");
  const numbers = core.split(".");
  if (numbers.length !== 3 || !numbers.every((part) => CORE_NUMBER.test(part))) return null;
  if (!prerelease.every((id) => PRERELEASE_IDENTIFIER.test(id))) return null;

  const [major, minor, patch] = numbers.map(Number);
  return { tag, major, minor, patch, prerelease };
}

/**
 * Orders two parsed versions by semver precedence, ascending.
 *
 * Build metadata is ignored, a release outranks any pre-release of the same version, a numeric
 * identifier ranks below an alphanumeric one, and a longer pre-release outranks a shorter prefix of
 * itself.
 */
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

/** Splits parsed versions into GA and pre-release, each ascending so the newest is last. */
export function splitReleaseChannels(parsed) {
  const sorted = [...parsed].sort(compareSemver);
  return {
    ga: sorted.filter((version) => version.prerelease.length === 0),
    prerelease: sorted.filter((version) => version.prerelease.length > 0),
  };
}

/**
 * Resolves one extension's version legs from a registry tag list and the floor it declares.
 *
 * Every failure is a throw naming the value read, never a fallback: a defaulted floor would test an
 * image nobody chose and report green.
 */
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
  // The newest GA at or above the floor, never the newest published: a leg below the declared floor
  // boots a host that declines to load the extension, so every route 404s with nothing naming a
  // version. When no GA reaches the floor the role is omitted rather than pointed at the nearest tag.
  const newestGa = ga.findLast((version) => compareSemver(version, parsedFloor) >= 0);
  // Upstream numbers a dev build after the release before it, so the newest pre-release published can
  // sort below the newest GA, and below the floor.
  const candidate = prerelease.at(-1);
  const newestPrerelease =
    candidate !== undefined && (newestGa === undefined || compareSemver(candidate, newestGa) > 0)
      ? candidate
      : undefined;

  const roles = [{ tag: floor, role: "floor", advisory: false }];
  if (newestGa !== undefined) {
    roles.push({ tag: newestGa.tag, role: "newest-ga", advisory: false });
  }
  // The pre-release role is advisory: an upstream release-candidate regression must not gate a merge
  // here.
  if (newestPrerelease !== undefined) {
    roles.push({ tag: newestPrerelease.tag, role: "newest-prerelease", advisory: true });
  }

  // Deduped by resolved tag, so the leg count equals the distinct-image count and a duplicate leg
  // cannot read as coverage it does not provide. A merged leg is advisory only when every role on it
  // is.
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

/**
 * Picks the highest floor from what `readExtensionFloors` returned, by semver precedence.
 *
 * Throws on an empty list, and on a floor that does not parse, rather than returning a default: the
 * caller's next act is to check out a ref, and a silent fallback builds against a version nothing
 * declared.
 */
export function highestDeclaredFloor(declared) {
  if (!Array.isArray(declared) || declared.length === 0) {
    throw new Error("No extension floor was declared, so there is no Cove ref to resolve.");
  }
  // Parsed up front rather than inside the reduce: a single-entry list never invokes the callback, so
  // a lone unparseable floor would otherwise be returned unchecked.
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

/**
 * Reads each catalog entry's declared floor, reaching it through that entry's own manifest.
 *
 * `minCoveVersion` is not a catalog field - it lives in the manifest the catalog's `manifestPath`
 * points at.
 *
 * `select` narrows which entries are read at all, not which results come back: a manifest that is
 * absent or declares no floor throws, so an entry a caller does not care about could otherwise fail
 * that caller. Omitted, every entry is read.
 *
 * @param {(entry: object) => boolean} [select]
 * @param {string} [catalogPath]
 */
export function readExtensionFloors(select, catalogPath = DEFAULT_CATALOG_PATH) {
  if (!fs.existsSync(catalogPath)) {
    throw new Error(`${catalogPath} does not exist, so no extension floor can be read.`);
  }
  const catalog = readJson(catalogPath);
  const entries = Array.isArray(catalog.extensions) ? catalog.extensions : [];
  if (entries.length === 0) {
    throw new Error(`${catalogPath} declares no extensions, so there is no floor to resolve.`);
  }

  const catalogDir = path.dirname(catalogPath);
  const selected = select ? entries.filter(select) : entries;
  return selected.map((entry) => {
    const manifestPath = entry.manifestPath ?? path.posix.join(entry.path ?? "", "extension.json");
    const absolute = path.resolve(catalogDir, "..", manifestPath);
    if (!fs.existsSync(absolute)) {
      throw new Error(
        `${catalogPath} entry '${entry.id ?? entry.name}' points at manifest '${manifestPath}', which does not exist at ${absolute}.`,
      );
    }
    const manifest = readJson(absolute);
    const floor = manifest.minCoveVersion ?? "";
    if (floor === "") {
      throw new Error(
        `${manifestPath} declares no minCoveVersion, so the floor leg for '${entry.id ?? entry.name}' has no version to resolve against.`,
      );
    }
    return { entry, floor, manifestPath };
  });
}

// ---- Registry reads. ----

/** Reads the declared Cove test image repository out of Directory.Build.props. */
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

/** Runs skopeo, which GitHub's Ubuntu runners preinstall, and returns what it printed. */
function skopeo(args) {
  return execFileSync("skopeo", args, {
    encoding: "utf8",
    stdio: ["ignore", "pipe", "inherit"],
  });
}

const REVISION_LABEL = "org.opencontainers.image.revision";

/**
 * The Cove commit an image tag was built from, read from the image's OCI revision label.
 *
 * A dev pre-release is an image tag with no git tag of the same name, so `v<tag>` names nothing to
 * check out. The platform is named because skopeo otherwise asks for the caller's own.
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

/**
 * Resolves each catalog entry's version legs and writes them as one flat matrix on stdout.
 *
 * stdout carries only the JSON, so a report line cannot corrupt what a workflow parses. The report
 * goes to stderr.
 */
function resolveTags({ report }) {
  const image = readCoveImageReference();
  const floors = readExtensionFloors();
  const source = `${image.registry}/${image.repository}`;

  const { Tags: tags } = JSON.parse(skopeo(["list-tags", `docker://${source}`]));

  const lines = [`${source} lists ${tags.length} tag(s)`];
  const include = [];

  for (const { entry, floor, manifestPath } of floors) {
    const resolved = resolveCoveLegs({ floor, tags, source });
    lines.push(
      `${entry.name}: floor ${floor} (from ${manifestPath}); of ${resolved.examined.tags} tag(s) ${resolved.examined.parsed} parse as strict semver (${resolved.examined.ga} GA, ${resolved.examined.prerelease} pre-release)`,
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

/**
 * The version matrix built from the declared floors alone, one floor leg per extension, with no
 * registry read. A pull request uses it so a re-run of the same commit examines the same hosts.
 */
function floorLegs() {
  const include = [];
  for (const { entry, floor, manifestPath } of readExtensionFloors()) {
    console.error(`floor leg: ${entry.name} ${floor} (from ${manifestPath})`);
    include.push({ extension: entry, cove: { tag: floor, role: "floor", advisory: false } });
  }
  process.stdout.write(`${JSON.stringify({ include })}\n`);
  return 0;
}

/**
 * The Cove git ref a job checks out: the highest floor any extension declares, printed as a
 * `ref=v<floor>` line for $GITHUB_OUTPUT. Every floor it saw goes to stderr.
 */
function coveRef() {
  const declared = readExtensionFloors();
  const highest = highestDeclaredFloor(declared);
  for (const { entry, floor, manifestPath } of declared) {
    console.error(`${entry.name} declares floor ${floor} (from ${manifestPath})`);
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

/**
 * The Cove git ref holding one version's source, as a `ref=` line for $GITHUB_OUTPUT. A release is its
 * `v<version>` tag. A pre-release is the commit its image was built from.
 */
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
