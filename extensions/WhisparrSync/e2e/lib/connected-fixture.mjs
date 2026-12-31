// One Cove installation per test, with one Whisparr instance connected to it, addressed by both the
// browser and the API client.
import { randomUUID } from "node:crypto";

import { setMetadataServers } from "@cove-extensions/e2e/cove-api";
import { extensionFromCatalog } from "@cove-extensions/e2e/resolve-extension";
import { seedVideo } from "@cove-extensions/e2e/seed-media";

import { startProviderStub, STASHDB_STUB_SERVER, WHISPARR_METADATA_URL } from "./provider-stub.mjs";
import {
  CALLBACK_REGISTER_ROUTE,
  SETUP_CHECK_ROUTE,
  STASHDB_ENDPOINT,
  WHISPARR_ROOT,
} from "./contract.mjs";
import { sharedBetweenBothProducts } from "./disk-steps.mjs";
import { startWhisparr } from "./whisparr-fixture.mjs";
import { WHISPARR_APP_USER } from "./whisparr-images.mjs";
import { changeMediaManagement, changeNaming, whisparrEntity } from "./whisparr-instance.mjs";
import {
  connectWhisparr,
  seedCoveStudio,
  test as base,
  isolatedCoveFixture,
} from "./whisparr-sync-fixtures.mjs";

const RENAMER = extensionFromCatalog("Renamer");
export const RENAMER_ROUTE = RENAMER.route;

/**
 * Stops its resources newest first. The installation stops after them and removes the shared
 * volume, and Docker removes no volume a container still mounts.
 */
function cleanupStack() {
  const registered = [];
  return {
    push(label, stop) {
      registered.push({ label, stop });
    },
    // Never throws. It runs in a `finally`, where a teardown error would replace the failure a reader
    // needs.
    async unwind() {
      for (const { label, stop } of [...registered].reverse()) {
        try {
          await stop();
        } catch (cause) {
          console.error(`[cleanup] ${label} did not stop: ${cause?.message ?? String(cause)}`);
        }
      }
    },
  };
}

/**
 * Registers one file with Cove, under `studio`, in a folder the instance also reaches. The
 * extension offers the instance only files that Cove holds.
 *
 * `destDir` is the instance's spelling of the folder, and the file is registered at Cove's spelling
 * of it. Both products write this volume as their own user, so both get write access.
 */
export async function ownFile({
  api,
  isolatedCove,
  instanceContainer,
  instanceMount,
  studio,
  destDir,
  destName,
  identity,
}) {
  const onInstance = instanceMount ?? isolatedCove.sharedPath;
  const video = await seedVideo(isolatedCove, {
    destDir: `${isolatedCove.sharedPath}${destDir.slice(onInstance.length)}`,
    destName,
  });
  const owned = await api.put(`/api/videos/${String(video.id)}`, {
    studioId: studio.id,
    remoteIds: [identity],
  });
  if (owned.status >= 300) {
    throw new Error(
      `ownFile: putting the seeded video under the studio answered ${String(owned.status)}: ${String(owned.text).slice(0, 300)}`,
    );
  }
  await instanceContainer.exec(["chown", "-R", WHISPARR_APP_USER, onInstance], {
    user: "root",
  });
  await sharedBetweenBothProducts(isolatedCove.container, isolatedCove.sharedPath);
  return video;
}

/**
 * Seeds one scene on the instance and one file for it in Cove, in a folder that is not the instance's own
 * folder for the scene. The scene comes first, because the instance attaches a file only to an entry it
 * already holds.
 */
