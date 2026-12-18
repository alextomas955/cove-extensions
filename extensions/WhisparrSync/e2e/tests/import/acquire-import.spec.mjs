// The whole acquire chain with real products: an indexer answers, qBittorrent downloads, Whisparr
// imports the download and reports it, and Cove opens the file that report named.
//
// A download client is used because Whisparr raises no `Download` event for a file it finds already
// on disk, and that event is the only one the extension acts on.
//
// Whisparr and qBittorrent mount the shared volume at /data and Cove mounts it at /shared, so a
// reported path resolves only if the extension re-roots it.
//
// Whisparr imports into the folder the extension keeps for the scene, which is inside the tree and
// hidden from Cove's scan. The extension has to give the file a second name under the library root
// and register that one.
import { WHISPARR_APP_USER, WHISPARR_DATA_MOUNT } from "@cove-extensions/e2e/whisparr";
import { pollUntil } from "@cove-extensions/e2e/poll";
import { addCoveLibraryRoot } from "@cove-extensions/e2e/seed-media";

import { provisionAcquirePipeline, seedAcquirableScene } from "../../lib/acquire-pipeline.mjs";
import { cleanupStack, expect, test } from "../../lib/connected-fixture.mjs";
import {
  CALLBACK_REGISTER_ROUTE,
  CALLBACK_STATUS_ROUTE,
  IMPORT_BANNER_ROUTE,
} from "../../lib/contract.mjs";
import { startFakeIndexer } from "../../lib/fake-indexer.mjs";
import { startQBittorrent } from "../../lib/qbittorrent-container.mjs";
import { videoPathsIn } from "../../lib/steps.mjs";
import { identityOf, sharedBetweenBothProducts, TREE_FOLDER } from "../../lib/tree-steps.mjs";
import {
  entryPath,
  ownedEntryHoldsFile,
  ownedFileRows,
} from "../../lib/whisparr-sync-fixtures.mjs";

const SPEC_BUDGET_MS = 600_000;

test.describe.configure({ timeout: SPEC_BUDGET_MS });

/** Whisparr's root folder and the download directory, both on the shared volume. */
const WHISPARR_MEDIA_ROOT = `${WHISPARR_DATA_MOUNT}/media`;
const WHISPARR_DOWNLOADS = `${WHISPARR_DATA_MOUNT}/downloads`;

/** The same volume as the Cove container reaches it. */
const COVE_SHARED = "/shared";
const COVE_MEDIA_ROOT = `${COVE_SHARED}/media`;

const DOWNLOAD_BUDGET_MS = 180_000;
const IMPORT_BUDGET_MS = 300_000;

// The library holds no file until the import, so the setup check cannot pass before the body runs.
test.use({ instanceMount: WHISPARR_DATA_MOUNT, setupReady: false, stashdbStub: true });

