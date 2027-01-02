// The Torznab server that fake-indexer.mjs runs in its container. That file says what the answers
// must hold.
//
// Started as `node server.mjs <port> <media path> <site> <fallback date> <network alias> <torrent name>`.
// An empty torrent name gives each torrent the title of its release.
import { createHash } from "node:crypto";
import { readFileSync } from "node:fs";
import { createServer } from "node:http";

const PORT = Number(process.argv[2]);
const media = readFileSync(process.argv[3]);
const SITE = process.argv[4];
const FALLBACK_DATE = process.argv[5];
const ALIAS = process.argv[6];
const TORRENT_NAME = process.argv[7];

const PIECE_LEN = 32768;
const PADDING = 400_000;
const SIZE = media.length + PADDING;

// Each release gets content of its own, in an empty box at the end of the video.
function contentOf(file) {
  const box = Buffer.alloc(PADDING, createHash("sha512").update(file).digest());
  box.writeUInt32BE(PADDING, 0);
  box.write("free", 4, "latin1");
  return Buffer.concat([media, box]);
}

function bencode(value) {
  if (Buffer.isBuffer(value))
    return Buffer.concat([Buffer.from(`${String(value.length)}:`), value]);
  if (typeof value === "string") {
    const bytes = Buffer.from(value, "utf8");
    return Buffer.concat([Buffer.from(`${String(bytes.length)}:`), bytes]);
  }
  if (typeof value === "number") return Buffer.from(`i${String(Math.trunc(value))}e`);
  if (Array.isArray(value)) {
    return Buffer.concat([Buffer.from("l"), ...value.map(bencode), Buffer.from("e")]);
  }
  if (value && typeof value === "object") {
    const keys = Object.keys(value).sort();
    return Buffer.concat([
      Buffer.from("d"),
      ...keys.flatMap((key) => [bencode(key), bencode(value[key])]),
      Buffer.from("e"),
    ]);
  }
  throw new Error(`bencode: unsupported ${typeof value}`);
}

function pieces(content) {
  const parts = [];
  for (let offset = 0; offset < SIZE; offset += PIECE_LEN) {
    const piece = content.subarray(offset, Math.min(offset + PIECE_LEN, SIZE));
    parts.push(createHash("sha1").update(piece).digest());
  }
  return Buffer.concat(parts);
}

const infoFor = (file) => ({
  name: file,
  length: SIZE,
  "piece length": PIECE_LEN,
  pieces: pieces(contentOf(file)),
});

function torrentBuffer(file, host) {
  return bencode({
    announce: `http://${host}/announce`,
    info: infoFor(file),
    "url-list": `http://${host}/content/${encodeURIComponent(file)}`,
  });
}

const infoHash = (file) =>
  createHash("sha1")
    .update(bencode(infoFor(file)))
    .digest("hex");

// A date with a year of four digits matches too, from its last two.
function dateFromQuery(query) {
  const yymmdd = /(\d{2})[.\-/](\d{2})[.\-/](\d{2})(?!\d)/.exec(query ?? "");
  if (yymmdd) return `20${yymmdd[1]}-${yymmdd[2]}-${yymmdd[3]}`;
  return FALLBACK_DATE;
}

// Told apart by it, a second release of a scene is a torrent of its own.
let edition = "";
const titleFromQuery = (query) =>
  `${SITE} - ${dateFromQuery(query)} - Scene XXX${edition} 1080p WEBDL`;
const fileFromTitle = (title) => `${title.replace(/[^\w.-]+/g, ".").replace(/\.+/g, ".")}.mp4`;

const CAPS =
  '<?xml version="1.0" encoding="UTF-8"?>' +
  '<caps><server title="FakeIndexer"/><limits max="100" default="50"/>' +
  '<searching><search available="yes" supportedParams="q"/>' +
  '<movie-search available="yes" supportedParams="q,imdbid,tmdbid"/></searching>' +
  '<categories><category id="2000" name="Movies"/><category id="6000" name="XXX"/></categories></caps>';

// The names that every search is answered with, once a spec named them.
let offered;

function itemFor(host, title) {
  const file = TORRENT_NAME || fileFromTitle(title);
  const download = `http://${host}/download.torrent?f=${encodeURIComponent(file)}`;
  const guid = `fake-${infoHash(file).slice(0, 12)}`;
  return (
    `<item><title>${title}</title><guid>${guid}</guid>` +
    `<comments>https://tracker.example/torrent/${guid}</comments>` +
    "<pubDate>Wed, 01 Jan 2025 00:00:00 +0000</pubDate>" +
    `<size>${String(SIZE)}</size><link>${download}</link>` +
    `<enclosure url="${download}" length="${String(SIZE)}" type="application/x-bittorrent"/>` +
    '<torznab:attr name="category" value="6000"/>' +
    '<torznab:attr name="seeders" value="99"/><torznab:attr name="peers" value="50"/>' +
    `<torznab:attr name="size" value="${String(SIZE)}"/></item>`
  );
}

function rss(host, query) {
  return (
    '<?xml version="1.0" encoding="UTF-8"?>' +
    '<rss version="2.0" xmlns:torznab="http://torznab.com/schemas/2015/feed"><channel>' +
    (offered ?? [titleFromQuery(query)]).map((title) => itemFor(host, title)).join("") +
    "</channel></rss>"
  );
}

let servesContent = true;

createServer((request, response) => {
  const host = request.headers.host ?? `${ALIAS}:${String(PORT)}`;
  const url = new URL(request.url ?? "/", `http://${host}`);
  if (url.pathname === "/api") {
    if (url.searchParams.get("t") === "caps") {
      response.writeHead(200, { "content-type": "application/xml" });
      response.end(CAPS);
      return;
    }
    response.writeHead(200, { "content-type": "application/rss+xml" });
    response.end(rss(host, url.searchParams.get("q")));
    return;
  }
  if (url.pathname === "/download.torrent") {
    response.writeHead(200, { "content-type": "application/x-bittorrent" });
    response.end(torrentBuffer(url.searchParams.get("f") || "scene.mp4", host));
    return;
  }
  if (url.pathname === "/edition") {
    edition = ` ${url.searchParams.get("name")}`;
    response.writeHead(204);
    response.end();
    return;
  }
  if (url.pathname === "/offers") {
    offered = url.searchParams.getAll("title");
    response.writeHead(204);
    response.end();
    return;
  }
  if (url.pathname === "/serves-content") {
    servesContent = url.searchParams.get("on") === "true";
    response.writeHead(204);
    response.end();
    return;
  }
  if (servesContent && url.pathname.startsWith("/content/")) {
    response.writeHead(200, { "content-type": "video/mp4", "content-length": SIZE });
    response.end(contentOf(decodeURIComponent(url.pathname.slice("/content/".length))));
    return;
  }
  if (url.pathname === "/announce") {
    response.writeHead(200, { "content-type": "text/plain" });
    response.end("d8:intervali1800e5:peers0:e");
    return;
  }
  response.writeHead(404);
  response.end("not found");
}).listen(PORT, "0.0.0.0", () => {
  console.log(`fake-indexer serving ${String(SIZE)} bytes on ${String(PORT)}`);
});
