// A conversion tool writes a new file over a linked one. Whisparr goes on recording the old file, and the
// library sync removes the link to it.
import { expect } from "@cove-extensions/e2e";
import { fileOf, hostJobEnd } from "@cove-extensions/e2e/cove-api";
import { placeVideoUnregistered } from "@cove-extensions/e2e/seed-media";

import { test } from "../../lib/connected-fixture.mjs";
import { COVE_SHARED } from "../../lib/contract.mjs";
import { runLibrary } from "../../lib/job-steps.mjs";
import {
  changedLongAgo,
  identityOf,
  linkNameOf,
  nameAgain,
  namesIn,
  renameOnDisk,
  sharedBetweenBothProducts,
  TREE_FOLDER,
} from "../../lib/tree-steps.mjs";
import {
  changeMediaManagement,
  commandsNamed,
  commandNamesWhenIdle,
  ownedFileRows,
  rescan,
  sceneResource,
} from "../../lib/whisparr-instance.mjs";

test.use({ ownedMedia: true });

// Cove's scan skips a hidden folder.
const SEEDING = `${COVE_SHARED}/.seeding`;

/** The imports Whisparr was asked for, once it has finished them. */
async function importsIn(instance) {
  await commandNamesWhenIdle(instance);
  return await commandsNamed(instance, "ManualImport");
}

for (const { title, seeds } of [
  { title: "a converted file", seeds: false },
  { title: "a converted file whose old one still seeds", seeds: true },
]) {
  test(`a library sync gives Whisparr ${title} once, and the scene keeps its file when Whisparr reads the folder again`, async ({
    api,
    connected,
    isolatedCove,
  }) => {
    const { instance, owned } = connected;
    const cove = isolatedCove.container;
    const linkFolder = `${COVE_SHARED}/${TREE_FOLDER}/${owned.registeredAs}`;
    // On in a new Whisparr. A rescan then refuses a file with no audio track, which the converted one is. An
    // import that names the scene takes it.
    await changeMediaManagement(instance, { enableMediaInfo: true });
    const { path } = await fileOf(api, owned.video.id);
    // The clean-up keeps a link whose file changed a moment ago.
    await changedLongAgo(cove, path);

    await runLibrary(api, "the first sync");

    const old = linkNameOf(await identityOf(cove, path), ".mp4");
    expect(await namesIn(cove, linkFolder)).toEqual([old]);
    expect(await importsIn(instance)).toHaveLength(1);
    if (seeds) {
      await nameAgain(cove, path, SEEDING);
    }

    const converted = `${COVE_SHARED}/converting/converted.mp4`;
    await placeVideoUnregistered(isolatedCove, {
      fixtureName: "test-video-1080p.mp4",
      destPath: converted,
    });
    await renameOnDisk(cove, converted, path);
    await sharedBetweenBothProducts(cove, COVE_SHARED);
    const scan = await api.post("/api/jobs/scan");
    expect((await hostJobEnd(api, scan.json.jobId)).status).toBe("completed");

    const synced = await runLibrary(api, "the sync after the conversion");

    expect(synced.summary).toContain("1 imported by Whisparr, 1 link removed.");
    const current = linkNameOf(await identityOf(cove, path), ".mp4");
    expect(await namesIn(cove, linkFolder)).toEqual([current]);
    expect(await namesIn(cove, SEEDING)).toHaveLength(seeds ? 1 : 0);
    const imported = await importsIn(instance);
    expect(imported).toHaveLength(2);
    expect(
      (await ownedFileRows(instance, owned.entryId)).map((row) => row.relativePath),
      "Whisparr does not record the converted file",
    ).toContain(current);

    const again = await runLibrary(api, "the sync after that");

    expect(again.summary).toContain("0 imported by Whisparr");
    expect(await importsIn(instance), "the converted file was imported again").toEqual(imported);

    await rescan(instance, owned.entryId);

    expect(await sceneResource(instance, owned.registeredAs)).toMatchObject({
      hasFile: true,
      monitored: true,
      movieFile: { relativePath: current, quality: { quality: { resolution: 1080 } } },
    });
  });
}