test("a grab downloads through a real engine, imports, and reaches Cove on Whisparr's own word", async ({
  isolatedCove,
  connected,
}) => {
  const { api, instance, run, whisparr } = connected;
  const container = whisparr.container;
  const cove = isolatedCove.container;

  const cleanup = cleanupStack();
  try {
    await container.exec(["mkdir", "-p", WHISPARR_DOWNLOADS], { user: "root" });

    const network = isolatedCove.container.getNetworkNames()[0];
    const fakeIndexer = await startFakeIndexer({ networkName: network });
    cleanup.push("the indexer", () => fakeIndexer.stop());
    const qbit = await startQBittorrent({
      networkName: network,
      dataVolume: isolatedCove.sharedVolume,
      dataMount: WHISPARR_DATA_MOUNT,
      downloadDir: WHISPARR_DOWNLOADS,
    });
    cleanup.push("the download client", () => qbit.stop());
    await provisionAcquirePipeline({ whisparrApi: instance, fakeIndexer, qbit });

    // The same directory as Whisparr's root. Without it the reported path re-roots under /shared
    // and misses the file by one directory.
    await addCoveLibraryRoot(api, COVE_MEDIA_ROOT, ["/data", "/data2", COVE_SHARED]);

    // The address is given because the default comes from this request, and localhost inside the
    // Whisparr container is Whisparr.
    const registered = await api.post(CALLBACK_REGISTER_ROUTE, {
      callbackAddress: isolatedCove.internalBaseUrl,
    });
    expect(
      registered.json?.status,
      `the callback did not register: ${registered.status} ${registered.text?.slice(0, 300)}`,
    ).toBe("registered");

    // Whisparr refuses a root folder that does not exist, and an import into a folder it cannot
    // write reports success and attaches no file.
    const treeRoot = `${WHISPARR_MEDIA_ROOT}/${TREE_FOLDER}`;
    await container.exec(["mkdir", "-p", treeRoot], { user: "root" });
    await container.exec(["chown", "-R", WHISPARR_APP_USER, WHISPARR_DATA_MOUNT], {
      user: "root",
    });

    const target = await seedAcquirableScene({ whisparr, treeRoot, run });

    await container.exec(["mkdir", "-p", target.folder], { user: "root" });
    await container.exec(["chown", "-R", WHISPARR_APP_USER, WHISPARR_DATA_MOUNT], {
      user: "root",
    });
    // After the ownership pass, which would otherwise take the root back off Cove.
    await sharedBetweenBothProducts(isolatedCove.container, COVE_MEDIA_ROOT);

    expect(
      await videoPathsIn(api),
      "Cove already held a video before anything was downloaded",
    ).toEqual([]);

    // Whisparr can compose a folder of its own below the root it is given, so only the tree is
    // asserted.
    expect(
      await entryPath(instance, target.entryId),
      "the instance no longer holds the entry inside the tree",
    ).toContain(`/${TREE_FOLDER}/`);

    // Interactive search, because the automatic one applies match and quality gates a synthetic
    // release cannot satisfy.
    let releases;
    try {
      releases = await pollUntil(
        async () => (await instance.get(`/api/v5/release?${target.releaseQuery}`)).json,
        (rows) => Array.isArray(rows) && rows.length > 0,
        { timeoutMs: 120_000, label: "the indexer answers with a release for the scene" },
      );
    } catch (failure) {
      // Three different faults look the same from here: the stub not serving, Whisparr unable
      // to reach it, and Whisparr reaching it and dropping the item it got back.
      const direct = await fetch(`${fakeIndexer.urlFromHost}/api?t=search&q=test`);
      console.error(
        "ACQUIRE DIAGNOSTIC indexer serves:",
        direct.status,
        (await direct.text()).slice(0, 300),
      );
      const listed = await instance.get("/api/v5/indexer");
      console.error(
        "ACQUIRE DIAGNOSTIC indexer row:",
        JSON.stringify(
          (listed.json ?? []).map((one) => ({
            name: one.name,
            enableInteractiveSearch: one.enableInteractiveSearch,
            enableAutomaticSearch: one.enableAutomaticSearch,
            fields: (one.fields ?? [])
              .filter((f) => ["baseUrl", "apiPath", "categories"].includes(f.name))
              .map((f) => [f.name, f.value]),
          })),
        ),
      );
      const tested = await instance.post("/api/v5/indexer/test", listed.json?.[0] ?? {});
      console.error("ACQUIRE DIAGNOSTIC indexer test:", tested.status, tested.text?.slice(0, 400));
      throw failure;
    }
    const grabbed = await instance.post("/api/v5/release", {
      ...releases[0],
      ...target.grabFields,
    });
    expect(grabbed.status, `the grab was refused: ${grabbed.text?.slice(0, 400)}`).toBeLessThan(
      400,
    );

    await pollUntil(
      () => qbit.torrents(),
      (torrents) => torrents.length > 0 && torrents[0].progress === 1,
      {
        timeoutMs: DOWNLOAD_BUDGET_MS,
        intervalMs: 2000,
        label: "qBittorrent completes the download",
      },
    );

    try {
      await pollUntil(
        () => ownedEntryHoldsFile(instance, target.entryId),
        (holds) => holds === true,
        {
          timeoutMs: IMPORT_BUDGET_MS,
          intervalMs: 2000,
          label: "Whisparr imports the completed download and attaches the file",
        },
      );
    } catch (failure) {
      const queue = await instance.get("/api/v5/queue?pageSize=20");
      console.error(
        "ACQUIRE DIAGNOSTIC queue:",
        JSON.stringify(
          (queue.json?.records ?? []).map((record) => ({
            status: record.status,
            state: record.trackedDownloadState,
            tracked: record.trackedDownloadStatus,
            messages: (record.statusMessages ?? []).flatMap((message) => [
              message.title,
              ...(message.messages ?? []),
            ]),
          })),
        ),
      );
      throw failure;
    }

    const importedRows = await ownedFileRows(instance, target.entryId);
    const whisparrPath = importedRows[0]?.path;
    expect(
      whisparrPath,
      `Whisparr reports no file for the catalogue entry: ${JSON.stringify(importedRows).slice(0, 300)}`,
    ).toBeDefined();

    // A placed file goes to the top of the library root its tree sits under.
    const arrivalAsCoveReachesIt = whisparrPath.replace(WHISPARR_DATA_MOUNT, COVE_SHARED);
    const expectedCovePath = `${COVE_MEDIA_ROOT}/${arrivalAsCoveReachesIt.split("/").pop()}`;

    try {
      const held = await pollUntil(
        () => videoPathsIn(api),
        (paths) => paths.length > 0,
        {
          timeoutMs: IMPORT_BUDGET_MS,
          intervalMs: 2000,
          label: "Cove holds a video for the file Whisparr imported",
        },
      );

      expect(held.length, `Cove holds more than the one imported file: ${held.join(", ")}`).toBe(1);
      expect(held[0], "Cove registered a file other than the one it placed").toBe(expectedCovePath);

      // Whisparr goes on recording the tree path, so that name has to stay.
      const arrival = await identityOf(cove, arrivalAsCoveReachesIt);
      const placed = await identityOf(cove, held[0]);
      expect(
        arrival,
        `the path the instance recorded resolves to nothing: ${arrivalAsCoveReachesIt}`,
      ).not.toBeNull();
      expect(
        { device: placed?.device, number: placed?.number },
        "the file Cove registered is a different file from the one Whisparr imported, so the bytes were copied",
      ).toEqual({ device: arrival?.device, number: arrival?.number });

      // Cove's own scan could also have found the file, so the recorded delivery is what shows
      // that Whisparr reported it.
      const delivered = await api.get(CALLBACK_STATUS_ROUTE);
      expect(
        delivered.status,
        `the callback status was not read: ${String(delivered.status)} ${String(delivered.text).slice(0, 300)}`,
      ).toBe(200);
      expect(
        delivered.json?.lastEventSecretPosition ?? null,
        "no delivery ever reached the extension, so the file was registered by something else",
      ).toBe("outOfBand");
    } catch (failure) {
      const status = await api.get(CALLBACK_STATUS_ROUTE);
      console.error(
        "ACQUIRE DIAGNOSTIC callback:",
        JSON.stringify({
          status: status.json?.status,
          lastEventSecretPosition: status.json?.lastEventSecretPosition,
        }),
      );
      const banner = await api.get(IMPORT_BANNER_ROUTE);
      console.error("ACQUIRE DIAGNOSTIC banner:", banner.text?.slice(0, 700));
      const where = await container.exec([
        "sh",
        "-c",
        `find ${WHISPARR_DATA_MOUNT} -type f -printf '%i %p\n' 2>/dev/null || find ${WHISPARR_DATA_MOUNT} -type f`,
      ]);
      console.error("ACQUIRE DIAGNOSTIC files:", where.output.trim());
      console.error("ACQUIRE DIAGNOSTIC imported path:", whisparrPath);

      // A null arrival is an import that landed somewhere else. A null placed beside an arrival is
      // a placement that was refused.
      console.error(
        "ACQUIRE DIAGNOSTIC placement:",
        JSON.stringify({
          registeredAt: await entryPath(instance, target.entryId),
          arrival: await identityOf(cove, arrivalAsCoveReachesIt),
          placed: await identityOf(cove, expectedCovePath),
        }),
      );

      const owners = await container.exec([
        "sh",
        "-c",
        `id; ls -la ${WHISPARR_DATA_MOUNT} ${WHISPARR_MEDIA_ROOT} 2>&1`,
      ]);
      console.error("ACQUIRE DIAGNOSTIC ownership:", owners.output.trim().slice(0, 900));

      const logs = await container.exec([
        "sh",
        "-c",
        "grep -hiE 'Nullable|NotificationService|Cove Whisparr Sync|OnDownload|webhook' /config/logs/*.txt 2>/dev/null | tail -n 20",
      ]);
      console.error("ACQUIRE DIAGNOSTIC log:", logs.output.trim().slice(0, 2000));

      // The extension logs a contained failure and logs nothing for a delivery it ignored.
      const coveLog = await isolatedCove.container.exec([
        "sh",
        "-c",
        "grep -hE 'WhisparrSync[.]|ERR|WRN' /config/logs/*.log /config/logs/*.txt 2>/dev/null | tail -n 20",
      ]);
      console.error("ACQUIRE DIAGNOSTIC cove log:", coveLog.output.trim().slice(0, 1800));

      const raw = await api.get("/api/videos?perPage=100");
      console.error("ACQUIRE DIAGNOSTIC videos raw:", raw.status, raw.text?.slice(0, 400));
      throw failure;
    }
  } finally {
    await cleanup.unwind();
  }
});
