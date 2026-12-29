//   matrix <ref>           the build matrix: every entry, or only the tagged one on a release tag
//   release-tag <ref>      refuses a tag whose version disagrees with the manifest, or whose changelog
//                          section is missing or has no introduction
//   release-notes <ref>    prints the changelog section of the version the tag releases
//   registry-file <ref>    prints the extension's file for Cove's extension registry, with the tagged version
//   legs <ref> <file>      filters the Cove version legs in <file> to the entries `matrix` selects
//   e2e-legs <ref> <file>  the same legs, one per shard of the browser suite
//   list <field>           one line per entry that has the field, failing when none does
import path from "node:path";
import process from "node:process";
import fs from "node:fs";
import { readCatalog, readJson } from "./repo-files.mjs";

const repoRoot = path.resolve(import.meta.dirname, "..");
const TAG_REF_PREFIX = "refs/tags/";
const REGISTRY = "https://raw.githubusercontent.com/yourcove/officialextensionregistry/main";
const RELEASE_VERSION = /^v\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?(?:\+[0-9A-Za-z.-]+)?$/;

export function selectEntries(entries, ref) {
  if (!ref.startsWith(TAG_REF_PREFIX)) return entries;
  const tag = ref.slice(TAG_REF_PREFIX.length);
  return entries.filter((entry) => tag.startsWith(entry.tagPrefix));
}

function readReleaseTag(root, ref) {
  const tag = ref.slice(TAG_REF_PREFIX.length);
  const matches = selectEntries(readCatalog(root), ref);
  if (!ref.startsWith(TAG_REF_PREFIX) || matches.length !== 1) {
    throw new Error(
      `Tag ${tag} must match exactly one catalog tagPrefix, matched ${matches.length}.`,
    );
  }
  const [entry] = matches;
  const versionTag = tag.slice(entry.tagPrefix.length);
  if (!RELEASE_VERSION.test(versionTag)) {
    throw new Error(
      `Tag version suffix ${versionTag} is not valid semver (expected v<major>.<minor>.<patch>).`,
    );
  }
  return { tag, entry, version: versionTag.slice(1) };
}

