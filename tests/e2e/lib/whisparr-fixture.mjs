// Brings a Whisparr container up beside an already-running harness Cove, on that instance's own
// network, answering an API key this module minted. Opt-in: the shared compose file is untouched, so
// a suite that never calls this pays neither the image pull nor the boot.
//
// Opt-in reaches as far as the module graph. Nothing in the shared fixtures module imports this one,
// so an extension with no Whisparr in it does not load this file, Testcontainers' Whisparr wiring or
// the catalogue seeders beneath it. An extension that wants the fixture spreads
// `whisparrFixtures()` into its own `test.extend`.
//
// Built on Testcontainers like the harness itself, so its Ryuk sidecar reaps whatever this starts
// even when the test process is killed rather than exiting.
import { randomUUID } from "node:crypto";

import { GenericContainer, Wait } from "testcontainers";
import { createApiClient } from "./apiClient.mjs";
import { APP_USER, WHISPARR_IMAGE } from "./whisparr-images.mjs";
import { seedEntity, seedHistory, seedScenes } from "./whisparr-seed.mjs";

const WHISPARR_PORT = 6969;

// The instance still answers the older `/api/v3` prefix as well. Every read here names `/api/v5`,
// so a harness read can never be answered by a surface the extension does not call.
const STATUS_PATH = "/api/v5/system/status";
const ROOT_FOLDER_PATH = "/api/v5/rootfolder";
const METADATA_SOURCE_PATH = "/api/v5/config/metadatasource";

/**
 * The scene source a started instance is locked to unless the caller names another.
 *
 * The instance takes one scene source for its whole life and locks it on the first write, so the
 * fixture writes it before anything is seeded rather than inheriting whatever the build defaults to.
 * Its movie source is required in the same write and is not what this suite measures.
 */
const DEFAULT_SCENE_SOURCE = "stashDb";
const MOVIE_SOURCE = "tmdb";

// A shared runner cold-starts containers more slowly than a dev machine's Docker Desktop, so the CI
// budget is the wider one rather than local timing tuned tight.
const DEFAULT_STARTUP_TIMEOUT_MS = process.env.CI ? 240_000 : 180_000;

const STARTUP_LOG_LINES = 60;

/**
 * The key every container this module starts answers to.
 *
 * Synthetic and committed on purpose: it authorises nothing outside a container started here, and a
 * reader must not be able to mistake it for a credential lifted from a real install.
 */
const FIXTURE_API_KEY = "0e2e0e2e0e2e0e2e0e2e0e2e0e2e0e2e";

/**
 * Where a `dataVolume` is mounted inside the Whisparr container.
 *
 * Its own path rather than the Cove container's, because the two mount the same volume and each
 * reads it under the convention of the product running there. What crosses between them is the
 * volume, not the path, and the extension already maps a reported Whisparr path onto a Cove library
 * root - which is the mapping these specs exist to exercise.
 */
export const WHISPARR_DATA_MOUNT = "/data";

/**
 * The user the app runs as, for a caller handing it a directory to write into.
 *
 * Re-exported rather than restated. A spec that guesses this and guesses wrong gets an import that
 * reports success and attaches nothing, because the move fails after the decision to make it.
 */
export { APP_USER as WHISPARR_APP_USER } from "./whisparr-images.mjs";

// One name per instance. The alias is scoped to the network, but every harness shares that network,
// so a fixed name would answer for every instance on it at once and Cove would dial whichever the
// daemon picked rather than the one its own test started.
const newAlias = () => `whisparr-${randomUUID().slice(0, 8)}`;

