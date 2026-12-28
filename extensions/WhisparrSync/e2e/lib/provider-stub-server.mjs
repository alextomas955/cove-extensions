// The server that provider-stub.mjs runs in its container, with the captured page beside it.
import { createServer } from "node:http";
import { readFileSync } from "node:fs";

const PAGE = JSON.parse(readFileSync("/stub/page.json", "utf8")).response.queryScenes;
const PORT = Number(process.argv[2]);

// A spec that asserts a title gives its scene an id naming one. Every other id the page lacks is
// answered without details.
function titledScene(id) {
  const title = /^cove-e2e-titled-(.+)$/.exec(id)?.[1];
  if (title === undefined) return undefined;
  return { id, title: title.replaceAll("-", " "), performers: [], tags: [], images: [] };
}

// One field per scene asked about, `s0` for the variable `id0`. The real service answers null for a
// scene it does not have.
function fingerprintsOf(variables) {
  return Object.fromEntries(
    Object.entries(variables).map(([name, id]) => {
      const hash = /^cove-e2e-file-([0-9a-f]+)$/.exec(id)?.[1];
      const scene =
        hash === undefined ? null : { fingerprints: [{ hash, algorithm: "OSHASH", duration: 1 }] };
      return [name.replace("id", "s"), scene];
    }),
  );
}

// The performers whose new scene is out. See newSceneIsOut in provider-stub.mjs.
const withANewScene = new Set();

// The scenes of a performer whose id asks for some, or undefined where it asks for none.
function scenesOfPerformer(id) {
  if (id?.startsWith("cove-e2e-cast-") !== true) return undefined;
  const older = [`${id}-older-1`, `${id}-older-2`];
  return withANewScene.has(id) ? [`${id}-new`, ...older] : older;
}

function answer({ query, variables }) {
  if (query.includes("MissingCount")) {
    const scenes = scenesOfPerformer(variables.input.performers?.value[0]);
    return { queryScenes: { count: scenes?.length ?? PAGE.count } };
  }
  if (query.includes("EntitySceneIds")) {
    const scenes = scenesOfPerformer(variables.input.performers?.value[0]);
    return scenes === undefined
      ? {}
      : { queryScenes: { count: scenes.length, scenes: scenes.map((id) => ({ id })) } };
  }
  if (query.includes("MissingFingerprints")) return fingerprintsOf(variables);
  // Cove's own query, which its Tagger sends for the scene a reader chose. Cove requires the lists
  // the captured page was not asked for.
  if (query.includes("FindVideoByID")) {
    const scene = PAGE.scenes.find((held) => held.id === variables.id) ?? titledScene(variables.id);
    return { findVideo: { urls: [], fingerprints: [], ...scene } };
  }
  // What the real service returns for a name it does not hold.
  return {};
}

// The studio that a scene's id names, or undefined where it names none.
const studioOf = (id) => /^cove-e2e-of-(.+)$/.exec(id)?.[1];

// The performer that a scene's id names, or undefined where it names none.
const performerOf = (id) => /^(cove-e2e-cast-.+)-(?:older-\d|new)$/.exec(id)?.[1];

function whisparrPerformer(id) {
  return { name: `Performer ${id}`, foreignIds: { stashId: id }, images: [], hasJav: false };
}

// The two answers Whisparr's own metadata read acts on: the scene, and that no such scene exists.
// Whisparr fails on a scene whose lists or studio are absent.
function whisparrScene(id) {
  if (id.startsWith("cove-e2e-unknown-")) return undefined;
  const performer = performerOf(id);
  return {
    foreignIds: { stashId: id },
    itemType: "scene",
    title: `Scene ${id}`,
    releaseDate: "2020-01-01",
    releaseDateUtc: "2020-01-01T00:00:00Z",
    year: 2020,
    studio: { title: "Cove E2E Stub Studio", foreignIds: { stashId: studioOf(id) } },
    images: [],
    genres: [],
    // Whisparr lists a scene under a performer by its credits.
    credits: performer === undefined ? [] : [{ performer: whisparrPerformer(performer) }],
  };
}

function answerWhisparrPerformer(id, part) {
  const scenes = scenesOfPerformer(id);
  if (scenes === undefined) return { status: 500, body: {} };
  if (part === undefined) {
    return { status: 200, body: whisparrPerformer(id) };
  }
  const listed = id.startsWith("cove-e2e-cast-partly-") ? scenes.slice(0, 1) : scenes;
  const items = listed.map((scene) => whisparrScene(scene));
  return { status: 200, body: { total: items.length, items, pending: [] } };
}

function answerWhisparr(path) {
  const performer = /^\/whisparr\/performer\/([^/]+)(\/scenes\/full)?$/.exec(path);
  if (performer !== null) return answerWhisparrPerformer(performer[1], performer[2]);
  const id = /^\/whisparr\/scene\/([^/]+)$/.exec(path)?.[1];
  // Every read the stub does not serve fails outright. On a 404 Whisparr marks what it holds as
  // deleted, and on a 503 it waits and asks again.
  if (id === undefined || id === "bulk" || id === "changed") return { status: 500, body: {} };
  const scene = whisparrScene(decodeURIComponent(id));
  return scene === undefined ? { status: 404, body: {} } : { status: 200, body: scene };
}

createServer((request, response) => {
  const { pathname } = new URL(request.url, "http://stub");
  if (pathname.startsWith("/whisparr/")) {
    const { status, body } = answerWhisparr(pathname);
    response.writeHead(status, { "content-type": "application/json" });
    response.end(JSON.stringify(body));
    return;
  }
  if (pathname.startsWith("/new-scene-of/")) {
    withANewScene.add(pathname.slice("/new-scene-of/".length));
    response.writeHead(200).end();
    return;
  }
  let raw = "";
  request.on("data", (chunk) => (raw += chunk));
  request.on("end", () => {
    // Cove itself spells the members Query and Variables, which the real service accepts.
    const { Query = "", Variables, query = Query, variables = Variables } = JSON.parse(raw || "{}");
    response.writeHead(200, { "content-type": "application/json" });
    response.end(JSON.stringify({ data: answer({ query, variables }) }));
  });
}).listen(PORT, "0.0.0.0", () => console.log(`provider-stub serving on ${String(PORT)}`));
