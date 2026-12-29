// The Cove versions that the extensions declare, and the source and image of a version. cove-legs.mjs adds the
// newer versions from the registry.
//
// Only Node's own modules and this folder, because .github/actions/checkout-cove runs this before anything is
// installed.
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

const VERSION = /^\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?$/;

/** Puts a release after its pre-releases, whose first letter sorts before the added one. */
const sortKey = (version) => (version.includes("-") ? version : `${version}-zz`);

/** Throws on an empty list or a bad floor. A default would check out a version that nothing declares. */
export function highestDeclaredFloor(declared) {
  if (!Array.isArray(declared) || declared.length === 0) {
    throw new Error("No extension floor was declared, so there is no Cove ref to resolve.");
  }
  for (const { entry, floor } of declared) {
    if (!VERSION.test(floor)) {
      throw new Error(`${entry.name} declares a floor that is not a semver: ${floor}`);
    }
  }
  return declared
    .toSorted((left, right) =>
      sortKey(left.floor).localeCompare(sortKey(right.floor), "en", { numeric: true }),
    )
    .at(-1);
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
export function skopeo(args) {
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
  if (!VERSION.test(version)) {
    throw new Error(`'${version}' is not a semver version, so it names no Cove source.`);
  }
  if (!version.includes("-")) {
    process.stdout.write(`ref=v${version}\n`);
    return 0;
  }
  const image = readCoveImageReference();
  const revision = readImageRevision(`${image.registry}/${image.repository}`, version);
  process.stdout.write(`ref=${revision}\n`);
  return 0;
}

const USAGE = "Usage: cove-versions.mjs --floors-only | --cove-ref | --source-ref <version>";

export function main(argv) {
  if (argv.length === 1 && argv[0] === "--floors-only") return floorLegs();
  if (argv.length === 1 && argv[0] === "--cove-ref") return coveRef();
  if (argv.length === 2 && argv[0] === "--source-ref") return sourceRef(argv[1]);
  throw new Error(USAGE);
}

if (import.meta.main) {
  try {
    process.exitCode = main(process.argv.slice(2));
  } catch (error) {
    console.error(`cove-versions: ${error.message}`);
    process.exitCode = 1;
  }
}
