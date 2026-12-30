// @vitest-environment jsdom
import { expect, test } from "vitest";
import { render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { SCENE_COUNT } from "../common/lib/testAnswers";
import { callsTo, onRoute } from "../common/lib/testHost";
import { newReleasesConfirmation } from "../common/ui/copy";
import type { MissingEntryMode } from "../wire";
import { MissingEntryDialog } from "./MissingEntryDialog";

function open(
  chosen: (mode: MissingEntryMode | null) => void,
  kind: "studio" | "performer" = "studio",
) {
  render(
    <MissingEntryDialog
      kind={kind}
      coveId={7}
      source="stashDb"
      downloadsPaused={false}
      anchor={document.createElement("button")}
      onChoose={chosen}
    />,
  );
}

test("offers a studio its three ways, the one that monitors nothing first", () => {
  open(() => undefined);

  expect(screen.getAllByRole("menuitem").map((row) => row.textContent)).toEqual([
    "Add without monitoringWhisparr adds this studio and its scenes, " +
      "and Cove links the files you already have. " +
      "Nothing is monitored or downloaded.",
    "Monitor new releasesNew scenes can download. Older scenes are added without monitoring.",
    "Monitor all scenesNew and older scenes can download.",
  ]);
});

test("offers a performer the same three ways", () => {
  open(() => undefined, "performer");

  expect(screen.getAllByRole("menuitem").map((row) => row.textContent)).toEqual([
    "Add without monitoringWhisparr adds this performer and its scenes, " +
      "and Cove links the files you already have. " +
      "Nothing is monitored or downloaded.",
    "Monitor new releasesNew scenes can download. Older scenes are added without monitoring.",
    "Monitor all scenesNew and older scenes can download.",
  ]);
});

test("answers the row that monitors nothing straight away", async () => {
  const user = userEvent.setup();
  const answers: (MissingEntryMode | null)[] = [];
  open((mode) => answers.push(mode));

  await user.click(screen.getByRole("menuitem", { name: /^Add without monitoring/ }));

  expect(answers).toEqual(["trackOnly"]);
});

test.each(["studio", "performer"] as const)(
  "answers a %s's new-releases row only once the confirmation is accepted",
  async (kind) => {
    const user = userEvent.setup();
    const answers: (MissingEntryMode | null)[] = [];
    open((mode) => answers.push(mode), kind);

    await user.click(screen.getByRole("menuitem", { name: /^Monitor new releases/ }));

    expect(answers, "nothing is answered while the confirmation stands").toEqual([]);
    const confirmation = screen.getByRole("dialog", { name: "Monitor new releases" });
    expect(within(confirmation).getByText(newReleasesConfirmation(1, kind))).toBeTruthy();

    await user.click(within(confirmation).getByRole("button", { name: "Monitor new releases" }));

    expect(answers).toEqual(["monitorNewReleases"]);
  },
);

test.each(["studio", "performer"] as const)(
  "answers a %s's back-catalogue row only once the confirmation, which counts its scenes, is accepted",
  async (kind) => {
    const user = userEvent.setup();
    onRoute("POST", `entity/${kind}/scene-count`, SCENE_COUNT);
    const answers: (MissingEntryMode | null)[] = [];
    open((mode) => answers.push(mode), kind);

    await user.click(screen.getByRole("menuitem", { name: /^Monitor all scenes/ }));

    expect(answers, "nothing is answered while the confirmation stands").toEqual([]);
    const confirmation = screen.getByRole("dialog", { name: "Monitor all scenes" });
    expect(await within(confirmation).findByText(/^StashDB lists 1,665 scenes/)).toBeTruthy();
    expect(callsTo("POST", `entity/${kind}/scene-count`).map((call) => call.body)).toEqual([
      { entityIds: [7] },
    ]);

    await user.click(within(confirmation).getByRole("button", { name: "Monitor all scenes" }));

    expect(answers).toEqual(["monitorAllScenes"]);
  },
);
