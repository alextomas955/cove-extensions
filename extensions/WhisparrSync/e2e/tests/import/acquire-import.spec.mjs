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
import { cleanupStack, registerWebhook, test } from "../../lib/connected-fixture.mjs";
import {
  CALLBACK_STATUS_ROUTE,
  COVE_SHARED,
  extensionRoute,
  IMPORT_BANNER_ROUTE,
} from "../../lib/contract.mjs";
import { identityOf, sharedBetweenBothProducts, TREE_FOLDER } from "../../lib/tree-steps.mjs";
import { WHISPARR_DATA_MOUNT } from "../../lib/whisparr-fixture.mjs";
import { WHISPARR_APP_USER } from "../../lib/whisparr-images.mjs";
import { entryPath, ownedEntryHoldsFile } from "../../lib/whisparr-instance.mjs";

const SPEC_BUDGET_MS = 600_000;

test.describe.configure({ timeout: SPEC_BUDGET_MS });

const IMPORT_BUDGET_MS = 300_000;

const asCoveReachesIt = (path) => path.replace(WHISPARR_DATA_MOUNT, COVE_SHARED);

// Cove finds the library in this Whisparr only with the path that the test enters.
test.use({ instanceMount: WHISPARR_DATA_MOUNT, setupReady: false, stashdbStub: true });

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
    // The status carries the callback secret, so only its two readings are printed.
    callback: async () => {
      const { status, lastEventSecretPosition } = (await api.get(CALLBACK_STATUS_ROUTE)).json;
      return JSON.stringify({ status, lastEventSecretPosition });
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

test("a real download reaches Cove from a root folder inside the library, and from the folder for links", async ({
  isolatedCove,
  connected,
}) => {
  const { api, instance, run, whisparr } = connected;
  const container = whisparr.container;
  const cove = isolatedCove.container;

  const cleanup = cleanupStack();
  try {
    const indexer = await startDownloads({
      isolatedCove,
      whisparr,
      cleanup,
      dataMount: WHISPARR_DATA_MOUNT,
    });

    // Whisparr refuses a root folder that does not exist, and an import into a folder it cannot
    // write reports success and attaches no file.
    const treeRoot = `${WHISPARR_DATA_MOUNT}/${TREE_FOLDER}`;
    await container.exec(["mkdir", "-p", treeRoot], { user: "root" });
    await container.exec(["chown", "-R", WHISPARR_APP_USER, WHISPARR_DATA_MOUNT], {
      user: "root",
    });

    // An entry under a folder that no declared root holds is moved under the root it came from, and
    // its completed download is then imported outside that folder.
    const declared = await instance.post("/api/v5/rootfolder", { path: treeRoot });
    expect(declared.ok, `Whisparr refused the root folder: ${declared.text}`).toBe(true);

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

    // Cove's scan does not see the folder for links, so the extension gives a file there a second
    // name at the top of the library path and registers that one.
    const placements = [
      {
        where: "the root folder",
        scene: { releaseDate: "2025-01-01" },
        folder: `${WHISPARR_DATA_MOUNT}/media/`,
        inCove: asCoveReachesIt,
      },
      {
        where: "the folder for links",
        scene: { releaseDate: "2025-01-02", rootFolderPath: treeRoot },
        folder: `${treeRoot}/`,
        inCove: (path) => `${COVE_SHARED}/${path.split("/").pop()}`,
      },
    ];
    for (const { where, scene, folder, inCove } of placements) {
      const target = await seedSiteScene(whisparr, {
        foreignId: randomUUID(),
        title: `Acquire ${run}`,
        ...scene,
      });
      await container.exec(["mkdir", "-p", target.path], { user: "root" });
      await container.exec(["chown", "-R", WHISPARR_APP_USER, WHISPARR_DATA_MOUNT], {
        user: "root",
      });
      // After the ownership pass, which would otherwise take the library from Cove.
      await sharedBetweenBothProducts(cove, COVE_SHARED);

      const heldBefore = await videoPathsIn(api);
      try {
        const imported = await download(instance, target.id);
        expect(imported.path, `Whisparr put the file outside ${where}`).toContain(folder);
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
            label: `Cove holds a video for the file Whisparr imported into ${where}`,
          },
        );
        expect(added).toEqual([inCove(imported.path)]);

        // Whisparr goes on recording its own path, so that name has to stay.
        const arrival = await identityOf(cove, asCoveReachesIt(imported.path));
        const registered = await identityOf(cove, added[0]);
        expect(arrival, `the path Whisparr recorded is gone: ${imported.path}`).not.toBeNull();
        expect(
          { device: registered?.device, number: registered?.number },
          "the file Cove registered is a different file from the one Whisparr imported, so the bytes were copied",
        ).toEqual({ device: arrival?.device, number: arrival?.number });
      } catch (error_) {
        await printWhereItStopped({ api, cove, indexer, instance, target, whisparr });
        throw error_;
      }
    }

    // Cove's own scan could also have found the files, so the recorded delivery is what shows that
    // Whisparr reported them.
    const delivered = await api.get(CALLBACK_STATUS_ROUTE);
    expect(
      delivered.json?.lastEventSecretPosition ?? null,
      "no delivery ever reached the extension, so the files were registered by something else",
    ).toBe("outOfBand");
  } finally {
    await cleanup.unwind();
  }
});
