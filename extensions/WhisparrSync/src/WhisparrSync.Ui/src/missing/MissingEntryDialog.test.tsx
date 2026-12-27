// @vitest-environment jsdom
import { afterEach, expect, test } from "vitest";
import { cleanup, render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { allScenesConfirmation, newReleasesConfirmation } from "../common/ui/copy";
import type { MissingEntryMode } from "../wire";
import { MissingEntryDialog } from "./MissingEntryDialog";

afterEach(cleanup);

function open(
  chosen: (mode: MissingEntryMode | null) => void,
  kind: "studio" | "performer" = "studio",
) {
  render(
    <MissingEntryDialog kind={kind} anchor={document.createElement("button")} onChoose={chosen} />,
  );
}

test("offers a studio its three ways, the one that monitors nothing first", () => {
  open(() => undefined);

  expect(screen.getAllByRole("menuitem").map((row) => row.textContent)).toEqual([
    "Add without monitoringWhisparr adds this studio and its scenes, " +
      "and Cove links the files you already have. " +
      "Nothing is monitored or downloaded.",
    "Monitor new releasesNew scenes can download. Older scenes go on Whisparr's exclusion list.",
    "Monitor all scenesNew and older scenes can download.",
  ]);
});

// Whisparr has the choice of new releases only for a studio alone.
test("offers a performer no way for new releases only", () => {
  open(() => undefined, "performer");

  expect(screen.getAllByRole("menuitem").map((row) => row.textContent)).toEqual([
    "Add without monitoringWhisparr adds this performer and its scenes, " +
      "and Cove links the files you already have. " +
      "Nothing is monitored or downloaded.",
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

// Cove cannot take the older scenes off Whisparr's exclusion list.
test("answers the new-releases row only once the confirmation is accepted", async () => {
  const user = userEvent.setup();
  const answers: (MissingEntryMode | null)[] = [];
  open((mode) => answers.push(mode));

  await user.click(screen.getByRole("menuitem", { name: /^Monitor new releases/ }));

  expect(answers, "nothing is answered while the confirmation stands").toEqual([]);
  const confirmation = screen.getByRole("dialog", { name: "Monitor new releases" });
  expect(within(confirmation).getByText(newReleasesConfirmation(1))).toBeTruthy();

  await user.click(within(confirmation).getByRole("button", { name: "Monitor new releases" }));

  expect(answers).toEqual(["monitorNewReleases"]);
});

test.each(["studio", "performer"] as const)(
  "answers a %s's back-catalogue row only once the confirmation is accepted",
  async (kind) => {
    const user = userEvent.setup();
    const answers: (MissingEntryMode | null)[] = [];
    open((mode) => answers.push(mode), kind);

    await user.click(screen.getByRole("menuitem", { name: /^Monitor all scenes/ }));

    expect(answers, "nothing is answered while the confirmation stands").toEqual([]);
    const confirmation = screen.getByRole("dialog", { name: "Monitor all scenes" });
    expect(within(confirmation).getByText(allScenesConfirmation(1, kind))).toBeTruthy();

    await user.click(within(confirmation).getByRole("button", { name: "Monitor all scenes" }));

    expect(answers).toEqual(["monitorAllScenes"]);
  },
);
