// A conversion tool writes a new file over one that Whisparr records, under the same name.
import { expect } from "@cove-extensions/e2e";
import { fileOf, hostJobEnd } from "@cove-extensions/e2e/cove-api";
import { placeVideoUnregistered } from "@cove-extensions/e2e/seed-media";

import { test } from "../../lib/connected-fixture.mjs";
import { COVE_SHARED } from "../../lib/contract.mjs";
import { identityOf, renameOnDisk, sharedBetweenBothProducts } from "../../lib/disk-steps.mjs";
import { expectRecorded, runLibrary } from "../../lib/job-steps.mjs";
import {
  changeMediaManagement,
  commandsNamed,
  commandNamesWhenIdle,
  rescan,
  sceneResource,
} from "../../lib/whisparr-instance.mjs";

test.use({ ownedMedia: true });

/** The imports Whisparr was asked for, once it has finished them. */
async function importsIn(instance) {
  await commandNamesWhenIdle(instance);
  return await commandsNamed(instance, "ManualImport");
}

test("a scene keeps its file when that is converted, after a library sync and when Whisparr reads the folder again", async ({
  api,
  connected,
  isolatedCove,
}) => {
  const { instance, owned } = connected;
  const cove = isolatedCove.container;
  // On in a new Whisparr. A rescan then refuses a new file with no audio track, which the converted one is.
  await changeMediaManagement(instance, { enableMediaInfo: true });
  const { path } = await fileOf(api, owned.video.id);

  await runLibrary(api, "the first sync");
  await expectRecorded(instance, owned.entryId, [path]);
  const imported = await importsIn(instance);
  expect(imported).toHaveLength(1);

  const before = await identityOf(cove, path);
  const converted = `${COVE_SHARED}/converting/converted.mp4`;
  await placeVideoUnregistered(isolatedCove, {
    fixtureName: "test-video-1080p.mp4",
    destPath: converted,
  });
  await renameOnDisk(cove, converted, path);
  await sharedBetweenBothProducts(cove, COVE_SHARED);
  const after = await identityOf(cove, path);
  expect(after.number).not.toBe(before.number);
  const scan = await api.post("/api/jobs/scan");
  expect((await hostJobEnd(api, scan.json.jobId)).status).toBe("completed");

  await runLibrary(api, "the sync after the conversion");
  expect(await importsIn(instance), "the file was imported again").toEqual(imported);
  await rescan(instance, owned.entryId);

  await expectRecorded(instance, owned.entryId, [path]);
  expect(await sceneResource(instance, owned.registeredAs)).toMatchObject({
    hasFile: true,
    monitored: true,
  });
  expect(await identityOf(cove, path)).toEqual(after);
});
