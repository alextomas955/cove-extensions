// Only Cove mounts the other drive. Whisparr loses the file of a scene that moves there, and would download
// a monitored scene again.
import { expect } from "@cove-extensions/e2e";
import { fileOf } from "@cove-extensions/e2e/cove-api";

import { test } from "../../lib/connected-fixture.mjs";
import { OTHER_DRIVE } from "../../lib/contract.mjs";
import {
  identityOf,
  mediaUnder,
  openOtherDrive,
  sharedBetweenBothProducts,
} from "../../lib/disk-steps.mjs";
import {
  cleanUpAfter,
  expectRecorded,
  filesUpdatedAfter,
  runLibrary,
} from "../../lib/job-steps.mjs";
import { rescan, sceneResource } from "../../lib/whisparr-instance.mjs";

const MOVED_TO = `${OTHER_DRIVE}/moved`;

test.use({ ownedMedia: true });

test("a scene whose file moves to a drive Whisparr does not see is unmonitored, and the file goes when the video is deleted", async ({
  api,
  connected,
  isolatedCove,
}) => {
  const { instance, owned } = connected;
  const cove = isolatedCove.container;
  const stateOf = async () => {
    const { monitored, hasFile } = await sceneResource(instance, owned.registeredAs);
    return { monitored, hasFile };
  };

  await openOtherDrive(cove);
  await cove.exec(["mkdir", "-p", MOVED_TO], { user: "root" });
  await sharedBetweenBothProducts(cove, MOVED_TO);

  const file = await fileOf(api, owned.video.id);
  const before = await identityOf(cove, file.path);
  await runLibrary(api, "the pass before the move");
  await expectRecorded(instance, owned.entryId, [file.path]);

  const said = await filesUpdatedAfter(api, "the move", async () => {
    const moving = await api.post("/api/files/move", {
      fileIds: [file.id],
      // Cove reads a destination without a trailing separator as a directory that does not exist.
      destinationPath: `${MOVED_TO}/`,
    });
    // A destination Cove will not write to answers success with nothing moved.
    expect(moving.json?.moved, moving.text).toBe(1);
  });

  expect(said.join(" ")).toContain(
    "1 scene unmonitored because Whisparr cannot use its file where it is now.",
  );
  const moved = await fileOf(api, owned.video.id);
  expect(moved.path).toBe(`${MOVED_TO}/${file.path.split("/").pop()}`);
  expect((await identityOf(cove, moved.path)).device).not.toBe(before.device);
  expect(await identityOf(cove, file.path)).toBeNull();
  await rescan(instance, owned.entryId);
  expect(await stateOf()).toEqual({ monitored: false, hasFile: false });

  await runLibrary(api, "the pass after the move");
  expect(await stateOf()).toEqual({ monitored: false, hasFile: false });

  await cleanUpAfter(api, "the delete of the video", async () => {
    const deleted = await api.delete(
      `/api/videos/${String(owned.video.id)}?deleteFile=true&deleteGenerated=true`,
    );
    expect(deleted.status, deleted.text).toBeLessThan(300);
  });
  expect(await mediaUnder(cove, OTHER_DRIVE)).toEqual([]);
});
