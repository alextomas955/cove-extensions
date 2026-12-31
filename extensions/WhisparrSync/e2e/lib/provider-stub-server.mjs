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

// The scene that holds every fingerprint asked about, and its length, once a spec named them. See
// everyFileIsOf in provider-stub.mjs.
let everyFileIsOf;

// Cove's Research weighs the length and the number of submissions, so both speak for the scene.
function sceneOfEveryFile() {
  const { sceneId, duration, asked } = everyFileIsOf;
  return {
    ...titledScene(sceneId),
    date: "2024-03-02",
    duration,
    studio: {
      id: "cove-e2e-lantern-house",
      name: "Lantern House",
      aliases: [],
      urls: [],
      images: [],
    },
    tags: [{ id: "cove-e2e-night-market", name: "Night market", aliases: [] }],
    urls: [],
    fingerprints: asked.map((one) => ({ ...one, duration, submissions: 50 })),
  };
}

// The service gives the scene with the same fingerprints when it is asked for by its id.
function sceneHolding(fingerprints) {
  if (everyFileIsOf === undefined) return [];
  everyFileIsOf.asked = fingerprints;
  return [sceneOfEveryFile()];
}

function sceneById(id) {
  if (id === everyFileIsOf?.sceneId) return sceneOfEveryFile();
  return PAGE.scenes.find((held) => held.id === id) ?? titledScene(id);
}

// The studios and performers whose new scene is out. See newSceneIsOut in provider-stub.mjs.
const withANewScene = new Set();

// The scenes of a studio or performer whose id asks for some, or undefined where it asks for none.
function scenesOf(id) {
  if (!/^cove-e2e-(?:cast|site)-/.test(id ?? "")) return undefined;
  const older = [`${id}-older-1`, `${id}-older-2`];
  return withANewScene.has(id) ? [`${id}-new`, ...older] : older;
}

const askedAbout = ({ input }) => (input.performers ?? input.studios)?.value[0];

function answer({ query, variables }) {
  if (query.includes("MissingCount")) {
    const scenes = scenesOf(askedAbout(variables));
    return { queryScenes: { count: scenes?.length ?? PAGE.count } };
  }
  if (query.includes("EntitySceneIds")) {
    const scenes = scenesOf(askedAbout(variables));
    return scenes === undefined
      ? {}
      : { queryScenes: { count: scenes.length, scenes: scenes.map((id) => ({ id })) } };
  }
  if (query.includes("MissingFingerprints")) return fingerprintsOf(variables);
  // Cove's Research asks with one list of fingerprints for each file.
  if (query.includes("FindVideosByVideoFingerprints")) {
    return { findVideosByVideoFingerprints: variables.fingerprints.map(sceneHolding) };
  }
  // Cove's own query, which its Tagger sends for the scene a reader chose. Cove requires the lists
  // the captured page was not asked for.
  if (query.includes("FindVideoByID")) {
    return { findVideo: { urls: [], fingerprints: [], ...sceneById(variables.id) } };
  }
  // What the real service returns for a name it does not hold.
  return {};
}

// The studio that a scene's id names, or undefined where it names none.
const studioOf = (id) =>
  /^cove-e2e-of-(.+)$/.exec(id)?.[1] ?? /^(cove-e2e-site-.+)-(?:older-\d|new)$/.exec(id)?.[1];

// The performer that a scene's id names, or undefined where it names none. See sceneIdOf in
// provider-stub.mjs for the second one. Whisparr reads each performer too, and the refresh of the scene
// fails where the stub does not answer.
const performerOf = (id) =>
  /^(cove-e2e-cast-.+)-(?:older-\d|new)$/.exec(id)?.[1] ??
  (isAnsweredLate(id) ? `cove-e2e-cast-in-${id}` : undefined);

// As late as the real service answers, so that Whisparr's refresh of the scene is still running when the
// extension has the answer to its add.
const LATE_MS = 1_000;
const isAnsweredLate = (id) => id.startsWith("cove-e2e-of-cove-e2e-site-");

function whisparrPerformer(id) {
  return { name: `Performer ${id}`, foreignIds: { stashId: id }, images: [], hasJav: false };
}

function whisparrStudio(id) {
  const title = id?.startsWith("cove-e2e-site-") ? `Studio ${id}` : "Cove E2E Stub Studio";
  return { title, foreignIds: { stashId: id }, images: [], hasJav: false };
}

// The two answers Whisparr's own metadata read acts on: the scene, and that no such scene exists.
// Whisparr fails on a scene whose lists or studio are absent.
function whisparrScene(id) {
  if (id.startsWith("cove-e2e-unknown-")) return undefined;
  const performer = performerOf(id);
  const releaseDate = id.endsWith("-new") ? "2100-01-01" : "2020-01-01";
  return {
    foreignIds: { stashId: id },
    itemType: "scene",
    title: `Scene ${id}`,
    releaseDate,
    releaseDateUtc: `${releaseDate}T00:00:00Z`,
    year: Number(releaseDate.slice(0, 4)),
    studio: whisparrStudio(studioOf(id)),
    images: [],
    genres: [],
    // Whisparr lists a scene under a performer by its credits.
    credits: performer === undefined ? [] : [{ performer: whisparrPerformer(performer) }],
  };
}

function answerWhisparr(path) {
  const [, kind, listedId, part] =
    /^\/whisparr\/(performer|site)\/([^/]+)(\/scenes\/full)?$/.exec(path) ?? [];
  const scenes = scenesOf(listedId);
  if (scenes !== undefined) {
    const items = scenes.map((scene) => whisparrScene(scene));
    const owner = kind === "site" ? whisparrStudio(listedId) : whisparrPerformer(listedId);
    return { status: 200, body: part ? { total: items.length, items, pending: [] } : owner };
  }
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
    const late = isAnsweredLate(pathname.slice("/whisparr/scene/".length));
    setTimeout(() => response.end(JSON.stringify(body)), late ? LATE_MS : 0);
    return;
  }
  if (pathname.startsWith("/new-scene-of/")) {
    withANewScene.add(pathname.slice("/new-scene-of/".length));
    response.writeHead(200).end();
    return;
  }
  if (pathname.startsWith("/every-file-is-of/")) {
    const [sceneId, seconds] = pathname.slice("/every-file-is-of/".length).split("/");
    everyFileIsOf = { sceneId, duration: Number(seconds), asked: [] };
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
