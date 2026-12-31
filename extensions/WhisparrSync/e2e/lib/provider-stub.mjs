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
const THEPORNDB_HOST = "theporndb.net";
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

/** The same stub as a second metadata server, which answers with the same scenes. */
export const THEPORNDB_STUB_SERVER = {
  ...STASHDB_STUB_SERVER,
  endpoint: `http://${THEPORNDB_HOST}/graphql`,
  name: "theporndb",
};

/** The address a Whisparr on the stub's network reads its scenes from. */
export const WHISPARR_METADATA_URL = `http://${WHISPARR_METADATA_HOST}/whisparr/{route}`;

export async function startProviderStub({ networkName }) {
  return await startNodeStub({
    network: networkName,
    aliases: [STASHDB_HOST, THEPORNDB_HOST, WHISPARR_METADATA_HOST],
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

/** The same, of a studio. */
export const studioWithScenesId = (run) => `cove-e2e-site-${run}`;

export const olderScenesOf = (entityId) => [`${entityId}-older-1`, `${entityId}-older-2`];

/** Its release date is after every date a spec monitors from. */
export const newSceneOf = (entityId) => `${entityId}-new`;

/** Asked from inside Whisparr's container, because the fixture gives a spec no handle to the stub. */
async function tellStub(whisparr, path) {
  const asked = await whisparr.container.exec([
    "wget",
    "-qO-",
    `http://${WHISPARR_METADATA_HOST}/${path}`,
  ]);
  if (asked.exitCode !== 0) {
    throw new Error(`the stub did not answer ${path}: ${asked.output}`);
  }
}

export const newSceneIsOut = (whisparr, entityId) => tellStub(whisparr, `new-scene-of/${entityId}`);

/** A scene identifier the stub answers with this title, to Cove alone. */
export const titledSceneId = (title) => `cove-e2e-titled-${title.replaceAll(" ", "-")}`;

/** From here on, the stub says that any file is the file of this scene, which is `seconds` long. */
export const everyFileIsOf = (whisparr, sceneId, seconds) =>
  tellStub(whisparr, `every-file-is-of/${sceneId}/${String(seconds)}`);

/**
 * A scene identifier the stub answers to Whisparr as a 2020 scene of the studio `studioId`. It has a
 * performer where the studio is one of {@link studioWithScenesId}, and is then answered late.
 */
export const sceneIdOf = (studioId) => `cove-e2e-of-${studioId}`;
