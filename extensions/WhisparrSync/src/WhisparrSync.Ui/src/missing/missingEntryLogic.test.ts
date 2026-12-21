import { describe, expect, it } from "vitest";

import { NO_INSTANCE_CONNECTED } from "../common/ui/copy";
import type { MissingEntryOffer } from "../wire";
import { missingEntryChoice } from "./missingEntryLogic";

const choiceOver = (offer: MissingEntryOffer) =>
  missingEntryChoice(offer, "StashDB", "this studio");

const CONNECTED: MissingEntryOffer = {
  modes: ["trackOnly", "monitorNewReleases", "monitorAllScenes"],
};

describe("the ways one entity can be added", () => {
  it("names the three modes in its own order, the cheapest first", () => {
    const choice = choiceOver(CONNECTED);

    expect(choice.rows.map((row) => row.mode)).toEqual([
      "trackOnly",
      "monitorNewReleases",
      "monitorAllScenes",
    ]);
    expect(choice.rows.map((row) => row.label)).toEqual([
      "Add without monitoring",
      "Monitor new releases",
      "Monitor all scenes",
    ]);
    expect(choice.reason).toBeNull();
  });

  // The order is this module's own, so the cheap option does not move under the cursor when the
  // server answers the same modes in another order.
  it("keeps that order whatever order the offer named the modes in", () => {
    const choice = choiceOver({
      ...CONNECTED,
      modes: ["monitorAllScenes", "trackOnly", "monitorNewReleases"],
    });

    expect(choice.rows.map((row) => row.mode)).toEqual([
      "trackOnly",
      "monitorNewReleases",
      "monitorAllScenes",
    ]);
  });

  it("offers no scope choice where the offer named one monitor mode", () => {
    const choice = choiceOver({ ...CONNECTED, modes: ["trackOnly", "monitorAllScenes"] });

    expect(choice.rows.map((row) => row.mode)).toEqual(["trackOnly", "monitorAllScenes"]);
    expect(choice.rows.map((row) => row.label)).toEqual([
      "Add without monitoring",
      "Monitor all scenes",
    ]);
  });

  it("says what each row does, with the entity named", () => {
    expect(choiceOver(CONNECTED).rows.map((row) => row.detail)).toEqual([
      "Whisparr adds this studio and its scenes, and Cove links the files you already have. Nothing is monitored or downloaded.",
      "Whisparr adds every older scene to its exclusion list. Selecting Monitor all scenes later does not remove them.",
      "Whisparr monitors the whole back catalogue and downloads each scene when your indexers offer it.",
    ]);
  });

  it("asks for the back catalogue on one row and on no other", () => {
    const marking = choiceOver(CONNECTED)
      .rows.filter((row) => row.addsTheBackCatalogue)
      .map((row) => row.mode);

    expect(marking).toEqual(["monitorAllScenes"]);
  });

  it("says no instance is connected where the offer names no mode", () => {
    const choice = choiceOver({ modes: [] });

    expect(choice.rows).toEqual([]);
    expect(choice.reason).toBe(NO_INSTANCE_CONNECTED);
  });
});