/**
 * Starts one Whisparr container on `network`, pre-seeded with `apiKey`, and returns a handle
 * addressing it.
 *
 * `network` is one of the started Cove container's own networks - read off it
 * (`harness.container.getNetworkNames()[0]`) rather than named, which is what keeps this independent
 * of which Cove image the run booted.
 *
 * CALLER CONTRACT: this handle's `stop()` must run BEFORE the harness's own. A compose down removes
 * the project network, and the daemon refuses to remove a network that still has an attached
 * endpoint, so a container left running here turns teardown into an error naming neither this module
 * nor the cause.
 *
 * `seedHistory` asks for an instance that already has an import past, which is what makes a claim
 * about a FIRST synchronisation pass falsifiable - against an empty instance, "it imported nothing"
 * and "it did nothing" are the same observation.
 *
 * `rootFolder` declares the library root the instance reports, and a consumer reads that list back
 * off the instance rather than off a delivery: an import event names no root folder at all.
 *
 * Resolving what an instance reports to what Cove holds is NOT a question about strings alone. A
 * candidate path is accepted only when the file is really present there, so every variant this
 * option expresses needs a real file inside a Cove library root - placed with `seed-media.mjs`'s
 * `placeVideoUnregistered`, which needs no shared filesystem because it copies into Cove's own
 * container. What the root spellings decide is which candidates get formed; what is on disk decides
 * which of them is imported:
 *
 * - the same file under two names - the instance reports a root Cove does not have, and the file
 *   sits at the matching tail under a root Cove does. One candidate is present, and it imports.
 * - a file at no Cove root - nothing is present at any candidate, and the delivery is refused as
 *   not found.
 * - a file under two Cove roots - the same tail is present under each, and the delivery is refused
 *   as ambiguous. `addCoveLibraryRoot` in seed-media.mjs declares the second root that needs.
 *
 * @param {{network: string, apiKey?: string, startupTimeoutMs?: number,
 *          seedHistory?: boolean|{count?: number}, rootFolder?: string, dataVolume?: string,
 *          dataMount?: string, sceneSource?: string}} options
 */
export async function startWhisparr({
  network,
  apiKey = FIXTURE_API_KEY,
  startupTimeoutMs = DEFAULT_STARTUP_TIMEOUT_MS,
  seedHistory: history = false,
  rootFolder,
  dataVolume,
  dataMount = WHISPARR_DATA_MOUNT,
  sceneSource = DEFAULT_SCENE_SOURCE,
} = {}) {
  if (!network) {
    throw new Error(
      "startWhisparr: no network given; pass one of the started Cove container's own networks, e.g. harness.container.getNetworkNames()[0].",
    );
  }

  const alias = newAlias();
  const container = await startContainer({
    network,
    alias,
    apiKey,
    startupTimeoutMs,
    dataVolume,
    dataMount,
  });

  // A JSON client presenting the seeded key on every request. Its base URL is re-read per call
  // rather than captured, matching the shared client's own contract.
  const api = createApiClient(
    () => `http://${container.getHost()}:${container.getMappedPort(WHISPARR_PORT)}`,
    undefined,
    { headers: { "X-Api-Key": apiKey } },
  );

  const handle = {
    get baseUrl() {
      return `http://${container.getHost()}:${container.getMappedPort(WHISPARR_PORT)}`;
    },
    /**
     * The address this instance answers on from INSIDE the shared network, which is the only one Cove
     * itself can reach: `baseUrl` above is a host-published ephemeral port, and a Cove container has
     * no route to it. Anything a test asks Cove to call has to use this one.
     */
    get internalBaseUrl() {
      return `http://${alias}:${WHISPARR_PORT}`;
    },
    /** The raw Testcontainers StartedGenericContainer, for helpers needing exec/copy directly. */
    container,
    alias,
    apiKey,
    api,
    /** What `seedHistory` last observed on this instance; undefined until something seeds it. */
    history: undefined,
    /** The library root this instance REPORTS, in its own words; undefined until one is declared. */
    rootFolder: undefined,

    /**
     * Gives the instance an import past, and records what it rendered for each event type it now
     * holds - also reachable afterwards as `handle.history`.
     */
    async seedHistory(options = {}) {
      handle.history = await seedHistory({ container, api, ...options });
      return handle.history;
    },

    /**
     * Puts one catalogue entity on the instance, and answers with it as the instance projects it.
     *
     * The root folder defaults to the one this start registered, because the seed's column is NOT
     * NULL and a root the instance never accepted is not a value it will project an entity under.
     */
    async seedEntity(options = {}) {
      return seedEntity({ container, api, rootFolderPath: handle.rootFolder, ...options });
    },

    /** The same as {@link seedEntity} for scenes, writing a whole catalogue in one run. */
    async seedScenes(options = {}) {
      return seedScenes({ container, api, rootFolderPath: handle.rootFolder, ...options });
    },

    async stop() {
      await container.stop();
    },
  };

  // Anything that fails from here on leaves the started container holding an endpoint on the
  // harness's network, and the compose teardown that follows cannot remove a network while one is
  // attached.
  try {
    await lockSceneSource(api, sceneSource);
    if (rootFolder) {
      handle.rootFolder = await registerRootFolder(container, api, rootFolder);
    }
    if (history) {
      await handle.seedHistory(history === true ? {} : history);
    }
  } catch (cause) {
    await handle.stop().catch(() => {});
    throw cause;
  }

  return handle;
}

