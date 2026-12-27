// One Cove installation per test, with one Whisparr instance connected to it, addressed by both the
// browser and the API client.
import { randomUUID } from "node:crypto";

import { createApiClient } from "@cove-extensions/e2e";
import { seedVideo } from "@cove-extensions/e2e/seed-media";
import { startWhisparr, WHISPARR_APP_USER } from "@cove-extensions/e2e/whisparr";

import {
  EXTENSION_ID as RENAMER_ID,
  RENAMER_EXTENSION,
} from "../../../Renamer/e2e/lib/renamer-fixtures.mjs";
import {
  configureMetadataServers,
  startProviderStub,
  STASHDB_STUB_SERVER,
  WHISPARR_METADATA_URL,
} from "./provider-stub.mjs";
import {
  CALLBACK_REGISTER_ROUTE,
  SETUP_CHECK_ROUTE,
  STASHDB_ENDPOINT,
  WHISPARR_ROOT,
} from "./contract.mjs";
import { sharedBetweenBothProducts } from "./tree-steps.mjs";
import { changeMediaManagement, changeNaming, whisparrEntity } from "./whisparr-instance.mjs";
import {
  connectWhisparr,
  seedCoveStudio,
  test as base,
  isolatedCoveFixture,
} from "./whisparr-sync-fixtures.mjs";

/**
 * The budget a spec taking these fixtures runs under. Configured per describe, because a budget
 * raised inside a test body does not cover the fixtures, which start the containers.
 */
export const SPEC_BUDGET_MS = 300_000;

/**
 * Collects a stop per resource and unwinds them newest first: the installation stops last and removes
 * the shared volume, and Docker removes no volume a container still mounts.
 */
export function cleanupStack() {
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
 * Registers one file with Cove inside a folder the instance also reaches, and puts it under the
 * studio. The extension hands the instance only files Cove holds, so a file merely placed on disk is
 * not offered.
 *
 * `destDir` is the instance's spelling, because it comes out of the instance's own catalogue. The
 * file is written and registered at Cove's spelling of that same directory.
 *
 * The instance reads and links as its own user, and Cove builds its tree on the same volume, so both
 * are given write access.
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
  const video = await seedVideo({
    container: isolatedCove.container,
    baseUrl: isolatedCove.baseUrl,
    token: isolatedCove.token,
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
 * Seeds one scene on the instance and one file for it in Cove. The scene comes first because the
 * instance attaches a file only to an entry it already holds.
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
      destDir: scene.path,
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
 * Where the instance's catalogue is rooted, and where the library's own volume is mounted in it.
 *
 * The volume is always mounted, because the extension sends nothing to an instance whose root folders
 * agree with no Cove library path. `instanceMount` mounts it at a path other than Cove's, so a path
 * that resolves without being re-rooted is told apart from one the extension re-rooted.
 */
function mediaFor({ ownedMedia, instanceMount }, isolatedCove) {
  const dataVolume = isolatedCove.sharedVolume;
  if (!ownedMedia && instanceMount === null) {
    return { rootFolder: WHISPARR_ROOT, dataVolume, dataMount: WHISPARR_ROOT };
  }
  const dataMount = instanceMount ?? isolatedCove.sharedPath;
  return { rootFolder: `${dataMount}/media`, dataVolume, dataMount };
}

/** Registers the import webhook with the connected instance. */
export async function registerWebhook(api, isolatedCove) {
  // The address is given because the default is derived from the request that registers, and
  // localhost inside the Whisparr container is Whisparr.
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
 * Registers the import webhook, then takes a fresh setup reading and refuses one that is not ready.
 * Cove refuses every request that changes Whisparr until the reading it holds is ready.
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

  // The path the instance mounts the library's own volume at, where it is not Cove's.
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

  // The `page` fixture opens `baseUrl`, and the shared `api` fixture is wired to the worker's own
  // Cove. Overriding one alone leaves the browser and the client on different installations.
  baseUrl: async ({ isolatedCove }, use) => {
    await use(isolatedCove.baseUrl);
  },

  // Both read through the handle as getters, for the reason createApiClient documents.
  api: async ({ isolatedCove }, use) => {
    await use(
      createApiClient(
        () => isolatedCove.baseUrl,
        () => isolatedCove.token,
      ),
    );
  },

  /**
   * The installation with one Whisparr instance connected to it, and one Cove studio that instance
   * can identify, held in its catalogue and not monitored. Unless `setupReady` is off, every setup
   * check passes before the test body runs.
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
      await configureMetadataServers(api, stashdbStub ? [STASHDB_STUB_SERVER] : []);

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
        await seedVideo({
          container: isolatedCove.container,
          baseUrl: isolatedCove.baseUrl,
          token: isolatedCove.token,
          destDir: isolatedCove.sharedPath,
          destName: `Cove E2E Setup Sample ${run}.mp4`,
        });
      }
      await sharedBetweenBothProducts(isolatedCove.container, isolatedCove.sharedPath);

      // Pinned rather than left to the image's defaults, because the setup check reads both. Set
      // before the connection, which can act on what it reads there.
      const namingAtConnect = await changeNaming(instance, {
        renameMovies: false,
        renameScenes: false,
        ...whisparrNaming,
      });
      // With no media info stored, Whisparr does not hold a short fixture file back as a sample.
      await changeMediaManagement(instance, {
        autoRenameFolders: false,
        copyUsingHardlinks: true,
        enableMediaInfo: false,
      });

      await connectWhisparr(api, whisparr);

      if (setupReady) await setUpForSync(api, isolatedCove);

      await use({
        api,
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
  const route = `/api/extensions/${RENAMER_ID}/${state === "enabled" ? "enable" : "disable"}`;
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
      await isolatedCove.installExtension(RENAMER_EXTENSION);
      const api = createApiClient(
        () => isolatedCove.baseUrl,
        () => isolatedCove.token,
      );
      await switchRenamer(api, renamer);
    }
    await use(isolatedCove);
  },
});
