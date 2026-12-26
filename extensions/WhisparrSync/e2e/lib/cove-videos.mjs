// The videos Cove holds, as its own API answers them.
import { randomUUID } from "node:crypto";

import { expect } from "@cove-extensions/e2e";

/** Every video Cove holds. A unique query keeps the host from answering with a cached list. */
export async function videosIn(api) {
  const listed = await api.get(`/api/videos?perPage=200&_=${randomUUID()}`);
  expect(listed.status, `GET /api/videos answered: ${String(listed.text).slice(0, 300)}`).toBe(200);
  return listed.json?.items ?? [];
}

/** The file path of every video Cove holds. */
export async function videoPathsIn(api) {
  const videos = await videosIn(api);
  return videos.flatMap((video) => (video.files ?? []).map((file) => file.path).filter(Boolean));
}

/**
 * One video as Cove holds it, with its files and its identity rows. A unique query keeps the host
 * from answering with a cached copy.
 */
export async function videoDetail(api, id) {
  const held = await api.get(`/api/videos/${String(id)}?_=${randomUUID()}`);
  expect(held.status, `GET /api/videos/${String(id)} answered: ${held.text.slice(0, 300)}`).toBe(
    200,
  );
  return held.json;
}

/** Where Cove holds the one file of a video, read off the host rather than assumed. */
export async function fileOf(api, videoId) {
  const file = ((await videoDetail(api, videoId)).files ?? [])[0];
  expect(file?.id, `Cove holds no file for video ${String(videoId)}`).toBeTruthy();
  return file;
}

/** The file paths of one video as Cove answers it, in one order. */
export const pathsOf = (video) => video.files.map((file) => file.path).toSorted();
