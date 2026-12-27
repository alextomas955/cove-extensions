// @vitest-environment jsdom

import { test, expect, vi, beforeEach } from "vitest";
import { createElement } from "react";
import { act, render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { createTestQueryClient, withQueryClient } from "@cove-extensions/ui-shared/testQueryClient";
import type { UseRenamePreview } from "./useRenamePreview";
import type { LibraryPathsState } from "./options";
import { callsTo, errorAnswer, onRoute } from "../common/lib/testHost";
import { optionsView, serveOptions } from "./testOptions";

// These also read from Cove, and have tests of their own.
vi.mock("./useRenamePreview", () => ({
  useRenamePreview: (): UseRenamePreview => ({ preview: null, previewError: false }),
}));
vi.mock("./useLibraryPaths", () => ({
  useLibraryPaths: (): LibraryPathsState => ({ paths: [], loading: false, failed: false }),
}));
vi.mock("./useOrphanedRules", () => ({
  useOrphanedRules: () => ({ studios: new Set<number>(), tags: new Set<number>() }),
}));
vi.mock("./UndoSection", () => ({ UndoSection: () => null }));
vi.mock("./useRenameLibrary", () => ({
  useRenameLibrary: () => ({
    renamingLibrary: false,
    runLibraryFeedback: null,
    renameProgress: null,
    renameLibrary: () => undefined,
  }),
}));
vi.mock("./dry-run/DryRunModal", () => ({ DryRunModal: () => null }));

const { RenamePage } = await import("./RenamePage");

async function renderPage(queryClient = createTestQueryClient()) {
  const user = userEvent.setup();
  const { container } = render(withQueryClient(createElement(RenamePage), queryClient));
  const template = await screen.findByLabelText("Filename template");

  return {
    user,
    text: () => container.textContent,
    saveButton: () => screen.queryByRole<HTMLButtonElement>("button", { name: "Save changes" }),
    discardButton: () => screen.queryByRole("button", { name: "Discard" }),
    template: () => screen.getByLabelText<HTMLInputElement>("Filename template"),
    edit: (value: string) => user.clear(template).then(() => user.type(template, value)),
    save: () => user.click(screen.getByRole("button", { name: "Save changes" })),
    says: (text: string) =>
      waitFor(() => {
        expect(container.textContent).toContain(text);
      }),
  };
}

beforeEach(() => {
  serveOptions();
});

test("a failed first load shows the error and a Retry that loads again, not a spinner", async () => {
  onRoute("GET", "options", errorAnswer(503));
  const user = userEvent.setup();
  const { container } = render(withQueryClient(createElement(RenamePage)));

  await waitFor(() => {
    expect(container.textContent).toContain("503");
  });
  expect(container.textContent).not.toContain("Loading settings");

  serveOptions();
  await user.click(screen.getByRole("button", { name: "Retry" }));

  expect(await screen.findByLabelText("Filename template")).toBeTruthy();
});

test("a later read that fails keeps the settings and the edits on screen and says so", async () => {
  const queryClient = createTestQueryClient();
  const view = await renderPage(queryClient);
  await view.edit("$studio - $title");

  onRoute("GET", "options", errorAnswer(503));
  await act(() => queryClient.invalidateQueries());

  await view.says("Couldn't re-read your saved settings");
  expect(view.template().value).toBe("$studio - $title");
});

test("a settled page with nothing to save shows no save bar", async () => {
  const view = await renderPage();

  expect(view.saveButton()).toBeNull();
});

test("unsaved edits put the save bar on screen", async () => {
  const view = await renderPage();

  await view.edit("$studio - $title");

  expect(view.saveButton()).not.toBeNull();
  expect(view.text()).toContain("Unsaved changes");
});

test("the save bar steps aside while the dry run is open, even with unsaved edits", async () => {
  // The bar has the same z-index as the dialog and comes later, so it would cover it.
  const view = await renderPage();
  await view.edit("$studio - $title");
  expect(view.saveButton()).not.toBeNull();

  await view.user.click(screen.getByRole("button", { name: "Dry run" }));

  expect(view.saveButton()).toBeNull();
  expect(view.text()).not.toContain("Unsaved changes");
});

test("an unreadable stored document offers Save with no edit, and says why", async () => {
  serveOptions(optionsView({ unreadable: true }));
  const view = await renderPage();

  expect(view.saveButton()).not.toBeNull();
  expect(view.saveButton()?.disabled, "Save is not available").toBe(false);
  expect(view.text()).toContain("Recovered settings not stored yet");
  expect(view.text()).not.toContain("Unsaved changes");
  expect(view.discardButton()).toBeNull();
});

test("saving the recovered defaults stores them and retires the recovery notice", async () => {
  serveOptions(optionsView({ unreadable: true }));
  const view = await renderPage();

  await view.save();

  expect(callsTo("PUT", "options"), "the recovered defaults were never written").toHaveLength(1);
  await waitFor(() => {
    expect(view.text()).toContain("Settings saved.");
  });
  expect(view.text()).not.toContain("Recovered settings not stored yet");
  expect(view.text()).not.toContain("couldn't be read and have been reset");
});

test.each([
  ["pendingNameMigration" as const, "tag and performer rules"],
  ["pendingDestinationMigration" as const, "destination folders"],
])("a document awaiting %s refuses the save and the bar says so", async (pending, subject) => {
  // The unreadable document alone would offer a Save.
  serveOptions(optionsView({ [pending]: true, unreadable: true }));
  const view = await renderPage();

  expect(view.text()).toContain("Saving is paused");
  expect(view.text()).toContain(subject);
  expect(view.saveButton()?.disabled, "Save is offered where the endpoint refuses it").toBe(true);

  await view.edit("$studio");

  expect(view.saveButton()?.disabled, "Save is offered where the endpoint refuses it").toBe(true);
  expect(view.text()).toContain("Saving is paused");
  expect(callsTo("PUT", "options")).toEqual([]);
});

test("a pending conversion says why saving is off and whose move it is", async () => {
  serveOptions(optionsView({ pendingNameMigration: true }));
  const view = await renderPage();

  expect(view.text()).toContain("still stored by name");
  expect(view.text()).toContain("waiting for a one-time conversion that runs when Cove starts");
  expect(view.text()).toContain("Saving is disabled until then");
  expect(view.text()).toContain("Restart Cove, then reload this page.");
});

test("a pending destination conversion says what unblocks it, which is not a restart alone", async () => {
  serveOptions(optionsView({ pendingDestinationMigration: true }));
  const view = await renderPage();

  expect(view.text()).toContain("still stored as plain paths");
  expect(view.text()).toContain("Saving is disabled until then");
  // A restart alone does not finish this conversion, because it needs a library path to put the
  // folder under.
  expect(view.text()).toContain("needs at least one library path configured in Cove");
  expect(view.text()).toContain("then restart Cove and reload this page");
  expect(view.text()).not.toContain("still stored by name");
});

test("a converted install is told none of that", async () => {
  const view = await renderPage();

  expect(view.text()).not.toContain("Saving is disabled");
  expect(view.text()).not.toContain("still stored by name");
  expect(view.text()).not.toContain("still stored as plain paths");
});

test("a failed save keeps the edit on screen and offers Save again", async () => {
  const view = await renderPage();

  await view.edit("$studio - $title");
  onRoute("PUT", "options", errorAnswer(503));
  await view.save();

  await waitFor(() => {
    expect(view.text()).toContain("Couldn't save settings");
  });
  expect(screen.getByLabelText<HTMLInputElement>("Filename template").value).toBe(
    "$studio - $title",
  );
  expect(view.saveButton()?.disabled, "Save is not available").toBe(false);
});

test("a save that landed is reported with no Discard or Save beside it", async () => {
  const view = await renderPage();

  await view.edit("$studio - $title");
  await view.save();
  await view.says("Settings saved.");

  expect(view.discardButton()).toBeNull();
  expect(view.saveButton()).toBeNull();
});

test("an edit made while a save is in flight is not reported as saved", async () => {
  // The report of a save and a newer edit can hold at once.
  const view = await renderPage();

  await view.edit("$studio - $title");
  await view.save();
  await waitFor(() => {
    expect(view.text()).toContain("Settings saved.");
  });

  await view.edit("$studio - $date");

  expect(view.text()).not.toContain("Settings saved.");
  expect(view.text()).toContain("Unsaved changes");
  expect(view.saveButton()?.disabled, "Save is not available").toBe(false);
});
