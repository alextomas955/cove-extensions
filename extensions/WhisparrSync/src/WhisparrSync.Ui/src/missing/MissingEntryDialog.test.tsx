// @vitest-environment jsdom
import { afterEach, expect, test, vi } from "vitest";
import { cleanup, render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import type { MissingEntryMode } from "../wire";
import { missingEntryChoice } from "./missingEntryLogic";

afterEach(cleanup);

vi.mock("@cove/runtime/components", () => ({
  ConfirmDialog: (props: {
    title: string;
    message: string;
    confirmLabel: string;
    onConfirm: () => void;
    onCancel: () => void;
  }) => (
    <div role="dialog" aria-label={props.title}>
      <p>{props.message}</p>
      <button type="button" onClick={props.onConfirm}>
        {props.confirmLabel}
      </button>
      <button type="button" onClick={props.onCancel}>
        Cancel
      </button>
    </div>
  ),
}));

const { MissingEntryDialog } = await import("./MissingEntryDialog");

const EVERY_MODE: MissingEntryMode[] = ["trackOnly", "monitorNewReleases", "monitorAllScenes"];

function open(chosen: (mode: MissingEntryMode | null) => void) {
  render(
    <MissingEntryDialog choice={missingEntryChoice({ modes: EVERY_MODE })} onChoose={chosen} />,
  );
}

test("offers one row per mode the instance named, and a way out", () => {
  open(() => undefined);

  expect(screen.getAllByRole("menuitem").map((row) => row.textContent)).toEqual([
    "Track onlyWhisparr will then list every scene it knows of. " +
      "Nothing is monitored or downloaded until you say so.",
    "New releases onlyWhisparr excludes every scene released before now. " +
      "Switching to All scenes later does not bring them back.",
    "All scenes",
    "Cancel",
  ]);
});

test("answers a row that marks nothing straight away", async () => {
  const user = userEvent.setup();
  const answers: (MissingEntryMode | null)[] = [];
  open((mode) => answers.push(mode));

  await user.click(screen.getByRole("menuitem", { name: /^New releases only/ }));

  expect(answers).toEqual(["monitorNewReleases"]);
});

test("answers the back-catalogue row only once the confirmation is accepted", async () => {
  const user = userEvent.setup();
  const answers: (MissingEntryMode | null)[] = [];
  open((mode) => answers.push(mode));

  await user.click(screen.getByRole("menuitem", { name: "All scenes" }));

  expect(answers, "nothing is answered while the confirmation stands").toEqual([]);
  const confirmation = screen.getByRole("dialog", { name: "All scenes" });
  expect(confirmation.textContent).toContain(
    "Narrowing the scope back to new releases only does not undo this",
  );

  await user.click(within(confirmation).getByRole("button", { name: "All scenes" }));

  expect(answers).toEqual(["monitorAllScenes"]);
});
