// @vitest-environment jsdom
import { afterEach, expect, test } from "vitest";
import { cleanup, render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import type { MissingEntryMode } from "../wire";
import { MissingEntryDialog } from "./MissingEntryDialog";
import { missingEntryChoice } from "./missingEntryLogic";

afterEach(cleanup);

const EVERY_MODE: MissingEntryMode[] = ["trackOnly", "monitorNewReleases", "monitorAllScenes"];

// What the server offers a performer: Whisparr expresses no future-only option for one.
const PERFORMER_MODES: MissingEntryMode[] = ["trackOnly", "monitorAllScenes"];

function open(
  chosen: (mode: MissingEntryMode | null) => void,
  kind: "studio" | "performer" = "studio",
  modes: MissingEntryMode[] = EVERY_MODE,
) {
  render(
    <MissingEntryDialog
      kind={kind}
      choice={missingEntryChoice({ modes }, "StashDB", `this ${kind}`)}
      anchor={document.createElement("button")}
      coveLinks
      onChoose={chosen}
    />,
  );
}

test("offers one row per mode the instance named", () => {
  open(() => undefined);

  expect(screen.getAllByRole("menuitem").map((row) => row.textContent)).toEqual([
    "Add without monitoringWhisparr adds this studio and its scenes, " +
      "and Cove links the files you already have. " +
      "Nothing is monitored or downloaded.",
    "Monitor new releasesNew scenes can download. Older scenes go on Whisparr's exclusion list.",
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
  expect(confirmation.textContent).toContain(
    "Older scenes that Whisparr does not have go on its exclusion list, and Monitor all scenes does not remove them.",
  );

  await user.click(within(confirmation).getByRole("button", { name: "Monitor new releases" }));

  expect(answers).toEqual(["monitorNewReleases"]);
});

// Only a studio is offered a narrower scope, so only its confirmation says going back to it does
// not undo this one.
test.each([
  { kind: "studio" as const, modes: EVERY_MODE, namesTheScope: true },
  { kind: "performer" as const, modes: PERFORMER_MODES, namesTheScope: false },
])(
  "answers a $kind's back-catalogue row only once the confirmation is accepted",
  async ({ kind, modes, namesTheScope }) => {
    const user = userEvent.setup();
    const answers: (MissingEntryMode | null)[] = [];
    open((mode) => answers.push(mode), kind, modes);

    await user.click(screen.getByRole("menuitem", { name: /^Monitor all scenes/ }));

    expect(answers, "nothing is answered while the confirmation stands").toEqual([]);
    const confirmation = screen.getByRole("dialog", { name: "Monitor all scenes" });
    expect(confirmation.textContent).toContain(
      "New and older scenes that you do not have download when your indexers offer them.",
    );
    expect(
      confirmation.textContent.includes("Monitor new releases does not stop the older ones."),
    ).toBe(namesTheScope);

    await user.click(within(confirmation).getByRole("button", { name: "Monitor all scenes" }));

    expect(answers).toEqual(["monitorAllScenes"]);
  },
);
