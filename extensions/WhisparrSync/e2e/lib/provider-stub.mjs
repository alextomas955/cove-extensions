// A stand-in for the metadata service, which no runner holds a key for. It answers the size of a
// studio's catalogue and one scene lookup, both from a page a real instance of the service answered.
// It also answers the scene that Whisparr looks up when it adds one.
//
// The extension reads whichever of Cove's metadata servers shares a registrable domain with the
// identity an entity carries, so a container answering to the service's own name is that server.
import { GenericContainer, Wait } from "testcontainers";
import { join } from "node:path";

const IMAGE = process.env.PROVIDER_STUB_IMAGE ?? "node:22-alpine";

/** The name the service answers to, which this container also takes on the network. */
const STASHDB_HOST = "stashdb.org";
const PORT = 80;

// A name of its own, because a harness Whisparr cannot reach the service's name.
const WHISPARR_METADATA_HOST = "whisparr-metadata";

const SERVER_SOURCE = join(import.meta.dirname, "provider-stub-server.mjs");
const CAPTURED_PAGE = join(
  import.meta.dirname,
  "..",
  "fixtures",
  "stashdb-2026-09-scene-page.json",
);

/** Cove's metadata-server entry naming this stub. The extension refuses a server carrying no key. */
export const STASHDB_STUB_SERVER = {
  endpoint: `http://${STASHDB_HOST}/graphql`,
  apiKey: "stub-key-not-a-credential",
  name: "stashdb",
  maxRequestsPerMinute: 6000,
};

/** The address a Whisparr on the stub's network reads its scenes from. */
export const WHISPARR_METADATA_URL = `http://${WHISPARR_METADATA_HOST}/whisparr/{route}`;

/** Starts the stub on `networkName`, under the service's own name and the one Whisparr reads. */
export async function startProviderStub({ networkName }) {
  const container = await new GenericContainer(IMAGE)
    .withNetworkMode(networkName)
    .withNetworkAliases(STASHDB_HOST, WHISPARR_METADATA_HOST)
    .withCopyFilesToContainer([
      { source: SERVER_SOURCE, target: "/stub/server.mjs" },
      { source: CAPTURED_PAGE, target: "/stub/page.json" },
    ])
    .withCommand(["node", "/stub/server.mjs", String(PORT)])
    .withWaitStrategy(Wait.forLogMessage(/provider-stub serving/))
    .withStartupTimeout(60_000)
    .start();

  return { stop: () => container.stop() };
}

/** A scene identifier the stub tells Whisparr it does not know. Every other one it answers. */
export const unknownSceneId = (run) => `cove-e2e-unknown-${run}`;

/** Points the running Cove at `servers`, replacing whatever metadata servers it declares. */
export async function configureMetadataServers(api, servers) {
  const read = await api.get("/api/system/config");
  if (read.status >= 300) {
    throw new Error(`configureMetadataServers: GET /api/system/config answered ${read.status}`);
  }

  const config = read.json;
  config.scraping.metadataServers = servers;

  const saved = await api.put("/api/system/config", config);
  if (saved.status >= 300) {
    throw new Error(
      `configureMetadataServers: PUT /api/system/config answered ${saved.status}: ${String(saved.text).slice(0, 300)}`,
    );
  }
}
