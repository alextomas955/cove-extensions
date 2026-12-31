import { describe, expect, it } from "vitest";

import type { SceneDetailView, WhisparrEntityState } from "../wire";
import { sceneDetail, sceneDownload } from "../common/lib/testAnswers";
import { downloadNotice, fileNotice, sceneControls } from "./sceneControls";

function view(
  state: WhisparrEntityState,
  over: Partial<Omit<SceneDetailView, "state">> = {},
): SceneDetailView {
  return sceneDetail({ ...over, state });
}

const drawn = (answered: SceneDetailView) =>
  sceneControls(answered).controls.map(({ verb, variant }) => `${verb} ${variant}`);

describe("what each state offers", () => {
  it.each<[WhisparrEntityState, string[], boolean]>([
    ["notAdded", ["add primary"], true],
    ["unmonitored", ["monitor primary", "search ghost"], true],
    ["monitored", ["unmonitor ghost", "search ghost"], true],
    ["excluded", ["removeExclusion ghost"], false],
    ["statusUnknown", [], false],
  ])("a %s scene offers %j, and Exclude: %s", (state, controls, offersExclude) => {
    expect(drawn(view(state))).toEqual(controls);
    expect(sceneControls(view(state)).offersExclude).toBe(offersExclude);
  });

  it("gives the fill to Link my file while Whisparr lacks the file Cove has", () =>
    expect(drawn(view("unmonitored", { coveFileNotInWhisparr: true }))).toEqual([
      "monitor ghost",
      "search ghost",
    ]));

  it("offers no search for a download that goes on, and one for a download that failed", () => {
    const during = (stage: "downloading" | "importBlocked" | "downloadFailed" | "importFailed") =>
      sceneControls(
        view("monitored", {
          downloads: [
            { stage, percent: null, reason: null, canBeRemoved: false, needsADecision: false },
          ],
        }),
      );

    for (const stage of ["downloading", "importBlocked"] as const) {
      expect(during(stage).controls.map((control) => control.verb)).toEqual(["unmonitor"]);
      expect(during(stage).caption).toBeNull();
    }
    for (const stage of ["downloadFailed", "importFailed"] as const) {
      expect(during(stage).controls.map((control) => control.verb)).toEqual([
        "unmonitor",
        "search",
      ]);
    }
  });
});

describe("Remove download", () => {
  const runs = sceneDownload();
  const blocked = sceneDownload({ stage: "importBlocked", percent: null, canBeRemoved: false });

  it.each<[string, SceneDetailView, boolean, string | null]>([
    ["there for one that runs", view("monitored", { downloads: [runs] }), true, null],
    [
      "there for one beside a finished one",
      view("monitored", { downloads: [blocked, runs] }),
      true,
      null,
    ],
    ["not there for a finished one", view("monitored", { downloads: [blocked] }), false, null],
    [
      "not there for an account that may not",
      view("monitored", { downloads: [sceneDownload({ canBeRemoved: false })] }),
      false,
      null,
    ],
    [
      "there for an unmonitored scene, whose Monitor can download it again",
      view("unmonitored", { downloads: [runs] }),
      true,
      "Monitor can download this scene again.",
    ],
    ["there for an excluded scene", view("excluded", { downloads: [runs] }), true, null],
  ])("is %s", (_, scene, offersRemoval, caption) => {
    const offered = sceneControls(scene);
    expect(offered.offersRemoval).toBe(offersRemoval);
    expect(offered.caption).toBe(caption);
    expect(offered.controls.map(({ verb }) => verb)).not.toContain("search");
  });
});

describe("what the caption says a press can download", () =>
  it.each<[string, SceneDetailView, string | null]>([
    ["a scene not added", view("notAdded"), "Adding a scene downloads nothing."],
    [
      "a monitored scene whose file only Cove has",
      view("monitored", { coveFileNotInWhisparr: true }),
      "Search can download this scene again.",
    ],
    ["a monitored scene with no file", view("monitored"), "Search can download this scene."],
    [
      "a monitored scene whose profile upgrades",
      view("monitored", { qualityName: "WEBDL-1080p", cutoffName: "Bluray-1080p" }),
      "Search can download a better file, up to the quality in Upgrades until.",
    ],
    [
      "a monitored scene whose profile does not upgrade",
      view("monitored", { qualityName: "WEBDL-1080p" }),
      null,
    ],
    [
      "an unmonitored scene whose file only Cove has",
      view("unmonitored", { coveFileNotInWhisparr: true }),
      "Monitor and Search can download this scene again.",
    ],
    [
      "an unmonitored scene with no file",
      view("unmonitored"),
      "Monitor and Search can download this scene.",
    ],
    [
      "an unmonitored scene whose profile upgrades",
      view("unmonitored", { qualityName: "WEBDL-1080p", cutoffName: "Bluray-1080p" }),
      "Monitor and Search can download a better file, up to the quality in Upgrades until.",
    ],
  ])("%s", (_named, answered, caption) => expect(sceneControls(answered).caption).toBe(caption)));

describe("the notice on a file Whisparr lacks", () => {
  it.each([
    [
      "monitored",
      "problem",
      "Whisparr downloads this scene again when your indexers offer it. Link your file to stop that.",
    ],
    [
      "unmonitored",
      "info",
      "Link it so that Whisparr knows you have this scene. Nothing is downloaded.",
    ],
  ] as const)("says what a missing file means on a %s scene", (state, tone, body) =>
    expect(fileNotice(view(state, { coveFileNotInWhisparr: true }), null)).toEqual({
      tone,
      text: { title: "Whisparr does not have your file", body },
    }),
  );

  // Whisparr can keep the entry of a scene it excludes, so the read names the missing file there.
  it("is not drawn on an excluded scene", () =>
    expect(fileNotice(view("excluded", { coveFileNotInWhisparr: true }), null)).toBeNull());
});

describe("the notice on a download", () => {
  it.each([
    ["importBlocked", "Finish the import in Whisparr's Activity → Queue."],
    ["importFailed", "The reason is in Whisparr's Activity → Queue."],
    ["downloadFailed", "The reason is in Whisparr's Activity → Queue."],
    ["warning", "The reason is in Whisparr's Activity → Queue."],
  ] as const)("sends a reader of %s to Whisparr's queue", (stage, sentence) =>
    expect(
      downloadNotice({
        stage,
        percent: null,
        reason: null,
        canBeRemoved: false,
        needsADecision: false,
      })?.body,
    ).toContain(sentence),
  );

  it.each([
    [
      "importBlocked",
      "Whisparr tries again by itself. To finish the import now, open Whisparr's Activity → Queue.",
    ],
    ["importFailed", "To see this download, open Whisparr's Activity → Queue."],
    ["downloadFailed", "To see this download, open Whisparr's Activity → Queue."],
    ["warning", "To see this download, open Whisparr's Activity → Queue."],
  ] as const)("states Whisparr's own reason for %s as Whisparr wrote it", (stage, body) =>
    expect(
      downloadNotice({
        stage,
        percent: null,
        reason: "Failed to import movie: '/a/b' is denied",
        canBeRemoved: false,
        needsADecision: false,
      }),
    ).toMatchObject({
      quoted: "Whisparr's reason: Failed to import movie: '/a/b' is denied",
      body,
    }),
  );

  it("is not drawn while the download goes on by itself", () =>
    expect(
      downloadNotice({
        stage: "downloading",
        percent: 45,
        reason: null,
        canBeRemoved: false,
        needsADecision: false,
      }),
    ).toBeNull());
});
