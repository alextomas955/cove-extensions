// Copies media files into a running Cove. The copy goes through the container's API, because a bind
// mount works only where Docker may read that drive.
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
 * Copies the test video to `destDir` (default /data) and registers it with Cove. Returns the
 * created video.
 *
 * @param {{container: object, api: object}} harness
 * @param {{destName?: string, destDir?: string}} [options]
 */
export function seedVideo(harness, options) {
  return seedFile(harness, "videos", "test-video.mp4", options);
}

export function seedImage(harness, options) {
  return seedFile(harness, "images", "test-image.png", options);
}

export function seedText(harness, options) {
  return seedFile(harness, "texts", "test-text.txt", options);
}

/**
 * Copies a file under a Cove library root and does not register it, for a spec that proves an
 * extension causes the import.
 *
 * Cove reads as `cove`, and a copied file belongs to root, so the file and its folder are handed
 * over.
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

  // A command that fails in `exec` does not throw.
  const listed = await container.exec(["ls", "-l", destPath]);
  if (listed.exitCode !== 0) {
    throw new Error(
      `placeVideoUnregistered: ${destPath} is not there after the copy (${listed.output.trim()}).`,
    );
  }

  return destPath;
}
