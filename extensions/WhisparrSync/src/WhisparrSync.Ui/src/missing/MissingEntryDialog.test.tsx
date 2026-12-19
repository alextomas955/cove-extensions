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
      choice={missingEntryChoice({ modes })}
      anchor={new DOMRect(40, 600, 160, 32)}
      onChoose={chosen}
    />,
  );
}

test("offers one row per mode the instance named, and a way out", () => {
  open(() => undefined);

  expect(screen.getAllByRole("menuitem").map((row) => row.textContent)).toEqual([
    "Add without monitoringWhisparr lists every scene it knows of. " +
      "Nothing is monitored or downloaded.",
    "Monitor new releasesWhisparr excludes older scenes. " +
      "Monitor all scenes does not bring them back.",
    "Monitor all scenes",
    "Cancel",
  ]);
});

test("answers a row that asks for no back catalogue straight away", async () => {
  const user = userEvent.setup();
  const answers: (MissingEntryMode | null)[] = [];
  open((mode) => answers.push(mode));

  await user.click(screen.getByRole("menuitem", { name: /^Monitor new releases/ }));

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

    await user.click(screen.getByRole("menuitem", { name: "Monitor all scenes" }));

    expect(answers, "nothing is answered while the confirmation stands").toEqual([]);
    const confirmation = screen.getByRole("dialog", { name: "Monitor all scenes" });
    expect(confirmation.textContent).toContain(
      "Whisparr monitors every scene it lists that you do not own, including older ones.",
    );
    expect(confirmation.textContent).toContain(
      "Older scenes rarely reach RSS feeds, so use Search all monitored to fetch them.",
    );
    expect(
      confirmation.textContent.includes(
        "Switching to Monitor new releases later does not undo this",
      ),
    ).toBe(namesTheScope);

    await user.click(within(confirmation).getByRole("button", { name: "Monitor all scenes" }));

    expect(answers).toEqual(["monitorAllScenes"]);
  },
);
