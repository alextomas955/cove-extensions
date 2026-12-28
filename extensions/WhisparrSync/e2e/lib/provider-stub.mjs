// A stand-in for the metadata service, which no runner holds a key for. It answers the size of a
// studio's catalogue and one scene lookup from a captured page, the file fingerprints of a scene, the
// scene that Whisparr looks up when it adds one, and the scenes of a performer to both Cove and
// Whisparr.
//
// The extension reads whichever of Cove's metadata servers shares a registrable domain with the
// identity an entity carries, so the container answers to the service's own name.
import { join } from "node:path";

import { startNodeStub } from "@cove-extensions/e2e/stub-container";

const STASHDB_HOST = "stashdb.org";
const PORT = 80;

// A name of its own, because whisparr-fixture.mjs makes the service's name unreachable in Whisparr.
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

export async function startProviderStub({ networkName }) {
  return await startNodeStub({
    network: networkName,
    aliases: [STASHDB_HOST, WHISPARR_METADATA_HOST],
    server: SERVER_SOURCE,
    files: [{ source: CAPTURED_PAGE, target: "/stub/page.json" }],
    port: PORT,
  });
}

/** A scene identifier the stub tells Whisparr it does not know. Every other one it answers. */
export const unknownSceneId = (run) => `cove-e2e-unknown-${run}`;

/** A scene identifier the stub answers with the file fingerprint `oshash`. Every other one has none. */
export const sceneIdWithFile = (oshash) => `cove-e2e-file-${oshash}`;

/** A performer identifier the stub answers with two scenes, and with a third after {@link newSceneIsOut}. */
export const castPerformerId = (run) => `cove-e2e-cast-${run}`;

/** The same, and Whisparr is not told of the second scene. */
export const partlyListedPerformerId = (run) => castPerformerId(`partly-${run}`);

export const olderScenesOf = (performerId) => [`${performerId}-older-1`, `${performerId}-older-2`];

export const newSceneOf = (performerId) => `${performerId}-new`;

/** Asked from inside Whisparr's container, because the stub publishes no port. */
export async function newSceneIsOut(whisparr, performerId) {
  const asked = await whisparr.container.exec([
    "wget",
    "-qO-",
    `http://${WHISPARR_METADATA_HOST}/new-scene-of/${performerId}`,
  ]);
  if (asked.exitCode !== 0) {
    throw new Error(`newSceneIsOut: the stub did not answer: ${asked.output}`);
  }
}

/** A scene identifier the stub answers to Whisparr as a 2020 scene of the studio `studioId`. */
export const sceneIdOf = (studioId) => `cove-e2e-of-${studioId}`;
