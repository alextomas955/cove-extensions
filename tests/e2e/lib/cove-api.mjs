// The steps on Cove's own API that name nothing of an extension: its jobs, its videos and its
// metadata servers.
import { randomUUID } from "node:crypto";
import { expect } from "@playwright/test";
import { pollUntil } from "./poll.mjs";

const CONFIG_ROUTE = "/api/system/config";

async function read(api, route) {
  const answered = await api.get(route);
  expect(answered.status, `GET ${route}: ${answered.text.slice(0, 300)}`).toBe(200);
  return answered.json;
}

/**
 * Every job Cove's own drawer holds, running or finished, each once.
 *
 * The running list is read before the history, so a job finishing between the two reads is on one
 * of them at least. It can then be on both, and the later read's entry is the one kept.
 */
export async function hostJobs(api) {
  const running = await read(api, "/api/jobs");
  const finished = await read(api, "/api/jobs/history");
  return [...new Map([...running, ...finished].map((job) => [job.id, job])).values()];
}

/** Waits until one of Cove's jobs has ended in any way, and returns it. */
export function hostJobEnd(api, jobId, { timeoutMs = 90_000 } = {}) {
  return pollUntil(
    () => read(api, `/api/jobs/${jobId}`),
    (job) => ["completed", "failed", "cancelled"].includes(job.status),
    { timeoutMs, label: `job ${jobId} to end` },
  );
}

/** Every video Cove holds. A unique query keeps Cove from answering with a cached list. */
export async function videosIn(api) {
  return (await read(api, `/api/videos?perPage=200&_=${randomUUID()}`)).items;
}

/** The file path of every video Cove holds. */
export async function videoPathsIn(api) {
  const videos = await videosIn(api);
  return videos.flatMap((video) => (video.files ?? []).map((file) => file.path).filter(Boolean));
}

/**
 * One video as Cove holds it, with its files and its identity rows. A unique query keeps Cove from
 * answering with a cached copy.
 */
export function videoDetail(api, id) {
  return read(api, `/api/videos/${id}?_=${randomUUID()}`);
}

/** Where Cove holds the one file of a video, read off the host rather than assumed. */
export async function fileOf(api, videoId) {
  const file = ((await videoDetail(api, videoId)).files ?? [])[0];
  expect(file?.id, `Cove holds no file for video ${videoId}`).toBeTruthy();
  return file;
}

/** The file paths of one video as Cove answers it, in one order. */
export const pathsOf = (video) => video.files.map((file) => file.path).toSorted();

/** Points Cove at `servers`, replacing whatever metadata servers it declares. */
export async function setMetadataServers(api, servers) {
  const config = await read(api, CONFIG_ROUTE);
  config.scraping.metadataServers = servers;
  const saved = await api.put(CONFIG_ROUTE, config);
  expect(saved.ok, `PUT ${CONFIG_ROUTE} answered ${saved.status}: ${saved.text}`).toBe(true);
}
