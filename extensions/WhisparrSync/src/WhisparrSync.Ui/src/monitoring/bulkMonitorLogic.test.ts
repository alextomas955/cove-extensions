import { describe, expect, it } from "vitest";

import { cannotBeUndone, monitorConfirmation } from "./monitorMenuLogic";
import { bulkMonitorActions, selectionTitle } from "./bulkMonitorLogic";

// Copied from the copy table for one entity, so a row confirmed with the wrong sentence fails.
const ALL_SCENES_FOR_ONE =
  "New and older scenes that you do not have download when your indexers offer them. Scenes on Whisparr's exclusion list stay excluded.";

const NOT_UNDONE = "Monitor new releases does not stop the older ones.";

const NEW_RELEASES_FOR_ONE =
  "New scenes download when your indexers offer them. Older scenes that Whisparr does not have go on its exclusion list, and Monitor all scenes does not remove them. Older scenes that it already monitors can still download.";

it("offers a selection of studios its rows, each with its detail and its confirmation", () => {
  expect(
    bulkMonitorActions("studio").map(({ key, detail, row }) => ({
      key,
      detail,
      confirmation: monitorConfirmation(row, 2, "studio"),
      cannotBeUndone: cannotBeUndone(row),
    })),
  ).toEqual([
    {
      key: "scope:futureScenes",
      detail: "New scenes can download. Older scenes go on Whisparr's exclusion list.",
      confirmation: `Whisparr adds the studios it does not have. ${NEW_RELEASES_FOR_ONE}`,
      cannotBeUndone: true,
    },
    {
      key: "scope:allScenes",
      detail: "New and older scenes can download.",
      confirmation: `Whisparr adds the studios it does not have. ${ALL_SCENES_FOR_ONE} ${NOT_UNDONE}`,
      cannotBeUndone: false,
    },
    {
      key: "unmonitor",
      detail: "Scenes already monitored can still download.",
      confirmation: null,
      cannotBeUndone: false,
    },
    {
      key: "secondary:searchAllMonitored",
      detail: "Whisparr searches now and downloads what it finds.",
      confirmation:
        "Whisparr searches for every scene it monitors for these studios and downloads what it finds. That can include better files for scenes you have.",
      cannotBeUndone: false,
    },
  ]);
});

describe("what heads a selection's confirmation and its result", () => {
  // The search is the one row that makes Whisparr download, so it stands last.
  it.each([
    [
      "studio",
      [
        "Monitor new releases of 12 studios",
        "Monitor all scenes of 12 studios",
        "Unmonitor 12 studios",
        "Search all monitored scenes of 12 studios",
      ],
    ],
    [
      "performer",
      [
        "Monitor 12 performers",
        "Unmonitor 12 performers",
        "Search all monitored scenes of 12 performers",
      ],
    ],
  ] as const)("names the row and the %ss it covers", (kind, titles) => {
    expect(bulkMonitorActions(kind).map(({ row }) => selectionTitle(row, 12, kind))).toEqual(
      titles,
    );
  });
});
