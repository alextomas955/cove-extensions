import { describe, expect, it } from "vitest";

import { cannotBeUndone, monitorConfirmation, type SelectableKind } from "./monitorMenuLogic";
import { bulkMonitorActions, selectionTitle } from "./bulkMonitorLogic";

// The kinds the menu is opened from. A tag has no Whisparr entry.
const ENTITY_KINDS: readonly SelectableKind[] = ["studio", "performer"];

describe("the verbs this build carries out", () => {
  // The bulk route declares no verb reaching either, though the entity menu carries both out.
  it("offers neither add all missing nor reflect owned to a selection", () => {
    for (const kind of ENTITY_KINDS) {
      expect(
        bulkMonitorActions(kind).filter(
          (action) =>
            action.key === "secondary:addAllMissing" || action.key === "secondary:reflectOwned",
        ),
        kind,
      ).toEqual([]);
    }
  });

  // The search is the one row here that makes Whisparr download, so it does not sit where the
  // cursor lands on the way to a cheaper one.
  it("offers the search verb to a selection, after the rows that only set flags", () => {
    for (const kind of ENTITY_KINDS) {
      const keys = bulkMonitorActions(kind).map((action) => action.key);

      expect(keys.at(-1), kind).toBe("secondary:searchAllMonitored");
      expect(
        keys.filter((key) => key === "secondary:searchAllMonitored"),
        kind,
      ).toHaveLength(1);
    }
  });
});

// Copied from the copy table for one entity, so a row confirmed with the wrong sentence fails.
const ALL_SCENES_FOR_ONE =
  "New and older scenes that you do not have download when your indexers offer them. Scenes on Whisparr's exclusion list stay excluded.";

const NOT_UNDONE = "Monitor new releases does not stop the older ones.";

const NEW_RELEASES_FOR_ONE =
  "New scenes download when your indexers offer them. Older scenes that Whisparr does not have go on its exclusion list, and Monitor all scenes does not remove them. Older scenes that it already monitors can still download.";

describe("the rows that are confirmed before they are sent", () => {
  it("confirms the same rows of a selection, which can hold ones Whisparr does not have", () => {
    expect(
      bulkMonitorActions("studio").map((action) => [
        action.key,
        monitorConfirmation(action.row, 2, "studio"),
      ]),
    ).toEqual([
      ["scope:futureScenes", `Whisparr adds the studios it does not have. ${NEW_RELEASES_FOR_ONE}`],
      [
        "scope:allScenes",
        `Whisparr adds the studios it does not have. ${ALL_SCENES_FOR_ONE} ${NOT_UNDONE}`,
      ],
      ["unmonitor", null],
      [
        "secondary:searchAllMonitored",
        "Whisparr searches for every scene it monitors for these studios and downloads what it finds. That can include better files for scenes you have.",
      ],
    ]);
  });

  it("marks only the row that puts older scenes on the exclusion list as one Cove cannot undo", () => {
    expect(
      bulkMonitorActions("studio")
        .filter((action) => cannotBeUndone(action.row))
        .map((action) => action.key),
    ).toEqual(["scope:futureScenes"]);
  });
});

describe("what heads a selection's confirmation and its result", () => {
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

describe("a selection's rows", () => {
  it("carry the details the entity menu states for the same rows", () => {
    expect(bulkMonitorActions("studio").map((action) => [action.key, action.detail])).toEqual([
      [
        "scope:futureScenes",
        "New scenes can download. Older scenes go on Whisparr's exclusion list.",
      ],
      ["scope:allScenes", "New and older scenes can download."],
      ["unmonitor", "Scenes already monitored can still download."],
      ["secondary:searchAllMonitored", "Whisparr searches now and downloads what it finds."],
    ]);
  });
});
