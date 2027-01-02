import { describe, expect, test } from "vitest";

import { foundRelease } from "../lib/testAnswers";
import {
  ageOf,
  downloadedBefore,
  downloadQuestion,
  fileFigures,
  howToCheck,
  peersOf,
  releasesFound,
} from "./releasesCopy";

const NOW = Date.parse("2026-06-15T12:00:00Z");

test.each([
  ["2026-06-15T11:50:00Z", "1 hour old"],
  ["2026-06-15T07:00:00Z", "5 hours old"],
  ["2026-06-12T12:00:00Z", "3 days old"],
  ["2025-09-18T12:00:00Z", "270 days old"],
  ["2025-06-14T12:00:00Z", "1 year old"],
  ["2024-01-01T12:00:00Z", "2 years old"],
])("a release of %s is %s", (published, age) => {
  expect(ageOf(published, NOW)).toBe(age);
});

test.each([
  [{ fromUsenet: true, seeders: null, leechers: null }, "Usenet"],
  [{ fromUsenet: false, seeders: 1, leechers: 0 }, "1 seeder, 0 leechers"],
  [{ fromUsenet: false, seeders: null, leechers: null }, null],
])("the peers of %o are %s", (release, peers) => {
  expect(peersOf(release)).toBe(peers);
});

test("a list says how old it is", () => {
  expect(releasesFound(44, "2026-06-15T11:55:30Z", NOW)).toBe("44 releases, found 4 minutes ago.");
});

test.each([
  [true, true, "compare the pictures and the length with this scene."],
  [true, false, "compare the pictures with this scene."],
  [false, true, "compare the length with this scene."],
])("with a picture %s and a length %s the user can %s", (hasPicture, hasLength, compare) => {
  expect(howToCheck(hasPicture, hasLength)).toBe(
    `To check a release, open its page and ${compare}`,
  );
});

test("a scene with no picture and no length gives nothing to compare", () => {
  expect(howToCheck(false, false)).toBeNull();
});

test.each([
  ["WEBDL-720p", 1_288_490_189, "WEBDL-720p, 1.2 GB"],
  [null, 1_288_490_189, "1.2 GB"],
  ["WEBDL-720p", null, "WEBDL-720p"],
  [null, null, null],
])("a file of %s and %s bytes is %s", (quality, size, figures) => {
  expect(fileFigures(quality, size)).toBe(figures);
});

test("an earlier download says its day, and whether it failed", () => {
  expect(downloadedBefore("2026-12-03T12:00:00Z", false)).toBe(
    "Whisparr already downloaded this on 3 Dec 2026.",
  );
  expect(downloadedBefore("2026-12-03T12:00:00Z", true)).toBe(
    "Whisparr tried this on 3 Dec 2026, but the download failed.",
  );
});

describe("the question before a download", () => {
  const scene = { title: "Paper Boats", hasFile: false, mayBeOwned: false, provider: "StashDB" };
  const WRONG = "If it is another scene, Whisparr links the wrong file to this scene.";

  test.each([
    [
      { match: "likely", facts: ["matchedByWhisparr", "title"] },
      `The name fits the scene and Whisparr matched it, but Cove cannot be sure. ${WRONG}`,
    ],
    [
      { match: "likely", facts: ["title", "studio"] },
      `The name fits the scene, but Cove cannot be sure. ${WRONG}`,
    ],
    [
      { match: "likely", facts: ["matchedByWhisparr", "studio"] },
      `Whisparr matched this release to the scene, but Cove cannot be sure. ${WRONG}`,
    ],
    [
      { match: "possible", facts: ["title", "studio"], matchedToAnotherScene: true },
      "The name fits the scene, but Whisparr matched it to another scene. If Whisparr is right, it links the wrong file to this scene.",
    ],
    [
      { match: "possible", facts: ["title", "studio"], otherDate: "24.03.12" },
      `The name fits the scene, but the date is different (24.03.12). ${WRONG}`,
    ],
    [
      {
        match: "possible",
        facts: ["title", "studio"],
        otherDate: "24.03.12",
        matchedToAnotherScene: true,
      },
      `The name fits the scene, but the date is different (24.03.12) and Whisparr matched it to another scene. ${WRONG}`,
    ],
    [
      { match: "possible", facts: ["matchedByWhisparr"], otherDate: "24.03.12" },
      `Whisparr matched this release to the scene, but the date is different (24.03.12). ${WRONG}`,
    ],
  ] as const)("for %o", (release, text) => {
    const question = downloadQuestion(
      foundRelease({ ...release, title: "A.Release", facts: [...release.facts] }),
      scene,
    );

    expect(question).toEqual({
      title: "Download this release",
      confirm: "Download",
      destructive: false,
      message: `Release: A.Release\nScene: Paper Boats\n\n${text}`,
    });
  });

  test.each([
    [
      false,
      "Whisparr already downloaded this release on 3 Dec 2026, so you get the same file again.",
    ],
    [true, "Whisparr tried this release on 3 Dec 2026, but the download failed."],
  ])("a release that was downloaded before, failed %s, says so", (downloadFailed, text) => {
    const question = downloadQuestion(
      foundRelease({
        match: "likely",
        facts: ["title"],
        downloadedAt: "2026-12-03T12:00:00Z",
        downloadFailed,
      }),
      scene,
    );

    expect(question.message.split("\n\n").at(-1)).toBe(text);
  });

  test("a release that fits no better than another scene says so", () => {
    const question = downloadQuestion(foundRelease({ match: "other", title: "A.Release" }), scene);

    expect(question.message).toBe(
      "Release: A.Release\nScene: Paper Boats\n\nThis is probably another scene, so Whisparr would link the wrong file to this scene.",
    );
  });

  test("a file that Whisparr replaces, and a copy in the library, are warned about", () => {
    const question = downloadQuestion(
      foundRelease({
        match: "likely",
        title: "A.Release",
        facts: ["title"],
        downloadedAt: "2026-12-03T12:00:00Z",
      }),
      { title: null, hasFile: true, mayBeOwned: true, provider: "StashDB" },
    );

    expect(question.destructive).toBe(true);
    expect(question.message.split("\n\n")).toEqual([
      "Release: A.Release",
      `The name fits the scene, but Cove cannot be sure. ${WRONG}`,
      'Whisparr already has a file for this scene. If the new one is better, Whisparr deletes the old file. You cannot get it back unless "Recycling Bin" is set in Whisparr.',
      "A video in your library has the same file fingerprint, but no StashDB ID.",
      "Whisparr already downloaded this release on 3 Dec 2026, so you get the same file again.",
    ]);
  });
});
