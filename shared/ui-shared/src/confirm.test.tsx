// @vitest-environment jsdom
import { act, screen, waitFor } from "@testing-library/react";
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

test("the button that was pressed gets the focus back once Cove enables it", async () => {
  const pressed = document.createElement("button");
  document.body.append(pressed);
  pressed.focus();
  const opener = document.activeElement;
  // As Cove does while the handler runs. jsdom leaves the focus on a disabled button.
  pressed.disabled = true;
  pressed.blur();
  let asked: Promise<boolean> | undefined;
  await act(async () => {
    asked = askToConfirm(
      { title: "Rename?", message: "", confirmLabel: "Rename", destructive: false },
      opener,
    );
    await Promise.resolve();
  });

  await userEvent.click(screen.getByRole("button", { name: "Cancel" }));
  await asked;
  pressed.disabled = false;

  await waitFor(() => expect(document.activeElement).toBe(pressed));
  pressed.remove();
});

test("going to another page cancels", async () => {
  let asked: Promise<boolean> | undefined;
  await act(async () => {
    asked = askToConfirm({
      title: "Rename?",
      message: "",
      confirmLabel: "Rename",
      destructive: false,
    });
    await Promise.resolve();
  });

  act(() => {
    window.dispatchEvent(new PopStateEvent("popstate"));
  });

  expect(await asked).toBe(false);
  expect(screen.queryByRole("dialog")).toBeNull();
});
