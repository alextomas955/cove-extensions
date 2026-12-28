// A hard link cannot cross a filesystem, so the link made before a file changes drive keeps the old
// bytes on the first drive.
//
// Only Cove mounts the other drive, so Whisparr goes on recording the scene at the old link. With that
// link gone it would download a monitored scene again.
import { expect } from "@cove-extensions/e2e";
import { fileOf } from "@cove-extensions/e2e/cove-api";
import { pollUntil } from "@cove-extensions/e2e/poll";

import { SPEC_BUDGET_MS, test } from "../../lib/connected-fixture.mjs";
import { COVE_SHARED, OTHER_DRIVE } from "../../lib/contract.mjs";
import { cleanUpAfter, runLibrary } from "../../lib/job-steps.mjs";
import {
  changedLongAgo,
  distinctMediaUnder,
  identityOf,
  mediaUnder,
  namesIn,
  openOtherDrive,
  sharedBetweenBothProducts,
  TREE_FOLDER,
} from "../../lib/tree-steps.mjs";

const MOVED_TO = `${OTHER_DRIVE}/moved`;

test.describe.configure({ timeout: SPEC_BUDGET_MS });

test.use({ ownedMedia: true });

test("a file that moves to a drive Whisparr does not see keeps its old link, and the bytes go when the video is deleted", async ({
  api,
  connected,
  isolatedCove,
}) => {
  const { owned } = connected;
  const cove = isolatedCove.container;

  await openOtherDrive(cove);
  await cove.exec(["mkdir", "-p", MOVED_TO], { user: "root" });
  await sharedBetweenBothProducts(cove, MOVED_TO);

  const entityFolder = `${COVE_SHARED}/${TREE_FOLDER}/${owned.registeredAs}`;

  await runLibrary(api, "the pass before the move");

  const linked = await namesIn(cove, entityFolder);
  expect(linked, `nothing was linked into ${entityFolder}`).toHaveLength(1);
  const before = await identityOf(cove, `${entityFolder}/${linked[0]}`);
  expect(before?.names, "the library's own name for the linked file is gone").toBe(2);

  // A run keeps a name whose file changed recently.
  const file = await fileOf(api, owned.video.id);
  await changedLongAgo(cove, file.path);

  const moving = await api.post("/api/files/move", {
    fileIds: [file.id],
    // Cove reads a destination without a trailing separator as a directory that does not exist.
    destinationPath: `${MOVED_TO}/`,
  });
  // A destination Cove will not write to answers success with nothing moved.
  expect(
    moving.json?.moved ?? 0,
    `the move onto the other drive moved nothing: ${String(moving.text).slice(0, 300)}`,
  ).toBe(1);

  // Cove updates its record of the file after the request has answered.
  const moved = await pollUntil(
    () => fileOf(api, owned.video.id),
    (one) => one.path.startsWith(`${OTHER_DRIVE}/`),
    { timeoutMs: 60_000, intervalMs: 1_000, label: "the library's own record of the move" },
  );
  const onTheOtherDrive = await identityOf(cove, moved.path);
  expect(
    onTheOtherDrive?.device,
    "the file did not change device, so this is not the journey this spec is about",
  ).not.toBe(before?.device);
  expect(
    (await identityOf(cove, `${entityFolder}/${linked[0]}`))?.names,
    "the name left behind is not the only one its file has, so nothing here can free any bytes",
  ).toBe(1);

  const heldBefore =
    (await distinctMediaUnder(cove, COVE_SHARED)) + (await distinctMediaUnder(cove, OTHER_DRIVE));

  await runLibrary(api, "the pass after the move");

  expect(
    await namesIn(cove, entityFolder),
    "the file Whisparr records for a scene Cove still has is gone",
  ).toEqual(linked);
  expect(
    await mediaUnder(cove, OTHER_DRIVE),
    "the library's own copy went with the move",
  ).toContain(moved.path);

  await cleanUpAfter(api, "the delete of the video", async () => {
    const deleted = await api.delete(
      `/api/videos/${String(owned.video.id)}?deleteFile=true&deleteGenerated=true`,
    );
    expect(deleted.status, `Cove would not delete the video: ${deleted.text}`).toBeLessThan(300);
  });

  expect(await namesIn(cove, entityFolder), "the old link outlived its video").toEqual([]);
  expect(
    (await distinctMediaUnder(cove, COVE_SHARED)) + (await distinctMediaUnder(cove, OTHER_DRIVE)),
    "a copy of the file is still on disk, so its space is not free",
  ).toBe(heldBefore - 2);
});
