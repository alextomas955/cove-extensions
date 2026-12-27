// Research After Scan's wiring on top of the shared harness at tests/e2e/: the extension's own build
// paths, a metadata server for Cove to ask, and the steps every spec takes.
//
// This file must stay at e2e/lib/: resolveExtensionPaths walks a fixed number of parents from the
// caller's own module URL.
import { randomUUID } from "node:crypto";
import { join } from "node:path";

import { GenericContainer, Wait } from "testcontainers";

import { expect, test as baseTest } from "@cove-extensions/e2e";
import {
  hostJobEnd,
  hostJobs,
  setMetadataServers,
  videoDetail,
  videosIn,
} from "@cove-extensions/e2e/cove-api";
import { pollUntil } from "@cove-extensions/e2e/poll";
import { resolveExtensionPaths } from "@cove-extensions/e2e/resolve-extension";

export { expect };

const SERVER_IMAGE = "node:22-alpine";
const SERVER_HOST = "fake-metadata";
const SERVER_PORT = 8080;

/** Matches every video that has a perceptual hash. */
export const METADATA_SERVER = `http://${SERVER_HOST}:${String(SERVER_PORT)}/graphql`;
/** Takes a request and never answers it. */
export const SILENT_METADATA_SERVER = `http://${SERVER_HOST}:${String(SERVER_PORT)}/silent`;

export const test = baseTest.extend({
  extension: [
    resolveExtensionPaths(import.meta.url, { srcProject: "ResearchAfterScan" }),
    { scope: "worker", option: true },
  ],
  metadataServer: [
    async ({ harness }, use) => {
      const container = await new GenericContainer(SERVER_IMAGE)
        .withNetworkMode(harness.container.getNetworkNames()[0])
        .withNetworkAliases(SERVER_HOST)
        .withCopyFilesToContainer([
          {
            source: join(import.meta.dirname, "fake-metadata-server.mjs"),
            target: "/fake/server.mjs",
          },
        ])
        .withCommand(["node", "/fake/server.mjs", String(SERVER_PORT)])
        .withWaitStrategy(Wait.forLogMessage(/fake-metadata serving/))
        .start();
      await use();
      await container.stop();
    },
    { scope: "worker", auto: true },
  ],
});

/** Makes `endpoints` the metadata servers Cove asks. */
export async function useMetadataServers(api, endpoints) {
  await setMetadataServers(
    api,
    endpoints.map((endpoint) => ({
      endpoint,
      apiKey: "not-a-credential",
      name: SERVER_HOST,
      maxRequestsPerMinute: 6000,
    })),
  );
}

// Cove hashes a video from frames spread over its whole length, and the harness's own test videos have
// too few frames for that. This one is also too small for Cove's file hash, so the same bytes at two
// paths are two videos. The date is old because a scan leaves a file that changed a moment ago.
const MAKE_VIDEO = `
  mkdir -p "$FOLDER"
  ffmpeg -v error -f lavfi -i testsrc=duration=2:rate=10:size=160x120 -pix_fmt yuv420p "$FOLDER/clip.mp4"
  touch -d 2020-01-01 "$FOLDER/clip.mp4"
  chown -R cove:cove "$FOLDER"
`;

/** Puts a video file in Cove's library that Cove does not know yet, and returns its path. */
export async function placeNewFile(container) {
  const folder = `/data/${randomUUID()}`;
  const made = await container.exec(["sh", "-ec", MAKE_VIDEO], {
    user: "root",
    env: { FOLDER: folder },
  });
  expect(made.exitCode, made.output).toBe(0);
  return `${folder}/clip.mp4`;
}

/**
 * Runs a Cove scan with no option ticked, waits for its end, and returns the extension's runs it
 * started. Cove ends a scan after the extension's part of it, so a run missing here never starts.
 */
export async function scan(api) {
  const before = new Set((await researchRuns(api)).map((run) => run.id));
  const started = await api.post("/api/metadata/scan", {});
  expect(started.ok, `starting a scan answered ${started.status}: ${started.text}`).toBe(true);
  const ended = await hostJobEnd(api, started.json.jobId);
  expect(ended.status, JSON.stringify(ended)).toBe("completed");
  return (await researchRuns(api)).filter((run) => !before.has(run.id));
}

async function researchRuns(api) {
  return (await hostJobs(api)).filter((job) => job.description === "Research unmatched videos");
}

/** Waits until Cove's own Research job runs, and returns it. */
export async function runningResearchJob(api) {
  const find = (jobs) => jobs.find((job) => job.type === "identify" && job.status === "running");
  const jobs = await pollUntil(() => hostJobs(api), find, {
    timeoutMs: 90_000,
    label: "Cove's Research job to run",
  });
  return find(jobs);
}

/** The one video that holds the file at `path`. */
export async function videoAt(api, path) {
  const videos = await videosIn(api);
  const held = videos.filter((video) => video.files.some((file) => file.path === path));
  expect(held, `the videos that hold ${path}`).toHaveLength(1);
  return await videoDetail(api, held[0].id);
}
