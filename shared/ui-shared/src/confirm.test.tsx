// @vitest-environment jsdom
import { act, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { expect, test } from "vitest";

import { askToConfirm } from "./confirm";

test.each([
  ["Rename", true],
  ["Cancel", false],
])("%s answers %s and takes the dialog away", async (button, answer) => {
  const user = userEvent.setup();
  let asked: Promise<boolean> | undefined;
  await act(async () => {
    asked = askToConfirm({
      title: "Rename 1 selected item?",
      message: "raw.mkv",
      confirmLabel: "Rename",
      destructive: false,
    });
    await Promise.resolve();
  });

  expect(screen.getByRole("dialog", { name: "Rename 1 selected item?" }).textContent).toContain(
    "raw.mkv",
  );
  await user.click(screen.getByRole("button", { name: button }));

  expect(await asked).toBe(answer);
  expect(screen.queryByRole("dialog")).toBeNull();
});
