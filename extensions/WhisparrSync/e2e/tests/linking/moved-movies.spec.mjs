// What a real Whisparr does with the file of a movie that Cove or Renamer moves. It takes every video in the
// folder of a movie for that movie, so it only gets a folder with the name of the one that it made.
import { randomInt } from "node:crypto";
import { posix } from "node:path";

import { expect } from "@cove-extensions/e2e";
import { fileOf } from "@cove-extensions/e2e/cove-api";
import { pollUntil } from "@cove-extensions/e2e/poll";

import { RENAMER_ROUTE, test } from "../../lib/connected-fixture.mjs";
import { COVE_SHARED, WHISPARR_ROOT } from "../../lib/contract.mjs";
import { mediaUnder, moveInCove } from "../../lib/disk-steps.mjs";
import { expectRecorded, filesUpdatedAfter } from "../../lib/job-steps.mjs";
import { importMovie, movieIn } from "../../lib/movie-steps.mjs";
import { ownedFileRows, rescan } from "../../lib/whisparr-instance.mjs";

const QUALITY = "Bluray-1080p";

test.use({ stashdbStub: true, ownedMedia: true, renamer: "enabled" });

test("Whisparr follows a movie that is moved and renamed, and gives it up when it goes to a folder with another name", async ({
  api,
  connected,
  isolatedCove,
}) => {
  test.slow();
  const { instance, owned, run, whisparr } = connected;
  const cove = isolatedCove.container;
  const movie = await whisparr.seedEntity({
    kind: "movie",
    foreignId: String(randomInt(1_000_000, 9_000_000)),
    title: `The Paper Kite ${run}`,
    monitored: true,
    releaseDate: "2025-12-12",
    overview: "Two friends look for a kite.",
    website: "https://films.example/paper-kite",
  });
  const video = await importMovie({ connected, isolatedCove }, movie, QUALITY);
  const { path: madeByWhisparr } = await movieIn(instance, movie.id);
  const movedTo = `${COVE_SHARED}/films/${posix.basename(madeByWhisparr)}`;
  const pathOf = async ({ id }) => (await fileOf(api, id)).path;
  const expectHeldAt = async (path) => {
    // Whisparr reads the folder again by itself, and has to find the same file.
    await rescan(instance, movie.id);
    await expectRecorded(instance, movie.id, [path]);
    const [row] = await ownedFileRows(instance, movie.id);
    expect(row.quality.quality.name).toBe(QUALITY);
    expect(await movieIn(instance, movie.id)).toMatchObject({
      path: posix.dirname(path).replace(COVE_SHARED, WHISPARR_ROOT),
      monitored: true,
      hasFile: true,
    });
  };

  await test.step("Cove moves the file to a folder of the same name", async () => {
    const [said] = await filesUpdatedAfter(api, "the move", () =>
      moveInCove(api, cove, video, movedTo),
    );
    expect(said).toBe("1 file linked.");
    const moved = await pathOf(video);
    expect(posix.dirname(moved)).toBe(movedTo);
    await expectHeldAt(moved);
  });

  await test.step("Renamer renames it", async () => {
    const saved = await api.put(
      `${RENAMER_ROUTE}/data/options`,
      JSON.stringify({ FilenameTemplate: "$title", AutoRenamerOnUpdate: true }),
    );
    expect(saved.status, saved.text).toBe(200);
    await filesUpdatedAfter(api, "the rename", async () => {
      const titled = await api.put(`/api/videos/${String(video.id)}`, { title: "A Kite of Paper" });
      expect(titled.ok, titled.text).toBe(true);
    });
    const renamed = await pollUntil(
      () => pathOf(video),
      (path) => path.endsWith("/A Kite of Paper.mp4"),
      { timeoutMs: 60_000, label: "Renamer to rename the file" },
    );
    await expectHeldAt(renamed);
  });

  await test.step("it is moved to the folder of another video", async () => {
    const other = await pathOf(owned.video);
    const [said] = await filesUpdatedAfter(api, "the second move", () =>
      moveInCove(api, cove, video, posix.dirname(other)),
    );
    expect(said).toBe(
      "0 files linked. 1 movie unmonitored because Whisparr cannot use its file where it is now.",
    );
    await rescan(instance, movie.id);
    expect(await movieIn(instance, movie.id)).toMatchObject({
      path: movedTo.replace(COVE_SHARED, WHISPARR_ROOT),
      monitored: false,
      hasFile: false,
    });
    expect(await mediaUnder(cove, COVE_SHARED)).toEqual(
      expect.arrayContaining([other, await pathOf(video)]),
    );
  });
});
