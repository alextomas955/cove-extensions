// Brings a Whisparr container up beside an already-running harness Cove, on that instance's own
// network. Nothing in the shared fixtures module imports this, so an extension with no Whisparr in it
// pays neither the image pull nor the boot.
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

// The instance takes one scene source for its whole life and locks it on the first write. Its movie
// source is required in the same write.
const SCENE_SOURCE = "stashDb";
const MOVIE_SOURCE = "tmdb";

// Read once at start. No route changes the metadata address in it.
const CONFIG_FILE = "/config/config5.xml";

// The public hosts Whisparr calls: its own services, its scene and movie sources, and its update check.
// Inside the container each name leads nowhere, so no test depends on one or sends it anything.
const PUBLIC_HOSTS = [
  "api.whisparr.com",
  "whisparr.servarr.com",
  "sentry.servarr.com",
  "stashdb.org",
  "api.themoviedb.org",
  "api.github.com",
];

// A shared runner cold-starts containers more slowly than a dev machine's Docker Desktop.
const STARTUP_TIMEOUT_MS = process.env.CI ? 240_000 : 180_000;

const STARTUP_LOG_LINES = 60;

/** Synthetic and committed on purpose: it authorises nothing outside a container started here. */
const FIXTURE_API_KEY = "0e2e0e2e0e2e0e2e0e2e0e2e0e2e0e2e";

/**
 * Where a `dataVolume` is mounted inside the Whisparr container, unless the caller names another
 * path. It differs from the Cove container's path for the same volume, so a path the instance reports
 * resolves only if the extension maps it onto a Cove library root.
 */
export const WHISPARR_DATA_MOUNT = "/data";

/**
 * The user the app runs as, for a caller handing it a directory to write into. An import into a
 * directory this user cannot write reports success and attaches nothing.
 */
export { APP_USER as WHISPARR_APP_USER } from "./whisparr-images.mjs";

// One name per instance. The alias is scoped to the network, but every harness in a slot shares that
// network, so a fixed name would answer for every instance on it.
const newAlias = () => `whisparr-${randomUUID().slice(0, 8)}`;

/**
 * Starts one Whisparr container on `network`, pre-seeded with the fixture key, and returns a handle
 * addressing it.
 *
 * `network` is one of the started Cove container's own networks, read off it with
 * `harness.container.getNetworkNames()[0]`.
 *
 * `seedHistory` asks for an instance that already has an import past. Against an empty instance, "it
 * imported nothing" and "it did nothing" are the same observation.
 *
 * `rootFolder` declares the library root the instance reports. A path under it is accepted only when
 * the file is really present at a matching path inside a Cove library root, so a caller also places
 * one with `seed-media.mjs`'s `placeVideoUnregistered`.
 *
 * `metadataUrl` is the address Whisparr reads scenes from in place of its own service, with `{route}`
 * where the route goes. Without it the instance refuses every add.
 *
 * @param {{network: string, metadataUrl?: string, seedHistory?: boolean|{count?: number},
 *          rootFolder?: string, dataVolume?: string, dataMount?: string}} options
 */