/**
 * Writes the instance's scene source and reads it back locked.
 *
 * The write is what locks it, and a source the instance did not lock is one a later add could still
 * change under a running spec.
 */
async function lockSceneSource(api, sceneSource) {
  const written = await api.put(METADATA_SOURCE_PATH, {
    sceneMetadataSource: sceneSource,
    movieMetadataSource: MOVIE_SOURCE,
  });
  if (!written.ok) {
    throw new Error(
      `startWhisparr: PUT ${METADATA_SOURCE_PATH} {"sceneMetadataSource": "${sceneSource}"} answered ${written.status}: ${written.text}`,
    );
  }
  const read = await api.get(METADATA_SOURCE_PATH);
  if (read.json?.sceneMetadataSource !== sceneSource || read.json?.locked !== true) {
    throw new Error(
      `startWhisparr: asked for the scene source "${sceneSource}" and ${METADATA_SOURCE_PATH} then answered ${read.status}: ${read.text}`,
    );
  }
}

/**
 * Creates the directory, hands it to the app's user and registers it, returning the path the
 * instance itself reports back.
 *
 * The chown is not tidiness: registration REFUSES a directory the app cannot write, and the refusal
 * names the user rather than the permission, so a fixture that skipped it would fail here with an
 * error about an account nobody chose.
 *
 * `accessible` is read from the LISTING and never from the creation response, which can leave that
 * field false for a successful creation.
 *
 * Exported for a caller that needs MORE than the one root a start declares. An inaccessible root
 * invalidates whatever is measured against it, so this throws rather than returning one, and a
 * caller registering its own roots gets that guarantee instead of restating the chown and the
 * read-back for itself.
 */
export async function registerRootFolder(container, api, path) {
  await container.exec(["mkdir", "-p", path], { user: "root" });
  await container.exec(["chown", APP_USER, path], { user: "root" });

  const created = await api.post(ROOT_FOLDER_PATH, { path });
  if (!created.ok) {
    throw new Error(
      `startWhisparr: POST ${ROOT_FOLDER_PATH} {"path": "${path}"} answered ${created.status}: ${created.text}`,
    );
  }

  const listed = await api.get(ROOT_FOLDER_PATH);
  const registered = listed.json?.find?.((root) => root.path === path);
  if (registered?.accessible !== true) {
    throw new Error(
      `startWhisparr: the instance registered the root folder "${path}" and then reported it as ${JSON.stringify(registered ?? null)} on ${ROOT_FOLDER_PATH}.`,
    );
  }
  return registered.path;
}

/**
 * The declared library roots that contain `path`, as the roots' own strings.
 *
 * Every match is returned rather than the first, because nested roots are a real configuration and
 * which of them owns a path is a question this function must not silently decide for its caller.
 *
 * Containment is judged on whole segments, so a root is not taken to contain a sibling directory
 * whose name merely starts with its own.
 *
 * @param {string} path
 * @param {string[]} roots
 * @returns {string[]}
 */
export function libraryRootsContaining(path, roots) {
  return roots.filter((root) => {
    // Trimmed by slicing rather than by `/\/+$/`, whose backtracking is quadratic in a run of
    // trailing slashes.
    let trimmed = root;
    while (trimmed.endsWith("/")) {
      trimmed = trimmed.slice(0, -1);
    }
    return path === trimmed || path.startsWith(`${trimmed}/`);
  });
}

