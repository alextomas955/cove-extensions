// A run takes back a name this extension wrote once its file is gone, and only that.
//
// The tree is read through a shell, because the ignore file at its root hides it from Cove.
import { expect } from "@cove-extensions/e2e";
import { fileOf } from "@cove-extensions/e2e/cove-api";

import { SPEC_BUDGET_MS, test } from "../../lib/connected-fixture.mjs";
import { COVE_SHARED } from "../../lib/contract.mjs";
import { cleanUpAfter, runLibrary } from "../../lib/job-steps.mjs";
import {
  changedLongAgo,
  distinctMediaUnder,
  identityOf,
  leaveAFileIn,
  linkNameOf,
  mediaUnder,
  namesIn,
  removeOnDisk,
  renameOnDisk,
  TREE_FOLDER,
} from "../../lib/tree-steps.mjs";

/** A second folder under the same root, so a move stays on one drive as a rename does. */
const MOVED_TO = `${COVE_SHARED}/moved`;

test.describe.configure({ timeout: SPEC_BUDGET_MS });

test.use({ ownedMedia: true });

test("a rename and a move leave the links alone, a deleted file gives its bytes back, and a file this product did not write survives", async ({
  api,
  connected,
  isolatedCove,
}) => {
  const { owned } = connected;
  const cove = isolatedCove.container;

  // Two files, because the library pass does not walk an entity that owns none.
  const second = await owned.ownAnother();
  const entityFolder = `${COVE_SHARED}/${TREE_FOLDER}/${owned.registeredAs}`;

  // A run keeps a name whose file changed recently.
  const library = await mediaUnder(cove, COVE_SHARED);
  for (const path of library) {
    await changedLongAgo(cove, path);
  }

  await runLibrary(api, "the first pass");

  const linked = await namesIn(cove, entityFolder);
  expect(
    linked.length,
    `nothing was linked into ${entityFolder}: ${JSON.stringify({
      libraryRoot: await namesIn(cove, COVE_SHARED),
      library: await mediaUnder(cove, COVE_SHARED),
    })}`,
  ).toBe(2);
  const filesBefore = await distinctMediaUnder(cove, COVE_SHARED);

  // A move that Cove's record follows, as the Renamer's does.
  await cove.exec(["mkdir", "-p", MOVED_TO], { user: "root" });
  await cove.exec(["chown", "cove:cove", MOVED_TO], { user: "root" });
  const moving = await api.post("/api/files/move", {
    fileIds: [(await fileOf(api, second.id)).id],
    destinationPath: MOVED_TO,
  });
  // Cove answers success for a file it did not move.
  expect(moving.json?.moved, `the move moved nothing: ${String(moving.text).slice(0, 300)}`).toBe(
    1,
  );

  await runLibrary(api, "the pass after the move");

  expect(
    await namesIn(cove, entityFolder),
    "a move within one drive changed the names in the folder, so the pairing is following paths",
  ).toEqual(linked);

  // A rename that Cove's record does not follow, as one in a file manager.
  const renamed = await fileOf(api, owned.video.id);
  const whereItActuallyIs = `${renamed.path.slice(0, -4)} renamed.mp4`;
  await renameOnDisk(cove, renamed.path, whereItActuallyIs);

  await runLibrary(api, "the pass after the rename");

  expect(
    await namesIn(cove, entityFolder),
    "a rename changed the names in the folder, so the pairing is following paths",
  ).toEqual(linked);
  expect(
    await distinctMediaUnder(cove, COVE_SHARED),
    "the number of files under the library root changed, so something was copied",
  ).toBe(filesBefore);

  const gone = await fileOf(api, second.id);
  const goneLink = linkNameOf(await identityOf(cove, gone.path), ".mp4");
  expect(linked, `no name in ${entityFolder} spells the identity of ${gone.path}`).toContain(
    goneLink,
  );
  // Deleting a video starts the pass by itself, once Cove has deleted the file.
  await cleanUpAfter(api, "the deletion", async () => {
    const deleted = await api.delete(
      `/api/videos/${String(second.id)}?deleteFile=true&deleteGenerated=true`,
    );
    expect(
      deleted.status,
      `Cove would not delete the video: ${String(deleted.text).slice(0, 300)}`,
    ).toBeLessThan(300);
  });
  expect(await identityOf(cove, gone.path), `Cove left ${gone.path} where it was`).toBeNull();

  expect(
    await namesIn(cove, entityFolder),
    "the link to the deleted file is still there, holding every byte of it",
  ).toEqual(linked.filter((name) => name !== goneLink));
  expect(
    await distinctMediaUnder(cove, COVE_SHARED),
    "the bytes the removed link was holding are still on the reader's disk",
  ).toBe(filesBefore - 1);

  // A download that Whisparr imported and Cove refused leaves such a file. It has one name, no row in
  // the library and an old date, so only its name keeps it.
  const left = await leaveAFileIn(
    cove,
    entityFolder,
    "Studio.Name.-.2025-01-01.-.Scene.XXX.1080p.WEBDL.mp4",
  );

  await runLibrary(api, "the pass over a folder holding a file this product did not write");

  expect(
    await identityOf(cove, left),
    "a file this product did not put in the folder was taken away, and it was the only copy",
  ).not.toBeNull();

  // The entity's last file, which takes the entity out of any walk over what the library holds. The
  // file goes first, because Cove's record still names the path from before the rename.
  await removeOnDisk(cove, whereItActuallyIs);
  await cleanUpAfter(api, "the entity's last file going", async () => {
    const emptied = await api.delete(`/api/videos/${String(owned.video.id)}`);
    expect(
      emptied.status,
      `Cove would not delete the video: ${String(emptied.text).slice(0, 300)}`,
    ).toBeLessThan(300);
  });

  expect(
    await namesIn(cove, entityFolder),
    "the link to the last file of an entity the library no longer holds anything for is still there, holding every byte of it",
  ).toEqual([left.slice(left.lastIndexOf("/") + 1)]);
});
