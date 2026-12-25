// @vitest-environment jsdom
import { createElement } from "react";
import { afterEach, expect, test, vi } from "vitest";
import { cleanup, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { SettingsCard, type SettingsCardProps } from "./SettingsCard";

function card(overrides: Partial<SettingsCardProps> = {}) {
  return createElement(SettingsCard, {
    behavior: "add",
    onBehaviorChange: () => undefined,
    linkAfterScan: false,
    onLinkAfterScan: () => undefined,
    performers: "inScenesYouOwn",
    onPerformersChange: () => undefined,
    ...overrides,
  });
}

afterEach(cleanup);

test("each replacement choice says what the scene plays, and choosing one reports it", async () => {
  const chosen = vi.fn();
  render(card({ onBehaviorChange: chosen }));

  expect(screen.getByRole("radiogroup", { name: "When Whisparr replaces a file" })).toBeDefined();
  const keepBoth = screen.getByRole<HTMLInputElement>("radio", {
    name: "Keep both files",
    description:
      "The scene plays the old file. If Whisparr deletes it, the scene plays the new one.",
  });
  const keepNew = screen.getByRole<HTMLInputElement>("radio", {
    name: "Keep only the new file",
    description:
      "The scene plays the new file. An old file that Cove linked stays in your library folder.",
  });
  expect([keepBoth.checked, keepNew.checked]).toEqual([true, false]);

  await userEvent.click(keepNew);
  expect(chosen).toHaveBeenCalledExactlyOnceWith("replace");
});

test("the scan choice is a switch with its own name and help, and flipping it reports the new state", async () => {
  const chosen = vi.fn();
  render(card({ linkAfterScan: true, onLinkAfterScan: chosen }));

  const choice = screen.getByRole("switch", {
    name: "Link new files after each Cove scan",
    description:
      "Whisparr then shows that you have the scene. Scenes that Whisparr does not have are left out.",
  });
  expect(choice.getAttribute("aria-checked")).toBe("true");

  await userEvent.click(choice);
  expect(chosen).toHaveBeenCalledExactlyOnceWith(false);
});

test("the performer choices share one help text, and choosing one reports it", async () => {
  const chosen = vi.fn();
  render(card({ onPerformersChange: chosen }));

  expect(
    screen.getByRole("radiogroup", {
      name: "Performers shown in Whisparr",
      description:
        "Showing a performer downloads nothing. If you hide one that Cove showed, it stays hidden.",
    }),
  ).toBeDefined();
  const radio = (name: string, description: string) =>
    screen.getByRole<HTMLInputElement>("radio", { name, description });
  expect(
    radio(
      "Performers in scenes you have",
      "Shown once Cove links the scene or Whisparr imports it.",
    ).checked,
  ).toBe(true);
  expect(
    radio("Only performers you add yourself", "Performers already shown stay shown.").checked,
  ).toBe(false);

  await userEvent.click(
    radio(
      "Every performer in the scenes of linked studios and performers",
      "Also in scenes you do not have.",
    ),
  );
  expect(chosen).toHaveBeenCalledExactlyOnceWith("inEveryScene");
});
