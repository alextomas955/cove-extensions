// @vitest-environment jsdom

import { test, expect } from "vitest";
import { createElement } from "react";
import { render, screen } from "@testing-library/react";

import { someOptions } from "./testOptions";
import type { RenameLibraryBanner } from "./renameLibraryBannerLogic";
import { RunAutomationSection } from "./RunAutomationSection";

function showBanner(runLibraryFeedback: RenameLibraryBanner) {
  render(
    createElement(RunAutomationSection, {
      options: someOptions(),
      set: () => undefined,
      dirty: false,
      renamingLibrary: false,
      runLibraryFeedback,
      onDryRun: () => undefined,
      onRenameAll: () => undefined,
    }),
  );
}

test("a run with failed files offers the way to undo the renamed ones, without a check mark", () => {
  showBanner({ kind: "error", text: "2 files renamed, 1 failed.", offersUndo: true });

  expect(screen.getByRole("status").textContent).toContain("2 files renamed, 1 failed.");
  expect(screen.getByRole("button", { name: "Undo last rename" })).toBeTruthy();
  expect(screen.queryByText(/✓/)).toBeNull();
});

test("a run that renamed nothing has a check mark and no Undo", () => {
  showBanner({ kind: "success", text: "Nothing needed renaming.", offersUndo: false });

  expect(screen.getByText(/✓ Nothing needed renaming/)).toBeTruthy();
  expect(screen.queryByRole("button", { name: "Undo last rename" })).toBeNull();
});
