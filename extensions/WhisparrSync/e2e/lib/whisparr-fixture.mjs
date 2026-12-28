// Starts a Whisparr container on the network of a running harness Cove.
import { randomUUID } from "node:crypto";

import { createApiClient } from "@cove-extensions/e2e";
import { pollUntil } from "@cove-extensions/e2e/poll";
import { GenericContainer, Wait } from "testcontainers";

import { WHISPARR_APP_USER, WHISPARR_IMAGE } from "./whisparr-images.mjs";
import { seedEntity, seedHistory, seedScenes } from "./whisparr-seed.mjs";

const WHISPARR_PORT = 6969;

// The instance answers `/api/v3` too, which the extension does not call.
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
 * The default mount of `dataVolume`. It is not Cove's path for that volume, so a path the instance
 * reports resolves only when the extension maps it onto a Cove library root.
 */
export const WHISPARR_DATA_MOUNT = "/data";

// Every harness in a slot shares one network, so a fixed name would answer for each Whisparr on it.
const newAlias = () => `whisparr-${randomUUID().slice(0, 8)}`;

/**
 * Starts one Whisparr container and returns a handle to it. `network` is the started Cove's own,
 * from `harness.container.getNetworkNames()[0]`.
 *
 * `rootFolder` is the library root the instance reports. The extension accepts a path under it only
 * when the file is present at a matching path in a Cove library root.
 *
 * `metadataUrl` is the address Whisparr reads scenes from, with `{route}` where the route goes.
 * Without it the instance refuses every add.
 *
 * @param {{network: string, metadataUrl?: string, rootFolder?: string, dataVolume?: string,
 *          dataMount?: string}} options
 */
export async function startWhisparr({
  network,
  metadataUrl,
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
     * The address for Cove to call. The published port in `baseUrl` is not reachable from inside
     * the network.
     */
    get internalBaseUrl() {
      return `http://${alias}:${WHISPARR_PORT}`;
    },
    container,
    apiKey: FIXTURE_API_KEY,
    api,
    /** What `seedHistory` last observed; undefined until it runs. */
    history: undefined,
    /** The library root as the instance spells it; undefined when none was declared. */
    rootFolder: undefined,

    /** Stores what the instance rendered for each event type in `history`. */
    async seedHistory(options = {}) {
      handle.history = await seedHistory({ container, api, ...options });
    },

    async seedEntity(options = {}) {
      return seedEntity({ container, api, rootFolderPath: handle.rootFolder, ...options });
    },

    async seedScenes(options = {}) {
      return seedScenes({ container, api, rootFolderPath: handle.rootFolder, ...options });
    },

    /**
     * Stops Whisparr and leaves its container, so its address answers nothing and `startApp` brings
     * it back at the same one.
     */
    async stopApp() {
      await supervise(container, "-wd -d");
    },

    /** Answers once Whisparr does. */
    async startApp() {
      await supervise(container, "-u");
      await pollUntil(
        () => api.get(STATUS_PATH).catch(() => null),
        (answered) => answered?.status === 200,
        { timeoutMs: STARTUP_TIMEOUT_MS, intervalMs: 500, label: "Whisparr to answer again" },
      );
    },

    /**
     * Call it before the harness's own `stop()`, which removes the volume this container can mount.
     */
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
  } catch (cause) {
    await handle.stop().catch(() => {});
    throw cause;
  }

  return handle;
}

/** Has the image's own supervisor start or stop the app. */
async function supervise(container, change) {
  const ran = await container.exec(
    ["sh", "-c", `s6-svc ${change} -T 30000 /run/service/service-whisparr`],
    { user: "root" },
  );
  if (ran.exitCode !== 0) {
    throw new Error(
      `whisparr fixture: s6-svc ${change} exited ${String(ran.exitCode)}: ${ran.output}`,
    );
  }
}

/**
 * Throws unless the instance reports the source as locked, because an unlocked one can still change
 * under a running spec.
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
 * Registers a directory that the app's user owns, because the instance refuses one the app cannot
 * write. Returns the path as the instance reports it.
 *
 * `accessible` is read from the listing, because the creation response can leave it false for a
 * successful creation.
 */
async function registerRootFolder(container, api, path) {
  await container.exec(["mkdir", "-p", path], { user: "root" });
  await container.exec(["chown", WHISPARR_APP_USER, path], { user: "root" });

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
