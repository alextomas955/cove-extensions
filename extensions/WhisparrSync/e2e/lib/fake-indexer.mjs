// A Torznab indexer that needs no peer, tracker or DHT. It answers a search with one release, or with
// the ones a spec names. Each torrent carries an HTTP webseed (`url-list`) on this same container.
//
// Whisparr drops or refuses the release unless:
// - `pubDate` is a valid RFC-822 date whose day of the week matches;
// - the release carries a category the caps answer maps, and not a bare subcategory;
// - the title has the shape "Site - Date - Title".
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
 * The file the webseed serves. Whisparr holds the import of a file that has no audio track or is
 * short enough to read as a sample. fixtures/media/README.md has the command that made it.
 */
const FIXTURE_MEDIA = join(import.meta.dirname, "../fixtures/media/acquire-media.mp4");

/** @param torrentName the name of each torrent and its file, in place of the release's title */
export async function startFakeIndexer({ networkName, torrentName = "" }) {
  const container = await startNodeStub({
    network: networkName,
    aliases: [ALIAS],
    server: SERVER_SOURCE,
    files: [{ source: FIXTURE_MEDIA, target: MEDIA_IN_CONTAINER }],
    args: [MEDIA_IN_CONTAINER, SCENE_SITE, UNDATED_RELEASE_DATE, ALIAS, torrentName],
    port: PORT,
  });

  const urlFromHost = `http://${container.getHost()}:${container.getMappedPort(PORT)}`;
  return {
    urlFromWhisparr: `http://${ALIAS}:${PORT}`,
    urlFromHost,
    apiPath: "/api",
    /** A torrent grabbed while this is off stays unfinished. */
    async servesContent(on) {
      const told = await fetch(`${urlFromHost}/serves-content?on=${String(on)}`);
      if (!told.ok)
        throw new Error(`fake indexer: /serves-content answered ${String(told.status)}`);
    },
    /** Every release from now on is another one than before, for the same scene. */
    async release(edition) {
      const told = await fetch(`${urlFromHost}/edition?name=${edition}`);
      if (!told.ok) throw new Error(`fake indexer: /edition answered ${String(told.status)}`);
    },
    /** Every search from now on is answered with releases of these names, whatever it asks for. */
    async offers(titles) {
      const query = new URLSearchParams(titles.map((title) => ["title", title]));
      const told = await fetch(`${urlFromHost}/offers?${query.toString()}`);
      if (!told.ok) throw new Error(`fake indexer: /offers answered ${String(told.status)}`);
    },
    stop: () => container.stop(),
  };
}
