// The whole chain with real products: an indexer answers, qBittorrent downloads, Whisparr imports
// the download and reports it, and Cove opens the file that report named.
//
// A download client is used because Whisparr raises no `Download` event for a file it finds already
// on disk, and that event is the only one the extension acts on.
//
// Whisparr's root folder is a folder inside Cove's library path, and the two products have two paths to
// that library.
import { randomUUID } from "node:crypto";

import { expect } from "@cove-extensions/e2e";
import { videoPathsIn } from "@cove-extensions/e2e/cove-api";
import { tailContainerLog } from "@cove-extensions/e2e/harness";
import { pollUntil } from "@cove-extensions/e2e/poll";
import { seedVideo } from "@cove-extensions/e2e/seed-media";

import { download, seedSiteScene, startDownloads } from "../../lib/acquire-pipeline.mjs";
import { registerWebhook, test } from "../../lib/connected-fixture.mjs";
import {
  CALLBACK_STATUS_ROUTE,
  COVE_SHARED,
  extensionRoute,
  IMPORT_BANNER_ROUTE,
} from "../../lib/contract.mjs";
import { sharedBetweenBothProducts } from "../../lib/disk-steps.mjs";
import { WHISPARR_DATA_MOUNT } from "../../lib/whisparr-fixture.mjs";
import { WHISPARR_APP_USER } from "../../lib/whisparr-images.mjs";
import { entryPath, ownedEntryHoldsFile } from "../../lib/whisparr-instance.mjs";

const IMPORT_BUDGET_MS = 120_000;

const asCoveReachesIt = (path) => path.replace(WHISPARR_DATA_MOUNT, COVE_SHARED);

// Cove finds the library in this Whisparr only with the path that the test enters.
test.use({ instanceMount: WHISPARR_DATA_MOUNT, setupReady: false, stashdbStub: true });

/**
 * When Whisparr last reported an import, or null. The extension sets it before it handles the report. A
 * scan of Cove's does not move it.
 */
const lastImport = async (api) => (await api.get(CALLBACK_STATUS_ROUTE)).json?.lastImportAtUtc;

/**
 * One timeout here can stand for an indexer that serves nothing, a release or a download Whisparr
 * dropped, a report that never left it, and a file Cove refused.
 */
async function printWhereItStopped({ api, cove, indexer, instance, target, whisparr }) {
  const inWhisparr = async (line) =>
    (await whisparr.container.exec(["sh", "-c", line])).output.trim();
  const readings = {
    "indexer serves": async () => {
      const direct = await fetch(`${indexer.urlFromHost}/api?t=search&q=test`);
      return `${String(direct.status)} ${await direct.text()}`;
    },
    "indexer, as Whisparr reaches and holds it": async () => {
      const [held] = (await instance.get("/api/v5/indexer")).json;
      const tested = await instance.post("/api/v5/indexer/test", held);
      return `${String(tested.status)} ${tested.text} ${JSON.stringify(held)}`;
    },
    queue: async () => (await instance.get("/api/v5/queue?pageSize=20")).text,
    "entry in Whisparr": async () => await entryPath(instance, target.id),
    "Whisparr's files, with owner and file number": () =>
      inWhisparr(`id; find ${WHISPARR_DATA_MOUNT} -exec stat -c '%U %a %i %n' {} +`),
    // The status carries the callback secret, so only these readings are printed.
    callback: async () => {
      const { status, lastEventSecretPosition } = (await api.get(CALLBACK_STATUS_ROUTE)).json;
      return JSON.stringify({ status, lastEventSecretPosition, lastImport: await lastImport(api) });
    },
    banner: async () => (await api.get(IMPORT_BANNER_ROUTE)).text,
    videos: async () => (await api.get("/api/videos?perPage=100")).text,
    "Whisparr's log": () =>
      inWhisparr(
        "grep -hiE 'Nullable|NotificationService|Cove Whisparr Sync|OnDownload|webhook' /config/logs/*.txt | grep -v Migration | sort -u | tail -c 2000",
      ),
    // The extension logs a contained failure and logs nothing for a delivery it ignored.
    "Cove's log": async () =>
      (await tailContainerLog(cove, { lines: 400 }))
        .split("\n")
        .filter((line) => /WhisparrSync\.| ERR\]| WRN\]/.test(line))
        .join("\n")
        .slice(-2000),
  };
  for (const [what, read] of Object.entries(readings)) {
    const said = await read().catch((cause) => `not read: ${String(cause)}`);
    console.error(`[acquire] ${what}: ${said.slice(0, 2000)}`);
  }
}

test("a real download reaches Cove from a root folder inside the library", async ({
  isolatedCove,
  connected,
}) => {
  const { api, cleanup, instance, run, whisparr } = connected;
  const container = whisparr.container;
  const cove = isolatedCove.container;

  const indexer = await startDownloads({
    isolatedCove,
    whisparr,
    cleanup,
    dataMount: WHISPARR_DATA_MOUNT,
  });

  // Whisparr refuses a root folder that does not exist, and an import into a folder it cannot
  // write reports success and attaches no file.
  await container.exec(["chown", "-R", WHISPARR_APP_USER, WHISPARR_DATA_MOUNT], {
    user: "root",
  });

  // The sample is what Cove asks Whisparr about, to check the entered path.
  await seedVideo(isolatedCove, {
    destDir: COVE_SHARED,
    destName: `Cove E2E Setup Sample ${run}.mp4`,
  });
  await sharedBetweenBothProducts(cove, COVE_SHARED);
  const entered = await api.put(extensionRoute("addressing/folder-mappings"), {
    coveRoot: COVE_SHARED,
    instancePath: WHISPARR_DATA_MOUNT,
  });
  expect(entered.json?.outcome, entered.text).toBe("stored");
  await registerWebhook(api, isolatedCove);
  expect(await lastImport(api)).toBeNull();

  const target = await seedSiteScene(whisparr, {
    foreignId: randomUUID(),
    title: `Acquire ${run}`,
    releaseDate: "2025-01-01",
  });
  await container.exec(["mkdir", "-p", target.path], { user: "root" });
  await container.exec(["chown", "-R", WHISPARR_APP_USER, WHISPARR_DATA_MOUNT], {
    user: "root",
  });
  // After the ownership pass, which would otherwise take the library from Cove.
  await sharedBetweenBothProducts(cove, COVE_SHARED);

  const heldBefore = await videoPathsIn(api);
  const importedBefore = await lastImport(api);
  try {
    const { importedPath } = (await download(instance, target.id)).data;
    expect(importedPath, "Whisparr put the file outside its root folder").toContain(
      `${WHISPARR_DATA_MOUNT}/media/`,
    );
    // A file can be registered and attached to nothing.
    await expect
      .poll(() => ownedEntryHoldsFile(instance, target.id), {
        message: "Whisparr's entry does not read as holding the file",
      })
      .toBe(true);

    const added = await pollUntil(
      async () => (await videoPathsIn(api)).filter((path) => !heldBefore.includes(path)),
      (paths) => paths.length > 0,
      {
        timeoutMs: IMPORT_BUDGET_MS,
        intervalMs: 2000,
        label: "Cove holds a video for the file Whisparr imported",
      },
    );
    expect(added).toEqual([asCoveReachesIt(importedPath)]);
    await expect
      .poll(() => lastImport(api), {
        message: "Whisparr reported no import, so something else registered the file",
      })
      .not.toBe(importedBefore);
  } catch (error_) {
    await printWhereItStopped({ api, cove, indexer, instance, target, whisparr });
    throw error_;
  }
});
