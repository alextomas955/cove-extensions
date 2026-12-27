// The metadata server the specs give Cove. It holds one scene, and answers a perceptual hash only: a
// video that Cove did not hash is never matched.
import { createServer } from "node:http";

const PORT = Number(process.argv[2]);

const SCENE = {
  id: "fake-scene",
  title: "Harbour Lights",
  details: "A walk along the harbour.",
  // The length of the specs' own video. Cove applies no match whose length differs.
  duration: 2,
  urls: [],
  images: [],
  tags: [],
  performers: [],
  fingerprints: [],
};

function scenesOf(hashes) {
  const perceptual = hashes.find(({ algorithm }) => algorithm === "PHASH");
  if (perceptual === undefined) return [];
  return [
    { ...SCENE, fingerprints: [{ ...perceptual, duration: SCENE.duration, submissions: 50 }] },
  ];
}

// Each answer goes under the name Cove's query gives it.
function answer(query, variables) {
  if (query.includes("findScenesBySceneFingerprints(")) {
    return { findVideosByVideoFingerprints: variables.fingerprints.map(scenesOf) };
  }
  if (query.includes("findScene(")) {
    return { findVideo: variables.id === SCENE.id ? SCENE : null };
  }
  if (query.includes("searchScene(")) return { searchVideo: [] };
  throw new Error(`fake-metadata does not answer: ${query}`);
}

createServer(async (request, response) => {
  // A server that takes the request and never answers it, so the job that asked keeps running.
  if (request.url === "/silent") return;

  let raw = "";
  for await (const chunk of request) raw += chunk;
  // Cove spells these members Query and Variables.
  const { Query, Variables } = JSON.parse(raw);
  response.writeHead(200, { "content-type": "application/json" });
  response.end(JSON.stringify({ data: answer(Query, Variables) }));
}).listen(PORT, () => console.log(`fake-metadata serving on ${String(PORT)}`));
