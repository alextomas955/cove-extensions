// A rename is correct only when two independent sources agree on the exact computed name: the Cove
// DB record and the container filesystem. Asserting one would let a half-applied rename - a DB
// update with no disk move, or a copy that left the source behind - pass.
import { expect } from "@cove-extensions/e2e";
import { pollUntil } from "@cove-extensions/e2e/poll";

/** POSIX basename - container paths are always '/'-separated. */
export function basename(path) {
  return path.slice(path.lastIndexOf("/") + 1);
}

/** POSIX dirname - container paths are always '/'-separated. */
function dirname(path) {
  const idx = path.lastIndexOf("/");
  return idx <= 0 ? "/" : path.slice(0, idx);
}

/** Whether a regular file exists at `path` inside the Cove container. */
export async function fileExists(container, path) {
  return (await container.exec(["test", "-f", path])).exitCode === 0;
}

/**
 * Asserts one item landed at exactly `expectedPath`: the DB record says so, the file is on disk
 * there, and the path it came from is gone. `route` is the host's collection for the item's kind
 * (`videos`, `images`, `texts`).
 */
export async function assertLandedAt({ api, container, route, id, expectedPath, originalPath }) {
  // Polled on having moved at all, not on the expected value: a poll that waits for the answer the
  // assertion wants reports a wrong-but-settled path as a timeout, naming neither path.
  const record = await pollUntil(
    () => api.get(`/api/${route}/${id}`).then((r) => r.json),
    (item) => originalPath === expectedPath || item.files[0].path !== originalPath,
    { label: `${route} ${id} to move off "${originalPath}"` },
  );
  expect(
    record.files[0].path,
    `DB record for ${route} ${id} should point at "${expectedPath}"`,
  ).toBe(expectedPath);
  expect(await fileExists(container, expectedPath), `"${expectedPath}" is missing from disk`).toBe(
    true,
  );
  if (originalPath !== expectedPath) {
    expect(
      await fileExists(container, originalPath),
      `Original path "${originalPath}" still exists on disk after the rename`,
    ).toBe(false);
  }
}

/**
 * Asserts a video was renamed in its own folder to exactly `expectedBasename`, as
 * {@link assertLandedAt} does. Returns the new path.
 */
export async function assertRenamedTo({ api, container, videoId, expectedBasename, originalPath }) {
  const expectedPath = `${dirname(originalPath)}/${expectedBasename}`;
  await assertLandedAt({
    api,
    container,
    route: "videos",
    id: videoId,
    expectedPath,
    originalPath,
  });
  return expectedPath;
}

/**
 * Asserts undo restored the original: the DB record points back at exactly `originalPath`, the file
 * exists on disk there again, and nothing is left at `renamedPath`.
 */
export async function assertRestoredTo({ api, container, videoId, originalPath, renamedPath }) {
  // Polled on the name coming back, so the full-path assertion below is what decides. A restore that
  // put the right name in the wrong folder settles here and is then reported as a path comparison.
  const record = await pollUntil(
    () => api.get(`/api/videos/${videoId}`).then((r) => r.json),
    (v) => basename(v.files[0].path) === basename(originalPath),
    { label: `video ${videoId} to be restored to a file named "${basename(originalPath)}"` },
  );

  expect(
    record.files[0].path,
    `DB record for video ${videoId} should be restored to exactly "${originalPath}", got "${record.files[0].path}"`,
  ).toBe(originalPath);

  expect(
    await fileExists(container, originalPath),
    `Original file "${originalPath}" is not back on disk after undo`,
  ).toBe(true);
  expect(
    await fileExists(container, renamedPath),
    `Renamed file "${renamedPath}" is still on disk after undo`,
  ).toBe(false);
}
