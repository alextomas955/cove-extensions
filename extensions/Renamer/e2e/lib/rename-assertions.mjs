// Checks the database and the disk, because a rename can be done in one and not in the other.
import { expect } from "@cove-extensions/e2e";
import { pollUntil } from "@cove-extensions/e2e/poll";

export function basename(path) {
  return path.slice(path.lastIndexOf("/") + 1);
}

function dirname(path) {
  const idx = path.lastIndexOf("/");
  return idx <= 0 ? "/" : path.slice(0, idx);
}

export async function fileExists(container, path) {
  return (await container.exec(["test", "-f", path])).exitCode === 0;
}

/** `route` is Cove's collection for the kind, such as `videos`. */
export async function assertLandedAt({ api, container, route, id, expectedPath, originalPath }) {
  // Waits for any move, so a wrong path is reported as that path and not as a timeout.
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

/** The rename stays in its folder. Returns the new path. */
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

export async function assertRestoredTo({ api, container, videoId, originalPath, renamedPath }) {
  // Waits for the name only, so a wrong folder is reported as that folder and not as a timeout.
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
