// The server the provider stub runs inside its container, with the captured page beside it.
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

function answer({ query, variables }) {
  if (query.includes("MissingCount")) {
    return { queryScenes: { count: PAGE.count } };
  }
  // Cove's own query, which its Tagger sends for the scene a reader chose. Cove requires the lists
  // the captured page was not asked for.
  if (query.includes("FindVideoByID")) {
    const scene = PAGE.scenes.find((held) => held.id === variables.id) ?? titledScene(variables.id);
    return { findVideo: { urls: [], fingerprints: [], ...scene } };
  }
  // What the real service returns for a name it does not hold.
  return {};
}

createServer((request, response) => {
  let raw = "";
  request.on("data", (chunk) => (raw += chunk));
  request.on("end", () => {
    // Cove itself spells the members Query and Variables, which the real service accepts.
    const { Query = "", Variables, query = Query, variables = Variables } = JSON.parse(raw || "{}");
    response.writeHead(200, { "content-type": "application/json" });
    response.end(JSON.stringify({ data: answer({ query, variables }) }));
  });
}).listen(PORT, "0.0.0.0", () => console.log(`provider-stub serving on ${String(PORT)}`));