async function ownMedia({ api, isolatedCove, whisparr, instanceMount, studio, run }) {
  const remoteId = `cove-e2e-owned-scene-${run}`;
  const scene = await whisparr.seedEntity({
    kind: "scene",
    foreignId: remoteId,
    title: `Cove E2E Owned Scene ${run}`,
    monitored: true,
  });
  const own = (destName) =>
    ownFile({
      api,
      isolatedCove,
      instanceContainer: whisparr.container,
      instanceMount,
      studio,
      destDir: `${scene.rootFolderPath}/${studio.name}`,
      destName,
      identity: { endpoint: STASHDB_ENDPOINT, remoteId },
    });
  return {
    entryId: scene.id,
    registeredAs: remoteId,
    video: await own(`Cove E2E Owned Scene ${run} 1080p WEBDL.mp4`),
    ownAnother: () => own(`Cove E2E Owned Scene ${run} again 720p WEBDL.mp4`),
  };
}

/**
 * Where the instance's catalogue is rooted, and where the library's volume is mounted in it. The
 * volume is always mounted, because the extension sends nothing to an instance whose root folders
 * match no Cove library path.
 *
 * `instanceMount` differs from Cove's path, so a path under it resolves only when the extension
 * maps it.
 */
function mediaFor({ ownedMedia, instanceMount }, isolatedCove) {
  const dataVolume = isolatedCove.sharedVolume;
  if (!ownedMedia && instanceMount === null) {
    return { rootFolder: WHISPARR_ROOT, dataVolume, dataMount: WHISPARR_ROOT };
  }
  const dataMount = instanceMount ?? isolatedCove.sharedPath;
  return { rootFolder: `${dataMount}/media`, dataVolume, dataMount };
}

export async function registerWebhook(api, isolatedCove) {
  // The default address comes from the request that registers, and localhost inside the Whisparr
  // container is Whisparr.
  const registered = await api.post(CALLBACK_REGISTER_ROUTE, {
    callbackAddress: isolatedCove.internalBaseUrl,
  });
  if (registered.json?.status !== "registered") {
    throw new Error(
      `registerWebhook: the import webhook did not register: ${String(registered.status)} ${String(registered.text).slice(0, 300)}`,
    );
  }
}

/**
 * Registers the import webhook and takes a fresh setup reading, which must be ready. The extension
 * refuses every request that changes Whisparr until it holds a ready reading.
 */
export async function setUpForSync(api, isolatedCove) {
  await registerWebhook(api, isolatedCove);

  const checked = await api.post(SETUP_CHECK_ROUTE, {});
  if (checked.json?.ready !== true) {
    const failing = (checked.json?.items ?? []).filter((item) => item.state !== "passed");
    throw new Error(
      `setUpForSync: the setup check answered ${String(checked.status)} and is not ready. The checks that did not pass: ${JSON.stringify(failing)}`,
    );
  }
}

