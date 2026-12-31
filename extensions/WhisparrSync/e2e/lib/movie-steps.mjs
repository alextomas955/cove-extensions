import { expect } from "@cove-extensions/e2e";
import { videosIn } from "@cove-extensions/e2e/cove-api";
import { pollUntil } from "@cove-extensions/e2e/poll";
import { placeVideoUnregistered } from "@cove-extensions/e2e/seed-media";

import { COVE_SHARED, WHISPARR_ROOT } from "./contract.mjs";
import { sharedBetweenBothProducts } from "./disk-steps.mjs";
import { instanceRead } from "./whisparr-instance.mjs";

const IMPORT_BUDGET_MS = 120_000;

/** Has Whisparr import a file for the movie, as it does with a download, and answers the video that Cove makes. */
export async function importMovie({ connected, isolatedCove }, movie, quality) {
  const { api, instance } = connected;
  const known = new Set((await videosIn(api)).map((video) => video.id));
  const qualities = await instanceRead(
    instance,
    "/api/v5/qualitydefinition",
    "list",
    Array.isArray,
  );
  const named = qualities.find((definition) => definition.quality.name === quality).quality;
  // A hidden folder, which Cove's scan skips.
  const file = `/.arrived/${movie.title}.mp4`;
  await placeVideoUnregistered(isolatedCove, {
    fixtureName: "test-video-1080p.mp4",
    destPath: `${COVE_SHARED}${file}`,
  });
  await sharedBetweenBothProducts(isolatedCove.container, COVE_SHARED);
  const sent = await instance.post("/api/v5/command", {
    name: "ManualImport",
    importMode: "copy",
    files: [
      {
        path: `${WHISPARR_ROOT}${file}`,
        movieId: movie.id,
        quality: { quality: named, revision: { version: 1, real: 0, isRepack: false } },
        languages: [{ id: 1, name: "English" }],
      },
    ],
  });
  expect(sent.ok, sent.text).toBe(true);
  const [video, ...others] = await pollUntil(
    async () => (await videosIn(api)).filter((one) => !known.has(one.id)),
    (videos) => videos.length > 0,
    { timeoutMs: IMPORT_BUDGET_MS, label: "Cove to have a video for the movie" },
  );
  expect(others).toEqual([]);
  // The folder that Whisparr made for the movie.
  await sharedBetweenBothProducts(isolatedCove.container, COVE_SHARED);
  return video;
}

export const movieIn = (instance, id) =>
  instanceRead(instance, `/api/v5/movie/${String(id)}`, "movie", (json) => json?.id === id);
