// A Torznab indexer that answers from its own bytes, so a grab completes with no peer, no tracker and
// no DHT.
//
// It answers a search with one release whose enclosure is a torrent carrying an HTTP webseed
// (`url-list`, BEP-19) on this same container, so the download client fetches the bytes over HTTP.
//
// Whisparr drops or refuses the release unless:
//   - `pubDate` is a valid RFC-822 date whose day of the week matches;
//   - the release carries a category the caps answer maps, and not a bare subcategory;
//   - the title has the shape "Site - Date - Title", which is how a scene release is parsed.
import { join } from "node:path";

import { startNodeStub } from "@cove-extensions/e2e/stub-container";

const ALIAS = "fake-indexer";
const PORT = 9898;
const MEDIA_IN_CONTAINER = "/fixture/media.mp4";
const SERVER_SOURCE = join(import.meta.dirname, "fake-indexer-server.mjs");

/** The site a scene needs for a release of this indexer's to match it. */
export const SCENE_SITE = "Tushy Raw";

// A release carries the date its query asks for, and this one where the query names none.
const UNDATED_RELEASE_DATE = "2025-01-01";

/**
 * The file served over the webseed. It carries an audio track and runs long enough to pass sample
 * detection, or Whisparr holds the import. fixtures/media/README.md has the command that made it.
 */
const FIXTURE_MEDIA = join(import.meta.dirname, "../fixtures/media/acquire-media.mp4");

/** Starts the Torznab stub on `networkName`. */
export async function startFakeIndexer({ networkName }) {
  const container = await startNodeStub({
    network: networkName,
    aliases: [ALIAS],
    server: SERVER_SOURCE,
    files: [{ source: FIXTURE_MEDIA, target: MEDIA_IN_CONTAINER }],
    args: [MEDIA_IN_CONTAINER, SCENE_SITE, UNDATED_RELEASE_DATE, ALIAS],
    port: PORT,
  });

  return {
    urlFromWhisparr: `http://${ALIAS}:${PORT}`,
    urlFromHost: `http://${container.getHost()}:${container.getMappedPort(PORT)}`,
    apiPath: "/api",
    stop: () => container.stop(),
  };
}
