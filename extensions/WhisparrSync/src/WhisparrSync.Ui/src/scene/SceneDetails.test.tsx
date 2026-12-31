// @vitest-environment jsdom
import { expect, test } from "vitest";
import { screen } from "@testing-library/react";

import { sceneDownload } from "../common/lib/testAnswers";
import * as sceneCopy from "./sceneCopy";
import { view, mount, notices, values, labels } from "./testSceneTab";

test("the instance's own names are drawn verbatim, with the full text reachable", async () => {
  await mount(
    view({
      qualityName: "WEBDL-1080p",
      qualityProfileName: "Any but the very worst thing an indexer ever listed",
      cutoffName: "WEB 1080p, or any group with a name as long as this one",
    }),
  );

  expect(labels()).toEqual([
    sceneCopy.SCENE_FACT_QUALITY,
    "Quality profile",
    sceneCopy.SCENE_FACT_UPGRADES,
  ]);
  expect(values()).toEqual([
    "WEBDL-1080p",
    "Any but the very worst thing an indexer ever listed",
    "WEB 1080p, or any group with a name as long as this one",
  ]);

  const wide = screen.getAllByRole("definition")[2];
  expect(wide.getAttribute("title")).toBe(
    "WEB 1080p, or any group with a name as long as this one",
  );
});

test("a scene Whisparr is downloading draws the stage and how far it is", async () => {
  await mount(
    view({
      downloads: [
        {
          stage: "downloading",
          percent: 45,
          reason: null,
          canBeRemoved: false,
          needsADecision: false,
        },
      ],
    }),
  );

  const bar = screen.getByRole("progressbar", { name: "Downloading" });
  expect(bar.getAttribute("aria-valuenow")).toBe("45");
  expect(screen.getByText("45%")).toBeTruthy();
});

test("two downloads are drawn apart, below the one that needs the user", async () => {
  await mount(
    view({
      downloads: [
        sceneDownload(),
        sceneDownload({ stage: "importBlocked", percent: null, canBeRemoved: false }),
        sceneDownload({ stage: "paused", percent: 12 }),
      ],
    }),
  );

  const first = screen.getByRole("progressbar", { name: "Downloading, 1 of 2" });
  const second = screen.getByRole("progressbar", { name: "Paused, 2 of 2" });
  expect(second.getAttribute("aria-valuenow")).toBe("12");
  const notice = screen.getByRole("region", { name: "Unable to import automatically" });
  expect(notice.compareDocumentPosition(first)).toBe(Node.DOCUMENT_POSITION_FOLLOWING);
});

test("a queued scene draws its stage and no progress", async () => {
  await mount(
    view({
      downloads: [
        {
          stage: "queued",
          percent: null,
          reason: null,
          canBeRemoved: false,
          needsADecision: false,
        },
      ],
    }),
  );

  expect(screen.getByText("Queued")).toBeTruthy();
  expect(screen.queryByRole("progressbar")).toBeNull();
});

test("a download Whisparr did not import is a notice, not progress", async () => {
  await mount(
    view({
      downloads: [
        {
          stage: "importBlocked",
          percent: null,
          reason: null,
          canBeRemoved: false,
          needsADecision: true,
        },
      ],
    }),
  );

  expect(notices()).toEqual([
    [
      "Unable to import automatically",
      "Whisparr downloaded this scene but did not import it. Finish the import in Whisparr's Activity → Queue.",
    ],
  ]);
  expect(screen.getAllByText("Unable to import automatically")).toHaveLength(1);
});

// An exclusion stops an add and not a download, so the queue can still hold an excluded scene.
test("a download that needs the reader is named on an excluded scene too", async () => {
  await mount(
    view({
      state: "excluded",
      downloads: [
        {
          stage: "importBlocked",
          percent: null,
          reason: null,
          canBeRemoved: false,
          needsADecision: true,
        },
      ],
    }),
  );

  expect(screen.getByRole("region", { name: "Unable to import automatically" })).toBeTruthy();
});

test("a scene whose last download failed says when and why", async () => {
  await mount(
    view({
      lastDownloadFailure: { at: "2026-12-19T12:00:00Z", reason: "Manually marked as failed" },
    }),
  );

  expect(screen.getByRole("region", { name: "The last download failed" }).textContent).toBe(
    "The last download failed19 Dec 2026. Whisparr's reason: Manually marked as failed",
  );
});

test("Whisparr's reason stands before what to do about it", async () => {
  await mount(
    view({
      downloads: [
        {
          stage: "importFailed",
          percent: null,
          reason: "Not enough free space",
          canBeRemoved: false,
          needsADecision: true,
        },
      ],
    }),
  );

  const notice = screen.getByRole("region", { name: "Import failed" });
  expect([...notice.querySelectorAll("p")].map((line) => line.textContent)).toEqual([
    "Whisparr's reason: Not enough free space",
    "To see this download, open Whisparr's Activity → Queue.",
  ]);
});

test.each([
  [false, [sceneCopy.SCENE_FACT_QUALITY, "Fingerprint"], ["WEBDL-720p", "Does not match"]],
  [true, [sceneCopy.SCENE_FACT_QUALITY], ["WEBDL-720p"]],
  [null, [sceneCopy.SCENE_FACT_QUALITY], ["WEBDL-720p"]],
])("a file that Whisparr's check fits to the scene: %s", async (fileFitsScene, facts, stated) => {
  await mount(view({ qualityName: "WEBDL-720p", fileFitsScene }));

  expect(labels()).toEqual(facts);
  expect(values()).toEqual(stated);
});
