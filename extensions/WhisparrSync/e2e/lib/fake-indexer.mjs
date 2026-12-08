// A Torznab indexer that answers from its own bytes, so a grab completes with no peer, no tracker
// and no DHT.
//
// It answers Whisparr's `t=caps` and `t=search`/`t=movie-search` with one release derived from the
// query, whose enclosure points back at this container's own `/download.torrent`. That torrent is a
// single-file torrent carrying an HTTP webseed (`url-list`, BEP-19) pointing at `/content/<file>`,
// so the download client fetches the bytes over HTTP and reaches 100% with nothing else running.
//
// Why a webseed. The alternative is a tracker plus a seeding peer inside a closed Docker network,
// which is three more containers and a DHT that cannot bootstrap there. A webseed is a real torrent
// download through a real torrent engine with none of that.
//
// Why a real video file. The payload has to be a file ffprobe can parse, or the import stalls in
// `importPending` on a header-parsing failure. It also has to be long enough that the instance's
// sample detection does not hold it there with the single word "Sample". A committed fixture is
// copied in; the image has no ffmpeg to synthesize one.
//
// Each of these was a live import blocker, not an anticipated one:
//   - `pubDate` must be a valid RFC-822 date whose day-of-week MATCHES, or the parser throws "day of
//     week was incorrect" and drops the item. Wed = 2025-01-01.
//   - the release must carry a caps-mapped category (2000/6000), not a bare subcategory, or it is
//     filtered out as "no results in the configured categories".
//   - the instance parses a scene release as "Site - Date - Title", so the title needs that shape.
//   - the indexer must be provisioned with enableInteractiveSearch true; the schema default is false
//     and an interactive search then reports "0 active indexers".
import { GenericContainer, Wait } from "testcontainers";
import { fileURLToPath } from "node:url";
import { dirname, join } from "node:path";

import { SCENE_RELEASE_DATE, SCENE_SITE } from "./seed-scene.mjs";

const IMAGE = process.env.FAKE_INDEXER_IMAGE ?? "node:22-alpine";
const ALIAS = "fake-indexer";
const PORT = 9898;
const MEDIA_IN_CONTAINER = "/fixture/media.mp4";
const SERVER_SOURCE = join(import.meta.dirname, "fake-indexer-server.mjs");
const SERVER_IN_CONTAINER = "/indexer/server.mjs";

/**
 * The file this indexer serves over the webseed.
 *
 * Its own fixture rather than the harness's shared one, for two reasons the instance enforced. It
 * has to run long enough that sample detection does not hold the import with the single word
 * "Sample", and it has to carry an audio track or the import is held with "No audio tracks detected".
 * It is still under 100 KB: a black frame at five frames a second, over silence.
 *
 * The command that made it is beside it, in fixtures/media/README.md.
 */
const FIXTURE_MEDIA = join(
  dirname(fileURLToPath(import.meta.url)),
  "../fixtures/media/acquire-media.mp4",
);

/**
 * Starts the Torznab stub on `networkName` under the alias `fake-indexer`.
 *
 * The release title is derived from each search query, so any movie Whisparr searches for gets a
 * matching, grabbable release back.
 *
 * @param {{ networkName: string }} options
 * @returns {Promise<{ urlFromWhisparr: string, urlFromHost: string, apiPath: string,
 *   stop: () => Promise<void> }>}
 */
export async function startFakeIndexer({ networkName }) {
  if (!networkName) {
    throw new Error("startFakeIndexer: networkName is required");
  }

  const container = await new GenericContainer(IMAGE)
    .withNetworkMode(networkName)
    .withNetworkAliases(ALIAS)
    .withExposedPorts(PORT)
    // Copied rather than bind-mounted, so this runs wherever Docker runs. A bind mount depends on the
    // host's own file-sharing configuration, which is why nothing else in this harness uses one.
    .withCopyFilesToContainer([
      { source: SERVER_SOURCE, target: SERVER_IN_CONTAINER },
      { source: FIXTURE_MEDIA, target: MEDIA_IN_CONTAINER },
    ])
    // A query carrying no date is answered under the date this suite's scenes are dated.
    .withCommand([
      "node",
      SERVER_IN_CONTAINER,
      String(PORT),
      MEDIA_IN_CONTAINER,
      SCENE_SITE,
      SCENE_RELEASE_DATE,
      ALIAS,
    ])
    .withWaitStrategy(Wait.forListeningPorts())
    .withStartupTimeout(60_000)
    .start();

  return {
    urlFromWhisparr: `http://${ALIAS}:${PORT}`,
    urlFromHost: `http://${container.getHost()}:${container.getMappedPort(PORT)}`,
    apiPath: "/api",
    stop: () => container.stop(),
  };
}
