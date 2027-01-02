// @vitest-environment jsdom

import { test, expect } from "vitest";
import { createElement } from "react";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { withQueryClient } from "@cove-extensions/ui-shared/testQueryClient";
import { onRoute } from "../common/lib/testHost";
import { someOptions } from "./testOptions";
import type { RenameLibraryBanner } from "./renameLibraryBanner";
import { RunAutomationSection } from "./RunAutomationSection";

async function showBanner(runLibraryFeedback: RenameLibraryBanner) {
  onRoute("GET", "last-batch", {
    hasBatch: false,
    count: 0,
    remainingCount: 0,
    unrestorableCount: 0,
    writtenAtUtcTicks: 0,
    expiresAtUtcTicks: 0,
    consumed: false,
  });
  const { container } = render(
    withQueryClient(
      createElement(RunAutomationSection, {
        options: someOptions(),
        set: () => undefined,
        dirty: false,
        renamingLibrary: false,
        runLibraryFeedback,
        onDryRun: () => undefined,
        onRenameAll: () => undefined,
      }),
    ),
  );
  await screen.findByText("No rename to undo.");
  return container.textContent;
}

test("a run with failed files has no check mark", async () => {
  const text = await showBanner({ kind: "error", text: "2 files renamed, 1 failed." });

  expect(text).toContain("2 files renamed, 1 failed.");
  expect(text).not.toContain("✓");
});

test("the undo line stands right under the result of the run, and auto-rename comes last", async () => {
  const text = await showBanner({ kind: "success", text: "Nothing needed renaming." });

  expect(text).toMatch(
    /Rename all files✓ Nothing needed renaming\.No rename to undo\.Auto-rename on update/,
  );
});

test("a new run takes away what an earlier undo did", async () => {
  const ticks = Date.now() * 10000 + 621355968000000000;
  onRoute("GET", "last-batch", {
    hasBatch: true,
    count: 4,
    remainingCount: 4,
    unrestorableCount: 0,
    writtenAtUtcTicks: ticks,
    expiresAtUtcTicks: ticks + 6_048_000_000_000,
    consumed: false,
  });
  onRoute("POST", "undo", {
    undone: 4,
    failedCount: 0,
    failedSample: [],
    skippedCount: 0,
    skippedSample: [],
    warningCount: 0,
    warningSample: [],
  });
  const user = userEvent.setup();
  render(
    withQueryClient(
      createElement(RunAutomationSection, {
        options: someOptions(),
        set: () => undefined,
        dirty: false,
        renamingLibrary: false,
        runLibraryFeedback: null,
        onDryRun: () => undefined,
        onRenameAll: () => undefined,
      }),
    ),
  );
  await user.click(await screen.findByRole("button", { name: /Undo last rename/ }));
  await user.click(await screen.findByRole("button", { name: /^Undo \d+ rename/ }));
  await screen.findByText("4 files moved back.");

  await user.click(screen.getByRole("button", { name: "Rename all files" }));
  await user.click(screen.getAllByRole("button", { name: "Rename all files" }).at(-1)!);

  expect(screen.queryByText("4 files moved back.")).toBeNull();
});
