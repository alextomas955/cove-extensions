// One Cove installation per test, with one Whisparr instance connected to it, addressed by both
// the browser and the API client.
//
// Why both overrides. The `page` fixture resolves its address through `baseUrl`, and the shared
// `api` fixture is wired to the worker-shared harness independently of it. Overriding one alone
// leaves the browser and the client on different Cove instances, and both answer, so a spec reads
// one database and asserts against another.
//
// WHY NOT THE `whisparr` FIXTURE. It destructures the worker harness, so naming it starts a second
// Cove pair beside the isolated one. This file calls startWhisparr directly instead.
import { randomUUID } from "node:crypto";

import { createApiClient } from "@cove-extensions/e2e";
import { seedVideo } from "@cove-extensions/e2e/seed-media";
import { startWhisparr, WHISPARR_APP_USER } from "@cove-extensions/e2e/whisparr";

import { configureProviderStub, startProviderStub, STASHDB_STUB_SERVER } from "./provider-stub.mjs";
import { renameOnImport, setHardLinks } from "./reflect-owned-steps.mjs";
import { SCENE_RELEASE_DATE } from "./seed-scene.mjs";
import {
  CALLBACK_REGISTER_ROUTE,
  SETUP_CHECK_ROUTE,
  STASHDB_ENDPOINT,
  WHISPARR_ROOT,
} from "./contract.mjs";
import { sharedBetweenBothProducts } from "./tree-steps.mjs";
import {
  connectWhisparr,
  seedCoveStudio,
  test as base,
  isolatedCoveFixture,
  whisparrEntity,
} from "./whisparr-sync-fixtures.mjs";

/**
 * The budget a spec taking these fixtures runs under.
 *
 * Configured per describe rather than inside a test body. A body runs after its fixtures are built,
 * so a budget raised there never covers the container stack, which is the slowest part of the setup
 * and the part that outruns the default on a loaded machine.
 *
 * Wide enough for the slowest spec and no wider. The slowest single test measured is about a
 * minute, on the two-worker runner as well as locally, and the longest wait any one spec is allowed
 * is four minutes. A budget far above that does not make a slow spec pass; it only decides how long
 * a wedged one sits before it reports. A locator naming an element that no longer exists never
 * resolves, and the run's whole job is what pays for the wait.
 */
export const SPEC_BUDGET_MS = 300_000;

/**
 * Collects a stop per resource and unwinds them newest first.
 *
 * Each stop is registered the moment its resource is up, rather than in one block after the last of
 * them. A start that fails partway otherwise strands everything before it until Ryuk reaps it, and
 * enough stranded containers in one run exhaust Docker's address pool with a failure that names
 * neither this fixture nor the one that broke.
 *
 * Newest first because a Whisparr instance holds an endpoint on the network its Cove created, and
 * the daemon refuses to remove a network that still has one attached.
 */
