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
    storedPerformers: "inScenesYouOwn",
    performers: "inScenesYouOwn",
    onPerformersChange: () => undefined,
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
    "Imports and scansKeep both files. New files are linked after each scan. Performers in scenes you own are listed in Whisparr.",
  ]);
  expect(screen.queryByText("the connection controls")).toBeNull();
});

test("a row whose controls are drawn elsewhere is left out", () => {
  render(
    section({
      connectionControls: null,
      webhookForm: null,
      storedBehavior: "replace",
      storedPerformers: "hiddenByWhisparr",
    }),
  );

  expect(rows()).toEqual([
    "Imports and scansKeep only the new file. New files are not linked after a scan. Performers are left hidden in Whisparr.",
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
      "The scene holds both files and plays the file it played before. If Whisparr deletes the old file, the scene plays the new one.",
  });
  const keepNew = screen.getByRole<HTMLInputElement>("radio", {
    name: "Keep only the new file",
    description:
      "The scene holds and plays only the new file. If Cove linked the old file, it stays in your library folder.",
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

test("each performer choice states which performers Whisparr lists, and choosing one reports it", async () => {
  const chosen = vi.fn();
  render(section({ performers: "inScenesYouOwn", onPerformersChange: chosen }));
  await userEvent.click(screen.getByRole("button", { name: /^Imports and scans/ }));

  expect(screen.getByRole("radiogroup", { name: "Performers in Whisparr" })).toBeDefined();
  const owned = screen.getByRole<HTMLInputElement>("radio", {
    name: "Performers in scenes you own",
    description:
      "Whisparr lists the performers in a scene you have once Cove links it or Whisparr imports it.",
  });
  const every = screen.getByRole<HTMLInputElement>("radio", {
    name: "Every performer in their scenes",
    description:
      "Whisparr lists every performer in the scenes of each studio or performer Cove links, and in each scene Whisparr imports.",
  });
  const hidden = screen.getByRole<HTMLInputElement>("radio", {
    name: "Leave hidden",
    description: "Whisparr lists only the performers you add or monitor.",
  });
  expect([owned.checked, every.checked, hidden.checked]).toEqual([true, false, false]);
  expect(
    screen.getByText(
      "Performers that Cove lists are not monitored, so Whisparr downloads nothing for them. If you hide one of them in Whisparr, it stays hidden.",
    ),
  ).toBeDefined();

  await userEvent.click(every);
  expect(chosen).toHaveBeenCalledExactlyOnceWith("inEveryScene");
});