export async function startWhisparr({
  network,
  metadataUrl,
  seedHistory: history = false,
  rootFolder,
  dataVolume,
  dataMount = WHISPARR_DATA_MOUNT,
} = {}) {
  if (!network) {
    throw new Error(
      "startWhisparr: no network given; pass one of the started Cove container's own networks, e.g. harness.container.getNetworkNames()[0].",
    );
  }

  const alias = newAlias();
  const container = await startContainer({ network, alias, metadataUrl, dataVolume, dataMount });

  const api = createApiClient(
    () => `http://${container.getHost()}:${container.getMappedPort(WHISPARR_PORT)}`,
    undefined,
    { headers: { "X-Api-Key": FIXTURE_API_KEY } },
  );

  const handle = {
    get baseUrl() {
      return `http://${container.getHost()}:${container.getMappedPort(WHISPARR_PORT)}`;
    },
    /**
     * The address this instance answers on from inside the shared network. `baseUrl` is a
     * host-published ephemeral port that a Cove container has no route to, so anything a test asks
     * Cove to call has to use this one.
     */
    get internalBaseUrl() {
      return `http://${alias}:${WHISPARR_PORT}`;
    },
    /** The raw Testcontainers container, for helpers needing exec or copy directly. */
    container,
    alias,
    apiKey: FIXTURE_API_KEY,
    api,
    /** What `seedHistory` last observed on this instance; undefined until something seeds it. */
    history: undefined,
    /** The library root this instance reports, in its own words; undefined until one is declared. */
    rootFolder: undefined,

    /**
     * Gives the instance an import past, and records what it rendered for each event type it now
     * holds, also reachable afterwards as `handle.history`.
     */
    async seedHistory(options = {}) {
      handle.history = await seedHistory({ container, api, ...options });
      return handle.history;
    },

    /** {@link seedEntity} on this instance, under the root folder this start registered. */
    async seedEntity(options = {}) {
      return seedEntity({ container, api, rootFolderPath: handle.rootFolder, ...options });
    },

    /** {@link seedScenes} on this instance, under the root folder this start registered. */
    async seedScenes(options = {}) {
      return seedScenes({ container, api, rootFolderPath: handle.rootFolder, ...options });
    },

    async stop() {
      await container.stop();
    },
  };

  // Stopped on a failure, because the caller holds no handle to stop it with.
  try {
    await lockSceneSource(api);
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
 * Writes the instance's scene source and reads it back locked. A source the instance did not lock is
 * one a later add could still change under a running spec.
 */
async function lockSceneSource(api) {
  const written = await api.put(METADATA_SOURCE_PATH, {
    sceneMetadataSource: SCENE_SOURCE,
    movieMetadataSource: MOVIE_SOURCE,
  });
  if (!written.ok) {
    throw new Error(
      `startWhisparr: PUT ${METADATA_SOURCE_PATH} {"sceneMetadataSource": "${SCENE_SOURCE}"} answered ${written.status}: ${written.text}`,
    );
  }
  const read = await api.get(METADATA_SOURCE_PATH);
  if (read.json?.sceneMetadataSource !== SCENE_SOURCE || read.json?.locked !== true) {
    throw new Error(
      `startWhisparr: asked for the scene source "${SCENE_SOURCE}" and ${METADATA_SOURCE_PATH} then answered ${read.status}: ${read.text}`,
    );
  }
}

/**
 * Creates the directory, hands it to the app's user and registers it, returning the path the
 * instance itself reports back. Throws when the instance cannot reach it.
 *
 * Registration refuses a directory the app cannot write, and the refusal names the user rather than
 * the permission.
 *
 * `accessible` is read from the listing, because the creation response can leave it false for a
 * successful creation.
 */
async function registerRootFolder(container, api, path) {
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

async function startContainer({ network, alias, metadataUrl, dataVolume, dataMount }) {
  // Testcontainers removes a container whose wait strategy failed before start() rejects, so the log
  // is captured while the container still runs.
  const logChunks = [];

  let builder = new GenericContainer(WHISPARR_IMAGE)
    // The image reads the key from the environment and writes no key element to its config file.
    .withEnvironment({ WHISPARR__AUTH__APIKEY: FIXTURE_API_KEY })
    .withNetworkMode(network)
    .withNetworkAliases(alias)
    .withExtraHosts(PUBLIC_HOSTS.map((host) => ({ host, ipAddress: "127.0.0.1" })))
    .withExposedPorts(WHISPARR_PORT)
    .withLogConsumer((stream) => {
      stream.on("data", (chunk) => {
        logChunks.push(chunk.toString());
        if (logChunks.length > STARTUP_LOG_LINES) logChunks.shift();
      });
    })
    // The image declares no HEALTHCHECK. The status route also proves that the key was taken.
    .withWaitStrategy(
      Wait.forHttp(STATUS_PATH, WHISPARR_PORT)
        .withHeaders({ "X-Api-Key": FIXTURE_API_KEY })
        .forStatusCode(200),
    )
    .withStartupTimeout(STARTUP_TIMEOUT_MS);

  if (metadataUrl !== undefined) {
    builder = builder.withCopyContentToContainer([
      {
        content: `<Config><WhisparrMetadata>${metadataUrl}</WhisparrMetadata></Config>`,
        target: CONFIG_FILE,
        // The copy belongs to root, and Whisparr does not start with a file it cannot write.
        mode: 0o666,
      },
    ]);
  }

  if (dataVolume !== undefined) {
    // Docker reads a bind source that is not an absolute path as a volume name.
    builder = builder.withBindMounts([{ source: dataVolume, target: dataMount, mode: "rw" }]);
  }

  try {
    return await builder.start();
  } catch (cause) {
    throw new Error(
      [
        `startWhisparr: ${WHISPARR_IMAGE} did not answer ${STATUS_PATH} with the seeded key within ${STARTUP_TIMEOUT_MS}ms (${cause?.message ?? cause})`,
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