const connectedTest = base.extend({
  // Seeds one scene the instance holds and a file for it in the library.
  ownedMedia: [false, { option: true }],

  // Where the instance mounts the library's volume, when that is not Cove's path.
  instanceMount: [null, { option: true }],

  // Stands in for the metadata service, for Cove and for Whisparr. Off, Cove declares no metadata
  // server and Whisparr refuses every add.
  stashdbStub: [false, { option: true }],

  // Off, the fixture seeds no sample file, registers no webhook and takes no setup reading. A spec
  // that arranges the library or the roots itself calls setUpForSync once it has.
  setupReady: [true, { option: true }],

  // "enabled" or "disabled" installs the Renamer beside Whisparr Sync, in that state from before the
  // connection.
  renamer: [null, { option: true }],

  // The members of Whisparr's naming settings a spec sets before the connection. Renaming is off
  // unless they turn it on.
  whisparrNaming: [{}, { option: true }],

  isolatedCove: isolatedCoveFixture(),

  // Both are overridden, so that the browser and the client use this installation and not the
  // worker's.
  baseUrl: async ({ isolatedCove }, use) => {
    await use(isolatedCove.baseUrl);
  },

  api: async ({ isolatedCove }, use) => {
    await use(isolatedCove.api);
  },

  /**
   * The installation with one Whisparr connected, and one Cove studio that Whisparr holds
   * unmonitored. Unless `setupReady` is off, every setup check passes before the test body runs.
   *
   * `cleanup` takes the stop of a container that the test starts. The stop runs also after a test
   * that timed out, which ends the test body without its `finally`.
   */
  connected: async (
    { isolatedCove, api, ownedMedia, instanceMount, stashdbStub, setupReady, whisparrNaming },
    use,
  ) => {
    const cleanup = cleanupStack();
    try {
      const run = randomUUID().slice(0, 8);
      const network = isolatedCove.container.getNetworkNames()[0];

      // Before the connection, so the extension's first read already resolves the source.
      if (stashdbStub) {
        const stub = await startProviderStub({ networkName: network });
        cleanup.push("the provider stub", () => stub.stop());
      }
      await setMetadataServers(api, stashdbStub ? [STASHDB_STUB_SERVER] : []);

      const whisparr = await startWhisparr({
        network,
        metadataUrl: stashdbStub ? WHISPARR_METADATA_URL : undefined,
        ...mediaFor({ ownedMedia, instanceMount }, isolatedCove),
      });
      cleanup.push("the Whisparr instance", () => whisparr.stop());
      const instance = whisparr.api;

      const remoteId = `cove-e2e-studio-${run}`;
      const studioName = `Cove E2E Studio ${run}`;
      await whisparr.seedEntity({ kind: "studio", foreignId: remoteId, title: studioName });
      const studio = await seedCoveStudio(api, {
        name: studioName,
        remoteIds: [{ endpoint: STASHDB_ENDPOINT, remoteId }],
      });

      // Before the connection, so the extension's first read of the library already sees it.
      const owned = ownedMedia
        ? await ownMedia({ api, isolatedCove, whisparr, instanceMount, studio, run })
        : null;

      // The root folder check needs a library file the instance can find under its root. Outside every
      // studio, so no entity owns it.
      if (setupReady && owned === null && instanceMount === null) {
        await seedVideo(isolatedCove, {
          destDir: isolatedCove.sharedPath,
          destName: `Cove E2E Setup Sample ${run}.mp4`,
        });
      }
      await sharedBetweenBothProducts(isolatedCove.container, isolatedCove.sharedPath);

      // Set before the connection, which can act on what it reads there. The setup check reads
      // them.
      const namingAtConnect = await changeNaming(instance, {
        renameMovies: false,
        renameScenes: false,
        sceneFolderFormat: "scenes/{Studio CleanTitle}",
        ...whisparrNaming,
      });
      // With `enableMediaInfo` off, Whisparr reads no media info from a file already in a scene's
      // folder, and so accepts one that has no audio track.
      await changeMediaManagement(instance, {
        autoRenameFolders: false,
        copyUsingHardlinks: true,
        enableMediaInfo: false,
      });

      await connectWhisparr(api, whisparr);

      if (setupReady) await setUpForSync(api, isolatedCove);

      await use({
        api,
        cleanup,
        instance,
        namingAtConnect,
        owned,
        remoteId,
        run,
        studio,
        studioName,
        studioMonitored: async () =>
          (await whisparrEntity(instance, "studio", remoteId))?.monitored,
        whisparr,
      });
    } finally {
      await cleanup.unwind();
    }
  },
});

/** Turns the installed Renamer on or off, as its switch on the extensions page does. */
export async function switchRenamer(api, state) {
  const route = `${RENAMER_ROUTE}/${state === "enabled" ? "enable" : "disable"}`;
  const switched = await api.post(route);
  if (switched.status !== 200) {
    throw new Error(
      `switchRenamer: POST ${route} answered ${String(switched.status)}: ${String(switched.text).slice(0, 300)}`,
    );
  }
}

// A second extend, because a fixture can wrap the one it replaces only from a later one.
export const test = connectedTest.extend({
  isolatedCove: async ({ isolatedCove, renamer }, use) => {
    if (renamer !== null) {
      await isolatedCove.installExtension(RENAMER);
      await switchRenamer(isolatedCove.api, renamer);
    }
    await use(isolatedCove);
  },
});
