// @vitest-environment jsdom
import { expect, test } from "vitest";
import { screen } from "@testing-library/react";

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
  await mount(view({ download: { stage: "downloading", percent: 45 } }));

  const bar = screen.getByRole("progressbar", { name: "Downloading" });
  expect(bar.getAttribute("aria-valuenow")).toBe("45");
  expect(screen.getByText("45%")).toBeTruthy();
});

test("a queued scene draws its stage and no progress", async () => {
  await mount(view({ download: { stage: "queued", percent: null } }));

  expect(screen.getByText("Queued")).toBeTruthy();
  expect(screen.queryByRole("progressbar")).toBeNull();
});

test("a download Whisparr did not import is a notice, not progress", async () => {
  await mount(view({ download: { stage: "importBlocked", percent: null } }));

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
  await mount(view({ state: "excluded", download: { stage: "importBlocked", percent: null } }));

  expect(screen.getByRole("region", { name: "Unable to import automatically" })).toBeTruthy();
});
