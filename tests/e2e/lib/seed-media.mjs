// Seeds a disposable media file into a running instance and registers it through Cove's own import
// API, so a spec has a genuine file plus DB row to act on.
//
// Cove has no "create a row with no file" endpoint: import requires the file to exist on disk first.
// The copy goes through the container's own API rather than a host bind-mount, so the host's Docker
// file-sharing configuration does not enter into it.
import { randomUUID } from "node:crypto";
import { fileURLToPath } from "node:url";
import { dirname, join } from "node:path";

const __dirname = dirname(fileURLToPath(import.meta.url));
const FIXTURES_DIR = join(__dirname, "fixtures-media");

async function seedFile(harness, route, fixtureName, { destName, destDir = "/data" } = {}) {
  const { container, api } = harness;
  const name = destName ?? `${Date.now()}-${randomUUID()}-${fixtureName}`;
  const containerPath = `${destDir}/${name}`;

  await container.copyFilesToContainer([
    { source: join(FIXTURES_DIR, fixtureName), target: containerPath },
  ]);
  await container.exec(["chown", "cove:cove", containerPath], { user: "root" });

  const created = await api.post(`/api/${route}/from-file`, { filePath: containerPath });
  if (!created.ok) {
    throw new Error(
      `seedFile: POST /api/${route}/from-file failed (${created.status}): ${created.text}`,
    );
  }
  return created.json;
}

/**
 * Copies the test video into the harness's Cove at <destDir>/<destName> (default /data) and registers
 * it via POST /api/videos/from-file. Returns the created video.
 *
 * @param {{container: object, api: object}} harness
 * @param {{destName?: string, destDir?: string}} [options]
 */
export function seedVideo(harness, options) {
  return seedFile(harness, "videos", "test-video.mp4", options);
}

/** The image counterpart of {@link seedVideo}, through POST /api/images/from-file. */
export function seedImage(harness, options) {
  return seedFile(harness, "images", "test-image.png", options);
}

/** The text-document counterpart of {@link seedVideo}, through POST /api/texts/from-file. */
export function seedText(harness, options) {
  return seedFile(harness, "texts", "test-text.txt", options);
}

/**
 * Copies fixtures-media/<fixtureName> into the container at <destDir>/<destName> and does NOT
 * register it. The file is present under a Cove library root and unknown to the host.
 *
 * `seedVideo` above registers what it copies, through the same host call an extension's own import
 * makes - so a spec proving that an extension causes an import cannot use it: the item would exist
 * before the extension did anything. This places the file and leaves the registering to whatever is
 * under test.
 *
 * The destination directory is created and both it and the file are handed to the app's own user.
 * Cove reads as `cove`, and a copied file arrives root-owned.
 *
 * @param {{container: import("testcontainers").StartedTestContainer}} harness
 * @param {{fixtureName?: string, destPath: string}} options
 * @returns {Promise<string>} the container path the file now occupies
 */
export async function placeVideoUnregistered(
  { container },
  { fixtureName = "test-video.mp4", destPath },
) {
  if (!destPath?.startsWith("/")) {
    throw new Error(
      `placeVideoUnregistered: destPath must be an absolute container path under a Cove library root; got ${JSON.stringify(destPath)}.`,
    );
  }

  const directory = destPath.slice(0, destPath.lastIndexOf("/")) || "/";
  await container.exec(["mkdir", "-p", directory], { user: "root" });
  await container.copyFilesToContainer([
    { source: join(FIXTURES_DIR, fixtureName), target: destPath },
  ]);
  await container.exec(["chown", "-R", "cove:cove", directory], { user: "root" });

  // Read back rather than assumed: a copy that landed nowhere and a chown that failed both leave a
  // spec asserting an absence that was never a presence.
  const listed = await container.exec(["ls", "-l", destPath]);
  if (listed.exitCode !== 0) {
    throw new Error(
      `placeVideoUnregistered: ${destPath} is not there after the copy (${listed.output.trim()}).`,
    );
  }

  return destPath;
}