async function startContainer({ network, alias, apiKey, startupTimeoutMs, dataVolume, dataMount }) {
  // Testcontainers stops and REMOVES a container whose wait strategy failed before start() rejects,
  // so the log has to be captured while the container still runs. This is the whole diagnostic in
  // the case that matters: a container can stay up with its app dead and answer nothing, and a bare
  // wait timeout then names the wrong cause entirely.
  const logChunks = [];

  let builder = new GenericContainer(WHISPARR_IMAGE)
    // The image reads the key from the environment and writes no key element to its config file.
    .withEnvironment({ WHISPARR__AUTH__APIKEY: apiKey })
    .withNetworkMode(network)
    // An alias is scoped to the network; a container NAME is daemon-global and would collide the
    // moment two harnesses run at once.
    .withNetworkAliases(alias)
    // The container port only, so Testcontainers publishes it on an ephemeral host port of its own
    // choosing. A fixed one would compete with whatever else this machine is already serving.
    .withExposedPorts(WHISPARR_PORT)
    .withLogConsumer((stream) => {
      stream.on("data", (chunk) => {
        logChunks.push(chunk.toString());
        if (logChunks.length > STARTUP_LOG_LINES) logChunks.shift();
      });
    })
    // The image declares no HEALTHCHECK, so the health-check strategy the harness waits on for Cove
    // is unavailable here. HTTP against the app's own status route is the stronger gate anyway: it
    // proves the key seed, which a startup log line would not.
    .withWaitStrategy(
      Wait.forHttp(STATUS_PATH, WHISPARR_PORT)
        .withHeaders({ "X-Api-Key": apiKey })
        .forStatusCode(200),
    )
    .withStartupTimeout(startupTimeoutMs);

  if (dataVolume !== undefined) {
    // Docker reads a bind source that is not an absolute path as a volume name, which is how a
    // container joins a volume another one already holds. The path is this product's own root folder
    // convention, and the Cove container mounts the same volume at a path of its own.
    builder = builder.withBindMounts([{ source: dataVolume, target: dataMount, mode: "rw" }]);
  }

  try {
    return await builder.start();
  } catch (cause) {
    throw new Error(
      [
        `startWhisparr: ${WHISPARR_IMAGE} did not answer ${STATUS_PATH} with the seeded key within ${startupTimeoutMs}ms (${cause?.message ?? cause})`,
        "--- whisparr container log (tail) ---",
        tailOf(logChunks),
      ].join("\n"),
      { cause },
    );
  }
}

function tailOf(logChunks) {
  const text = logChunks.join("");
  return text
    ? text.split("\n").slice(-STARTUP_LOG_LINES).join("\n")
    : "<container produced no log output>";
}

/**
 * The `whisparr` fixture and the option that decides whether it starts, for an extension that wants
 * them on its own `test`.
 *
 * Spread into `test.extend({ ... })`. Returned by a call rather than exported as an object, so two
 * extensions extending their own test objects cannot share one mutable definition.
 *
 * `withWhisparr` is false by default and the fixture then starts nothing, so a spec in a suite that
 * takes these fixtures still pays neither the image pull nor the boot until it asks for one.
 *
 * PER TEST, never per worker: two specs sharing one instance would share its notification list, and
 * whether registering the same callback twice leaves one entry is asserted on that list.
 *
 * The stop is in a `finally` and the fixture is test-scoped, so it runs before the worker's harness
 * goes away. The daemon refuses to remove a network a container still holds an endpoint on, which is
 * the ordering this file documents above.
 */
export function whisparrFixtures() {
  return {
    withWhisparr: [false, { option: true }],

    whisparr: [
      async ({ harness, withWhisparr }, use) => {
        if (!withWhisparr) {
          await use(undefined);
          return;
        }
        const instance = await startWhisparr({ network: harness.container.getNetworkNames()[0] });
        try {
          await use(instance);
        } finally {
          await instance.stop();
        }
      },
      { scope: "test" },
    ],
  };
}
