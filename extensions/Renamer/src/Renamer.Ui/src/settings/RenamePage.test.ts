// @vitest-environment jsdom

import { test, expect, vi, beforeEach } from "vitest";
import { createElement } from "react";
import { act, render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { createTestQueryClient, withQueryClient } from "@cove-extensions/ui-shared/testQueryClient";
import type { UseRenamePreview } from "./useRenamePreview";
import type { LibraryPathsState } from "./options";
import { callsTo, errorAnswer, onRoute } from "../common/lib/testHost";
import { optionsView, serveOptions, someOptions } from "./testOptions";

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
    runStartedAt: 0,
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
    says: (text: string) => waitFor(() => expect(container.textContent).toContain(text)),
  };
}

beforeEach(() => serveOptions());

test("a failed first load shows the error and a Retry that loads again, not a spinner", async () => {
  onRoute("GET", "options", errorAnswer(503));
  const user = userEvent.setup();
  const { container } = render(withQueryClient(createElement(RenamePage)));

  await waitFor(() => expect(container.textContent).toContain("503"));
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

  await view.says("Couldn't refresh your saved settings");
  expect(view.template().value).toBe("$studio - $title");
});

test("the cards stand in the order in which they are used", async () => {
  const cards = [
    "Filename & folder",
    "Run & automation",
    "What gets renamed",
    "Token settings",
    "Destination routing",
    "Advanced",
  ];
  await renderPage();

  // The smaller cards inside them have a heading of the same level.
  const headings = screen.getAllByRole("heading", { level: 3 }).map((h) => h.textContent);
  expect(headings.filter((heading) => cards.includes(heading))).toEqual(cards);
});

test.each([
  ["no library path", "", "Leave it empty to keep each file in its folder."],
  ["a library path", "/media", "Leave it empty to move files directly into the library path."],
])("with %s chosen, the folder template says what an empty one does", async (_case, root, says) => {
  serveOptions(optionsView({ options: { ...someOptions(), folderRoot: root } }));
  const view = await renderPage();

  expect(view.text()).toContain(says);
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
  expect(view.text()).toContain("Defaults not saved yet");
  expect(view.text()).toContain("couldn't be read, so this page shows the defaults");
  expect(view.text()).not.toContain("Unsaved changes");
  expect(view.discardButton()).toBeNull();
});

test("saving the recovered defaults stores them and retires the recovery notice", async () => {
  serveOptions(optionsView({ unreadable: true }));
  const view = await renderPage();

  await view.save();

  expect(callsTo("PUT", "options"), "the recovered defaults were never written").toHaveLength(1);
  await waitFor(() => expect(view.text()).toContain("Settings saved."));
  expect(view.text()).not.toContain("Defaults not saved yet");
  expect(view.text()).not.toContain("couldn't be read, so this page shows the defaults");
});

test.each(["pendingNameMigration" as const, "pendingDestinationMigration" as const])(
  "a document awaiting %s refuses the save and the bar says so",
  async (pending) => {
    // The unreadable document alone would offer a Save.
    serveOptions(optionsView({ [pending]: true, unreadable: true }));
    const view = await renderPage();

    expect(view.text()).toContain("Saving is paused");
    expect(view.text()).toContain("See the message at the top of this page.");
    expect(view.saveButton()?.disabled, "Save is offered where the endpoint refuses it").toBe(true);

    await view.edit("$studio");

    expect(view.saveButton()?.disabled, "Save is offered where the endpoint refuses it").toBe(true);
    expect(view.text()).toContain("Saving is paused");
    expect(callsTo("PUT", "options")).toEqual([]);
  },
);

test("a pending conversion says why saving is off and whose move it is", async () => {
  serveOptions(optionsView({ pendingNameMigration: true }));
  const view = await renderPage();

  expect(view.text()).toContain("Restart Cove, then reload this page.");
  expect(view.text()).toContain("Your tag and performer rules need a one-time conversion");
  expect(view.text()).toContain("You can't save until then");
});

test("a pending destination conversion says what unblocks it, which is not a restart alone", async () => {
  serveOptions(optionsView({ pendingDestinationMigration: true }));
  const view = await renderPage();

  expect(view.text()).toContain("Your destination folders need a one-time conversion");
  expect(view.text()).toContain("You can't save until then");
  // A restart alone does not finish this conversion, because it needs a library path to put the
  // folder under.
  expect(view.text()).toContain(
    "Make sure Cove has a library path, restart Cove, then reload this page.",
  );
  expect(view.text()).not.toContain("tag and performer rules need");
});

test("a converted install is told none of that", async () => {
  const view = await renderPage();

  expect(view.text()).not.toContain("You can't save until then");
  expect(view.text()).not.toContain("one-time conversion");
});

test("a failed save keeps the edit on screen and offers Save again", async () => {
  const view = await renderPage();

  await view.edit("$studio - $title");
  onRoute("PUT", "options", errorAnswer(503));
  await view.save();

  await waitFor(() => expect(view.text()).toContain("Couldn't save settings"));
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
  await waitFor(() => expect(view.text()).toContain("Settings saved."));

  await view.edit("$studio - $date");

  expect(view.text()).not.toContain("Settings saved.");
  expect(view.text()).toContain("Unsaved changes");
  expect(view.saveButton()?.disabled, "Save is not available").toBe(false);
});
