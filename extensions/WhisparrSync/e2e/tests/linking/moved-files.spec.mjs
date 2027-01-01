// The backend suite hands the extension the event of a changed file itself. This shows that Cove raises one
// for each way that a file gets another name or folder, and what a real Whisparr then records.
import { expect } from "@cove-extensions/e2e";
import { fileOf, hostJobEnd } from "@cove-extensions/e2e/cove-api";
import { pollUntil } from "@cove-extensions/e2e/poll";
import { placeVideoUnregistered } from "@cove-extensions/e2e/seed-media";

import { RENAMER_ROUTE, test } from "../../lib/connected-fixture.mjs";
import { COVE_SHARED } from "../../lib/contract.mjs";
import { growOnDisk, mediaUnder, moveInCove, renameOnDisk } from "../../lib/disk-steps.mjs";
import {
  cleanUpAfter,
  expectRecorded,
  filesUpdatedAfter,
  runLibrary,
} from "../../lib/job-steps.mjs";
import { entryPath, rescan, sceneResource } from "../../lib/whisparr-instance.mjs";

const MOVED_TO = `${COVE_SHARED}/media/moved`;
const SHARED_WITH_ANOTHER = `${COVE_SHARED}/media/shared`;

test.use({ ownedMedia: true, renamer: "enabled" });

test("Whisparr follows a file that Cove moves, that is renamed outside Cove and that Renamer renames, and gets the next file of a scene when one is deleted", async ({
  api,
  connected,
  isolatedCove,
}) => {
  test.slow();
  const { instance, owned } = connected;
  const cove = isolatedCove.container;
  const { video } = owned;
  const pathOf = async ({ id }) => (await fileOf(api, id)).path;

  await runLibrary(api, "the first pass");
  await expectRecorded(instance, owned.entryId, [await pathOf(video)]);

  await test.step("Cove moves the file", async () => {
    const said = await filesUpdatedAfter(api, "the move", () =>
      moveInCove(api, cove, [video], MOVED_TO),
    );
    expect(said).toContain("1 file linked.");
    const moved = await pathOf(video);
    expect(moved.startsWith(`${MOVED_TO}/`), moved).toBe(true);
    await expectRecorded(instance, owned.entryId, [moved]);
    expect(await entryPath(instance, owned.entryId)).toBe(MOVED_TO);
  });

  const scan = async () => {
    const started = await api.post("/api/jobs/scan");
    expect((await hostJobEnd(api, started.json.jobId)).status).toBe("completed");
  };

  await test.step("it is renamed outside Cove, and Cove scans", async () => {
    const outside = `${MOVED_TO}/renamed outside.mp4`;
    await growOnDisk(cove, await pathOf(video));
    await scan();
    await renameOnDisk(cove, await pathOf(video), outside);
    await filesUpdatedAfter(api, "the scan", scan);
    expect(await pathOf(video)).toBe(outside);
    await expectRecorded(instance, owned.entryId, [outside]);
  });

  await test.step("Renamer renames it", async () => {
    const saved = await api.put(
      `${RENAMER_ROUTE}/data/options`,
      JSON.stringify({ FilenameTemplate: "$title", AutoRenamerOnUpdate: true }),
    );
    expect(saved.status, saved.text).toBe(200);
    await filesUpdatedAfter(api, "the rename", async () => {
      const titled = await api.put(`/api/videos/${String(video.id)}`, { title: "Harbour Lights" });
      expect(titled.ok, titled.text).toBe(true);
    });
    const renamed = await pollUntil(
      () => pathOf(video),
      (path) => path.endsWith("/Harbour Lights.mp4"),
      { timeoutMs: 60_000, label: "Renamer to rename the file" },
    );
    await expectRecorded(instance, owned.entryId, [renamed]);
  });

  const withItsOldName = `${SHARED_WITH_ANOTHER}/Harbour Lights.mp4`;
  await test.step("it goes to a folder where another video has its name", async () => {
    await placeVideoUnregistered(isolatedCove, {
      fixtureName: "test-video-1080p.mp4",
      destPath: withItsOldName,
    });
    const numbered = `${SHARED_WITH_ANOTHER}/Harbour Lights (1).mp4`;
    await renameOnDisk(cove, await pathOf(video), numbered);
    await filesUpdatedAfter(api, "the scan", scan);
    expect(await pathOf(video)).toBe(numbered);
    await rescan(instance, owned.entryId);
    await expectRecorded(instance, owned.entryId, [numbered]);
  });

  const deleteWithFile = async ({ id }) => {
    const deleted = await api.delete(
      `/api/videos/${String(id)}?deleteFile=true&deleteGenerated=true`,
    );
    expect(deleted.status, deleted.text).toBeLessThan(300);
  };

  const another = await owned.ownAnother();
  await test.step("its video is deleted, and the scene has another one", async () => {
    await filesUpdatedAfter(api, "the delete", () =>
      cleanUpAfter(api, "the delete", () => deleteWithFile(video)),
    );
    await expectRecorded(instance, owned.entryId, [await pathOf(another)]);
    expect((await sceneResource(instance, owned.registeredAs)).monitored).toBe(true);
  });

  await test.step("the last video of the scene is deleted", async () => {
    await cleanUpAfter(api, "the last delete", () => deleteWithFile(another));
    expect((await sceneResource(instance, owned.registeredAs)).monitored).toBe(false);
    expect(await mediaUnder(cove, COVE_SHARED)).toEqual([withItsOldName]);
  });
});