export function releaseNotes(root, ref) {
  const { tag, entry, version } = readReleaseTag(root, ref);
  const changelogPath = path.posix.join(entry.path, "CHANGELOG.md");
  const sections = fs.readFileSync(path.join(root, changelogPath), "utf8").split(/^(?=## )/m);
  const section = sections.find((text) => text.split(/\s+/, 2)[1] === version)?.trim();
  if (!section?.includes("\n")) {
    throw new Error(
      `Tag ${tag} releases ${version}, but ${changelogPath} has no text under a "## ${version}" heading. That text is the body of the GitHub release.`,
    );
  }
  return section;
}

/** Returns the summary line, and throws with the reason when the tag must not be released. */
export function checkReleaseTag(root, ref) {
  const { tag, entry, version } = readReleaseTag(root, ref);
  const { version: declared } = readJson(path.join(root, entry.manifestPath));
  if (declared !== version) {
    throw new Error(
      `Tag ${tag} releases ${version}, but ${entry.manifestPath} declares version ${declared}. Set that version to ${version}, or retag.`,
    );
  }
  releaseIntroduction(root, ref);
  return `Tag ${tag} releases ${entry.id} ${version}; ${entry.manifestPath} agrees.`;
}

/** The section's paragraphs above its first bullet or subheading, as one line of plain text. */
function releaseIntroduction(root, ref) {
  const [heading, ...lines] = releaseNotes(root, ref).split("\n");
  const end = lines.findIndex((line) => /^([-*] |#)/.test(line));
  const introduction = lines.slice(0, end === -1 ? undefined : end).join(" ");
  const text = introduction
    .replace(/\*\*|`/g, "")
    .replace(/\s+/g, " ")
    .trim();
  if (!text) {
    throw new Error(
      `The changelog section "${heading}" must start with a paragraph. The registry file takes its text for the version from there.`,
    );
  }
  return text;
}

/**
 * The extension's whole file for Cove's extension registry, with the tagged version as its newest row.
 * `published` is the file that the registry has now, or null before the first release.
 */
export function registryFile(root, ref, published) {
  checkReleaseTag(root, ref);
  const { tag, entry, version } = readReleaseTag(root, ref);
  // The release run can be repeated after the registry has the version.
  if (published?.versions.some((row) => row.version === version)) return published;
  const manifest = readJson(path.join(root, entry.manifestPath));
  const { id, url, name, description, author, iconUrl, categories, minCoveVersion } = manifest;
  const row = {
    version,
    changelog: releaseIntroduction(root, ref),
    minCoveVersion,
    downloadUrl: `${url}/releases/download/${tag}/${id}-${version}.zip`,
  };
  if (published) return { ...published, versions: [row, ...published.versions] };
  const rawUrl = url.replace("//github.com/", "//raw.githubusercontent.com/");
  return {
    id,
    sourceManifestUrl: `${rawUrl}/main/${entry.manifestPath}`,
    name,
    description,
    author,
    iconUrl,
    repositoryUrl: url,
    categories,
    versions: [row],
  };
}

async function fetchPublished(root, ref) {
  const { entry } = readReleaseTag(root, ref);
  const response = await fetch(`${REGISTRY}/extensions/${entry.id}.json`);
  if (response.status === 404) return null;
  if (!response.ok) throw new Error(`${response.url} answered ${response.status}.`);
  return response.json();
}

/** Refuses an empty result. */
export function filterLegs(legs, entries, ref) {
  const selected = new Set(selectEntries(entries, ref).map((entry) => entry.id));
  const include = legs.include.filter((leg) => selected.has(leg.extension.id));
  if (include.length === 0) {
    throw new Error(
      "The Cove version axis resolved no leg for any selected extension, so the test jobs would run against nothing.",
    );
  }
  return { include };
}

/** The newest-ga leg runs only the @smoke tests, so it is never split. */
export function shardLegs(legs) {
  return {
    include: legs.include.flatMap((leg) => {
      const declared = leg.extension.e2eShards ?? 1;
      // Zero would remove the extension's browser tests with no failure.
      if (!Number.isInteger(declared) || declared < 1) {
        throw new Error(
          `${leg.extension.name} declares e2eShards ${JSON.stringify(declared)}, expected a whole number of at least 1.`,
        );
      }
      const total = leg.cove.role === "newest-ga" ? 1 : declared;
      return Array.from({ length: total }, (_, index) => ({
        ...leg,
        shard: { index: index + 1, total },
      }));
    }),
  };
}

/** Refuses an empty result. */
export function listField(entries, field) {
  const values = entries.map((entry) => entry[field]).filter(Boolean);
  if (values.length === 0) {
    throw new Error(`No catalog entry has ${field}, so the caller would iterate over nothing.`);
  }
  return values;
}

const USAGE =
  "Usage: ci-catalog.mjs matrix <ref> | release-tag <ref> | release-notes <ref> | registry-file <ref> | legs <ref> <file> | e2e-legs <ref> <file> | list <field>";

export async function main(argv, root = repoRoot) {
  const [command, argument, ...rest] = argv;
  const arity = command === "legs" || command === "e2e-legs" ? 1 : 0;
  if (argument === undefined || rest.length !== arity) throw new Error(USAGE);
  const entries = readCatalog(root);
  switch (command) {
    case "matrix":
      process.stdout.write(`${JSON.stringify({ extension: selectEntries(entries, argument) })}\n`);
      return 0;
    case "release-tag":
      console.log(checkReleaseTag(root, argument));
      return 0;
    case "release-notes":
      console.log(releaseNotes(root, argument));
      return 0;
    case "registry-file": {
      const published = await fetchPublished(root, argument);
      console.log(JSON.stringify(registryFile(root, argument, published), null, 2));
      return 0;
    }
    case "legs": {
      const result = filterLegs(readJson(rest[0]), entries, argument);
      for (const leg of result.include) {
        console.error(`cove leg: ${leg.extension.name} ${leg.cove.role} ${leg.cove.tag}`);
      }
      process.stdout.write(`${JSON.stringify(result)}\n`);
      return 0;
    }
    case "e2e-legs": {
      const result = shardLegs(filterLegs(readJson(rest[0]), entries, argument));
      process.stdout.write(`${JSON.stringify(result)}\n`);
      return 0;
    }
    case "list":
      for (const value of listField(entries, argument)) console.log(value);
      return 0;
    default:
      throw new Error(USAGE);
  }
}

if (import.meta.main) {
  try {
    process.exitCode = await main(process.argv.slice(2));
  } catch (error) {
    console.error(`ci-catalog: ${error.message}`);
    process.exitCode = 1;
  }
}
