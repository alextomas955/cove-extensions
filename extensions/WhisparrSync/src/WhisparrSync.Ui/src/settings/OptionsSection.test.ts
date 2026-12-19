// @vitest-environment jsdom
import { createElement } from "react";
import { afterEach, expect, test, vi } from "vitest";
import { cleanup, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { OptionsSection, type OptionsSectionProps } from "./OptionsSection";

function section(overrides: Partial<OptionsSectionProps> = {}) {
  return createElement(OptionsSection, {
    connectionAddress: "http://whisparr:6969",
    connectionControls: createElement("p", null, "the connection controls"),
    webhookAddress: "http://cove:5073/api/extensions/whisparrsync/callback",
    webhookForm: createElement("p", null, "the webhook form"),
    folders: null,
    storedBehavior: "add",
    storedLinkAfterScan: false,
    behavior: "add",
    onBehaviorChange: () => undefined,
    linkAfterScan: false,
    onLinkAfterScan: () => undefined,
    ...overrides,
  });
}

// Each row is a button named by its title and its one-line summary.
const rows = () => screen.getAllByRole("button").map((row) => row.textContent);

afterEach(cleanup);

test("each closed row names its setting and shows what is stored", () => {
  render(section({ storedLinkAfterScan: true }));

  expect(screen.getByRole("heading", { name: "Options" })).toBeDefined();
  expect(rows()).toEqual([
    "Connectionhttp://whisparr:6969",
    "Import webhookhttp://cove:5073/api/extensions/whisparrsync/callback",
    "Imports and scansKeep both files. New files are linked after each scan.",
  ]);
  expect(screen.queryByText("the connection controls")).toBeNull();
});

test("a row whose controls are drawn elsewhere is left out", () => {
  render(section({ connectionControls: null, webhookForm: null, storedBehavior: "replace" }));

  expect(rows()).toEqual([
    "Imports and scansKeep only the new file. New files are not linked after a scan.",
  ]);
});

test("opening a row draws the controls handed to it", async () => {
  render(section());

  await userEvent.click(screen.getByRole("button", { name: /^Import webhook/ }));

  expect(screen.getByText("the webhook form")).toBeDefined();
});

test("each replacement choice states what it does to the file Cove holds, and choosing one reports it", async () => {
  const chosen = vi.fn();
  render(section({ onBehaviorChange: chosen }));
  await userEvent.click(screen.getByRole("button", { name: /^Imports and scans/ }));

  // A visible label names the choice, and it is no heading that would outrank the row's title.
  expect(screen.getByRole("radiogroup", { name: "When Whisparr replaces a file" })).toBeDefined();
  expect(screen.queryByRole("heading", { name: "When Whisparr replaces a file" })).toBeNull();

  const keepBoth = screen.getByRole<HTMLInputElement>("radio", {
    name: "Keep both files",
    description:
      "The scene lists both files until Cove's next scan finds the old one gone. Cove removes nothing from disk.",
  });
  const keepNew = screen.getByRole<HTMLInputElement>("radio", {
    name: "Keep only the new file",
    description:
      "The new file replaces the old one in the scene. The old file stays on disk for Whisparr to remove.",
  });
  expect([keepBoth.checked, keepNew.checked]).toEqual([true, false]);

  await userEvent.click(keepNew);
  expect(chosen).toHaveBeenCalledExactlyOnceWith("replace");
});

test("the choice to link what each scan adds shows the stored choice, and flipping it reports the new state", async () => {
  const chosen = vi.fn();
  render(section({ linkAfterScan: true, onLinkAfterScan: chosen }));
  await userEvent.click(screen.getByRole("button", { name: /^Imports and scans/ }));

  const choice = screen.getByRole<HTMLButtonElement>("switch", {
    name: "Link new files after each Cove scan",
  });
  expect(choice.getAttribute("aria-checked")).toBe("true");
  expect(
    screen.getByText(
      "Cove links each new file to its scene in Whisparr, if Whisparr has that scene. A file you identify later is linked when you identify it.",
    ),
  ).toBeDefined();

  await userEvent.click(choice);

  expect(chosen).toHaveBeenCalledExactlyOnceWith(false);
});
