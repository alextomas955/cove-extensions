// Steps on Cove's own API that concern no extension.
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
 * Every job Cove lists, running or finished, each once.
 *
 * The running list is read first, so a job that finishes between the two reads is on at least one.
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

/** Cove's videos, as one page. The unique query keeps Cove from answering with a cached list. */
export async function videosIn(api) {
  return (await read(api, `/api/videos?perPage=200&_=${randomUUID()}`)).items;
}

export async function videoPathsIn(api) {
  const videos = await videosIn(api);
  return videos.flatMap((video) => (video.files ?? []).map((file) => file.path).filter(Boolean));
}

/** The unique query keeps Cove from answering with a cached copy. */
export function videoDetail(api, id) {
  return read(api, `/api/videos/${id}?_=${randomUUID()}`);
}

/** The first file of a video. Fails when it has none. */
export async function fileOf(api, videoId) {
  const file = ((await videoDetail(api, videoId)).files ?? [])[0];
  expect(file?.id, `Cove holds no file for video ${videoId}`).toBeTruthy();
  return file;
}

/** Sorted, so that two answers compare equal. */
export const pathsOf = (video) => video.files.map((file) => file.path).toSorted();

/** Adds a library path to those Cove has. The caller has to be allowed to read them all. */
export async function addLibraryPath(api, path) {
  const config = await read(api, CONFIG_ROUTE);
  config.covePaths.push({ ...config.covePaths[0], path });
  const saved = await api.put(CONFIG_ROUTE, config);
  expect(saved.ok, `PUT ${CONFIG_ROUTE} answered ${saved.status}: ${saved.text}`).toBe(true);
}

/** Replaces every metadata server Cove declares. */
export async function setMetadataServers(api, servers) {
  const config = await read(api, CONFIG_ROUTE);
  config.scraping.metadataServers = servers;
  const saved = await api.put(CONFIG_ROUTE, config);
  expect(saved.ok, `PUT ${CONFIG_ROUTE} answered ${saved.status}: ${saved.text}`).toBe(true);
}