export function cleanupStack() {
  const registered = [];
  return {
    push(label, stop) {
      registered.push({ label, stop });
    },
    async unwind() {
      // Never throws. It runs in a `finally`, and a teardown error raised over a failing body would
      // replace the failure a reader needs with this one. The label is what says which resource is
      // still up.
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

/** One title for the pair the fixture seeds, so the Cove row and the instance row name one studio. */
const studioTitle = (run) => `Cove E2E Studio ${run}`;

/**
 * How many entities a seeded layout holds, and how many files each of them owns.
 *
 * More than one entity, because a layout is about several entities' files sharing one folder. More
 * than one file each, because an entity owning a single file cannot show that its folder in the
 * tree holds a name per file it owns.
 */
const LAYOUT_ENTITIES = 2;
const LAYOUT_FILES = 2;

/** One title for a layout's entity, so the Cove studio and the instance's own row name one thing. */
const layoutTitle = (run, index) => `Cove E2E Layout ${run} ${String(index)}`;

/** Where a layout's files sit, in the spelling of whichever container `root` is read from. */
const layoutFolderIn = (root, layout) =>
  layout.folder === null ? `${root}/media` : `${root}/media/${layout.folder}`;

/** What one seeded file is called: the layout's own name where it states one, else the caller's. */
function layoutFileName(layout, index, file, named) {
  if (layout.names === null) return named;

  const at = index * LAYOUT_FILES + file;
  if (at >= layout.names.length) {
    throw new Error(
      `connected: the layout states ${String(layout.names.length)} file name(s), and seeding ${String(LAYOUT_ENTITIES)} entities holding ${String(LAYOUT_FILES)} files each needs ${String(LAYOUT_ENTITIES * LAYOUT_FILES)}.`,
    );
  }
  return layout.names[at];
}

/**
 * Registers one file with Cove inside a folder the instance also reaches, and puts it under the
 * studio.
 *
 * Registered rather than merely placed on disk: a verb that hands the instance what the library owns
 * reads the folders of the video FILES an entity holds, so a file the host does not know about
 * leaves it with no folder to offer and it hands over nothing while reporting no failure.
 *
 * The chown is the instance's own: it reads and links as its user, and a file Cove placed arrives
 * owned by root. The chown alone leaves the volume root writable by the instance only, and Cove
 * builds its tree there, so both products are given write access after it.
 *
 * `destDir` is the INSTANCE's spelling, because it comes out of the instance's own catalogue. Where
 * the two containers mount the volume at different paths, the file has to be written and registered
 * at Cove's spelling of that same directory: Cove has no such path as the instance's own.
 */
async function ownFile({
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
    ...(identity === undefined ? {} : { remoteIds: [identity] }),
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
 * Brings the instance up and puts its catalogue in front of the extension.
 *
 * It starts the instance and seeds its catalogue, and hands back the identity Cove has to carry plus
 * the read that answers what the instance now holds. It never presses anything: the gesture under
 * test belongs to the spec, and evidence read off a route this product owns would hold against a
 * route that answered and wrote nothing.
 */
async function seedInstance({ network, run, cleanup, media }) {
  const whisparr = await startWhisparr({ network, ...media.start });
  cleanup.push("the Whisparr instance", () => whisparr.stop());

  const foreignId = `cove-e2e-studio-${run}`;
  await whisparr.seedEntity({
    kind: "studio",
    foreignId,
    title: studioTitle(run),
  });

  return {
    whisparr,
    remoteId: foreignId,
    monitored: async (instance) => (await whisparrEntity(instance, "studio", foreignId))?.monitored,

    // The catalogue entry the file has to land on. The instance attaches a file to an entry it
    // already holds, so with none for this scene it matches the file to nothing and reports a
    // clean pass having attached none.
    async ownMedia({ api, isolatedCove, instanceMount, studio }) {
      const sceneRemoteId = `cove-e2e-owned-scene-${run}`;
      const scene = await whisparr.seedEntity({
        kind: "scene",
        foreignId: sceneRemoteId,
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
          identity: { endpoint: STASHDB_ENDPOINT, remoteId: sceneRemoteId },
        });
      const video = await own(`Cove E2E Owned Scene ${run} 1080p WEBDL.mp4`);
      return {
        entryId: scene.id,
        folder: scene.path,
        registeredAs: sceneRemoteId,
        video,
        ownAnother: () => own(`Cove E2E Owned Scene ${run} again 720p WEBDL.mp4`),
      };
    },

    // One catalogue row per entity, one studio in Cove naming it, and its files where the
    // layout puts them. The instance registers the scene rather than the studio above it, so
    // the identity that decides which entity a file belongs to is the one carried on the file.
    async ownLayout({ api, isolatedCove, instanceMount, layout }) {
      const onInstance = instanceMount ?? isolatedCove.sharedPath;
      const folder = layoutFolderIn(isolatedCove.sharedPath, layout);
      await isolatedCove.container.exec(["mkdir", "-p", folder], { user: "root" });

      const entities = [];
      for (let index = 0; index < LAYOUT_ENTITIES; index += 1) {
        const sceneRemoteId = `cove-e2e-layout-scene-${run}-${String(index)}`;
        const scene = await whisparr.seedEntity({
          kind: "scene",
          foreignId: sceneRemoteId,
          title: layoutTitle(run, index),
          monitored: true,
        });
        const studio = await seedCoveStudio(api, {
          name: layoutTitle(run, index),
          remoteIds: [
            {
              endpoint: STASHDB_ENDPOINT,
              remoteId: `cove-e2e-layout-studio-${run}-${String(index)}`,
            },
          ],
        });

        const files = [];
        for (let file = 0; file < LAYOUT_FILES; file += 1) {
          const name = layoutFileName(
            layout,
            index,
            file,
            `${layoutTitle(run, index)} - ${SCENE_RELEASE_DATE} - Owned ${String(file)} 1080p WEBDL.mp4`,
          );
          const video = await ownFile({
            api,
            isolatedCove,
            instanceContainer: whisparr.container,
            instanceMount,
            studio,
            destDir: layoutFolderIn(onInstance, layout),
            destName: name,
            identity: { endpoint: STASHDB_ENDPOINT, remoteId: sceneRemoteId },
          });
          files.push({ name, video });
        }

        entities.push({
          entryId: scene.id,
          registeredAs: sceneRemoteId,
          studio,
          files,
        });
      }

      return { folder, entities };
    },
  };
}

/** The metadata services a spec can have stood in for, by the name each is registered under. */
const PROVIDER_STUBS = {
  stashdb: { start: startProviderStub, server: STASHDB_STUB_SERVER },
};

/**
 * Starts each named stub on the installation's network and registers all of them with Cove at once.
 *
 * One registration call for the whole set, because the element Cove holds is the whole list and a
 * second call naming one server takes the others away.
 */
async function standInForProviders(names, { api, isolatedCove, cleanup }) {
  const started = {};
  for (const name of names) {
    const declared = PROVIDER_STUBS[name];
    if (declared === undefined) {
      throw new Error(
        `connected: no provider stub is written for "${name}"; written stubs are ${Object.keys(PROVIDER_STUBS).join(", ")}.`,
      );
    }
    started[name] = await declared.start({
      networkName: isolatedCove.container.getNetworkNames()[0],
    });
    cleanup.push(`the ${name} provider stub`, () => started[name].stop());
  }

  await configureProviderStub(
    api,
    names.map((name) => PROVIDER_STUBS[name].server),
  );
  return started;
}

/**
 * Where the instance's catalogue is rooted, and where the library's own volume is mounted in it.
 *
 * Every arrangement mounts the volume, because Cove sends nothing to an instance whose root folders
 * no Cove library path agrees with. With no option named, the volume is the instance's catalogue
 * root itself.
 *
 * A spec driving a verb that hands the instance a file the library owns needs ONE filesystem
 * reachable at ONE path from both containers: an instance mounting Cove's volume anywhere else is
 * handed a path it cannot read, links nothing, and the run still completes reporting no failure.
 *
 * A spec measuring what the extension does with a path it SENDS or a path the instance REPORTED
 * needs the opposite: one filesystem reachable at two different paths, so a path that resolved by
 * accident is distinguishable from one the extension re-rooted. `instanceMount` is that second
 * path, and mounting the volume there roots the catalogue under it.
 *
 * A spec naming both is one measuring the product re-rooting a path it sends: the library owns the
 * file, and the instance reaches that same file somewhere else.
 */
function mediaFor({ ownedMedia, instanceMount, libraryLayout }, isolatedCove) {
  if (!ownedMedia && instanceMount === null && libraryLayout === null) {
    return {
      start: {
        rootFolder: WHISPARR_ROOT,
        dataVolume: isolatedCove.sharedVolume,
        dataMount: WHISPARR_ROOT,
      },
    };
  }

  const dataMount = instanceMount ?? isolatedCove.sharedPath;
  return {
    start: {
      rootFolder: `${dataMount}/media`,
      dataVolume: isolatedCove.sharedVolume,
      dataMount,
    },
  };
}

/**
 * Registers the import webhook, then takes a fresh setup reading and refuses one that is not ready.
 *
 * Fresh rather than the reading Cove holds, which can predate what the caller just arranged. Cove
 * refuses every request that changes Whisparr until the reading is ready, and the browser reads the
 * reading this leaves held.
 */
export async function setUpForSync(api, isolatedCove) {
  // The address is given because the default is derived from the request that registers, and
  // localhost inside the Whisparr container is Whisparr.
  const registered = await api.post(CALLBACK_REGISTER_ROUTE, {
    callbackAddress: isolatedCove.internalBaseUrl,
  });
  if (registered.json?.status !== "registered") {
    throw new Error(
      `setUpForSync: the import webhook did not register: ${String(registered.status)} ${String(registered.text).slice(0, 300)}`,
    );
  }

  const checked = await api.post(SETUP_CHECK_ROUTE, {});
  if (checked.json?.ready !== true) {
    const failing = (checked.json?.items ?? []).filter((item) => item.state !== "passed");
    throw new Error(
      `setUpForSync: the setup check answered ${String(checked.status)} and is not ready. The checks that did not pass: ${JSON.stringify(failing)}`,
    );
  }
}

export const test = base.extend({
  // Off by default: only a spec driving a verb over a file the library owns needs it seeded.
  ownedMedia: [false, { option: true }],

  // The path the instance mounts the library's own volume at, for a spec whose subject is the
  // re-rooting of a reported path. Null leaves the instance its own catalogue root and no volume.
  instanceMount: [null, { option: true }],

  // How the seeded library's own folders are arranged, for a spec whose subject is that the
  // arrangement no longer decides what can be linked. Null seeds no layout. LIBRARY_LAYOUTS in
  // tree-steps.mjs holds the arrangements and what each is for.
  libraryLayout: [null, { option: true }],

  // Empty by default: a spec that reads no catalogue pays for no stub. Named as a list because the
  // element Cove holds is the whole server list, so every wanted source is registered in one call.
  providers: [[], { option: true }],

  // Off for a spec that sends Whisparr nothing the setup check gates and needs a library holding
  // only what it seeded, or whose subject is a setup that does not pass yet, or that arranges the
  // roots itself: an instance mounting the volume at a path of its own agrees with no Cove library
  // path until the spec adds one. Such a spec calls setUpForSync once it has. Off, the fixture seeds
  // no sample file, registers no webhook and takes no setup reading.
  setupReady: [true, { option: true }],

  isolatedCove: isolatedCoveFixture(),

  baseUrl: async ({ isolatedCove }, use) => {
    await use(isolatedCove.baseUrl);
  },

  // Both read through the handle as getters, for the reason createApiClient documents: a restart
  // re-mints the token and can republish the container on a different host port.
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
   *
   * Separate from `isolatedCove` so a spec needing only the installation names that one and pays for
   * no instance: Playwright builds fixtures lazily, by name.
   */
  connected: async (
    { isolatedCove, api, ownedMedia, instanceMount, libraryLayout, providers, setupReady },
    use,
  ) => {
    const cleanup = cleanupStack();
    try {
      const run = randomUUID().slice(0, 8);
      // Before the connection, so the extension's first read already resolves the source.
      const provider = await standInForProviders(providers, { api, isolatedCove, cleanup });
      const seeded = await seedInstance({
        network: isolatedCove.container.getNetworkNames()[0],
        run,
        cleanup,
        media: mediaFor({ ownedMedia, instanceMount, libraryLayout }, isolatedCove),
      });
      const instance = seeded.whisparr.api;

      const studioName = studioTitle(run);
      const studio = await seedCoveStudio(api, {
        name: studioName,
        remoteIds: [{ endpoint: STASHDB_ENDPOINT, remoteId: seeded.remoteId }],
      });

      // Before the connection, so the extension's first read of the library already sees it.
      // `registeredAs` is the identifier of the scene the instance registers for that file, which a
      // spec addressing what the product built for that entity names it by.
      const owned = ownedMedia
        ? await seeded.ownMedia({ api, isolatedCove, instanceMount, studio })
        : null;

      // Its own entities and its own studios, seeded beside the pair above rather than out of it:
      // a layout is about several entities' files sharing one folder, and the pair is one entity.
      const layout =
        libraryLayout === null
          ? null
          : await seeded.ownLayout({
              api,
              isolatedCove,
              instanceMount,
              layout: libraryLayout,
            });

      // The root folder check needs a library file the instance can find under its root, and
      // neither of the two above seeded one. Outside every studio, so no entity owns it.
      if (setupReady && owned === null && layout === null && instanceMount === null) {
        await seedVideo({
          container: isolatedCove.container,
          baseUrl: isolatedCove.baseUrl,
          token: isolatedCove.token,
          destDir: isolatedCove.sharedPath,
          destName: `Cove E2E Setup Sample ${run}.mp4`,
        });
      }
      await sharedBetweenBothProducts(isolatedCove.container, isolatedCove.sharedPath);

      await connectWhisparr(api, seeded.whisparr);

      // Pinned rather than left to the image's defaults, because the setup check reads both.
      await renameOnImport(instance, false);
      await setHardLinks(instance, true);

      if (setupReady) await setUpForSync(api, isolatedCove);

      await use({
        api,
        instance,
        layout,
        owned,
        provider,
        remoteId: seeded.remoteId,
        run,
        studio,
        studioName,
        studioMonitored: () => seeded.monitored(instance),
        whisparr: seeded.whisparr,
      });
    } finally {
      await cleanup.unwind();
    }
  },
});

export {
  connectWhisparr,
  expect,
  searching,
  seedCovePerformer,
  seedCoveStudio,
  seedCoveVideo,
  whisparrAcquisitionSurface,
  whisparrActivity,
  whisparrEntity,
} from "./whisparr-sync-fixtures.mjs";
