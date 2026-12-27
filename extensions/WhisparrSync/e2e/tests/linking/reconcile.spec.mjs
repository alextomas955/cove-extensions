// Taking back a name this extension wrote, and only that. The folder an entity has in the tree holds a
// second name for each of its library files, and a run takes away the name of a file that is gone.
//
// The tree is read through a shell, because the ignore file at its root hides it from Cove.
import { expect } from "@cove-extensions/e2e";
import { fileOf } from "@cove-extensions/e2e/cove-api";
import { attemptUntil } from "@cove-extensions/e2e/poll";

import { SPEC_BUDGET_MS, test } from "../../lib/connected-fixture.mjs";
import { COVE_SHARED } from "../../lib/contract.mjs";
import { runLibrary } from "../../lib/job-steps.mjs";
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
  const deleted = await api.delete(
    `/api/videos/${String(second.id)}?deleteFile=true&deleteGenerated=true`,
  );
  expect(
    deleted.status,
    `Cove would not delete the video: ${String(deleted.text).slice(0, 300)}`,
  ).toBeLessThan(300);
  // Polled, because Cove deletes the file some time after it answers.
  const { settled } = await attemptUntil(
    async (_signal, record) => {
      const read = await identityOf(cove, gone.path);
      record(read === null ? "gone" : JSON.stringify(read));
      return read === null ? { value: true } : null;
    },
    {
      timeoutMs: 60_000,
      intervalMs: 2_000,
      label: "the host deleting the file it was told to",
    },
  );
  expect(settled, `Cove left ${gone.path} where it was`).toBe(true);
  expect(
    (await identityOf(cove, `${entityFolder}/${goneLink}`))?.names,
    "the link is not the last name the deleted file has, so removing it would free nothing",
  ).toBe(1);

  await runLibrary(api, "the pass after the deletion");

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
  // row and the file go separately, because Cove's record still names the path from before the rename.
  const lastLink = linkNameOf(await identityOf(cove, whereItActuallyIs), ".mp4");
  const emptied = await api.delete(`/api/videos/${String(owned.video.id)}`);
  expect(
    emptied.status,
    `Cove would not delete the video: ${String(emptied.text).slice(0, 300)}`,
  ).toBeLessThan(300);
  await removeOnDisk(cove, whereItActuallyIs);
  expect(
    (await identityOf(cove, `${entityFolder}/${lastLink}`))?.names,
    "the link is not the last name the file has, so removing it would free nothing",
  ).toBe(1);

  await runLibrary(api, "the pass after the entity's last file went");

  expect(
    await namesIn(cove, entityFolder),
    "the link to the last file of an entity the library no longer holds anything for is still there, holding every byte of it",
  ).toEqual([left.slice(left.lastIndexOf("/") + 1)]);
});
