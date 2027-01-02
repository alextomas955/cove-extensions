// @vitest-environment jsdom

import { test, expect } from "vitest";
import { createElement } from "react";
import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { withQueryClient } from "@cove-extensions/ui-shared/testQueryClient";
import { onRoute } from "../common/lib/testHost";
import { someOptions } from "./testOptions";
import type { RenameLibraryBanner } from "./renameLibraryBanner";
import { RunAutomationSection } from "./RunAutomationSection";
import { useRenameLibrary } from "./useRenameLibrary";

const ignored = () => undefined;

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
        runStartedAt: 0,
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

function SectionAndAnotherStart() {
  const { renamingLibrary, runLibraryFeedback, renameLibrary, runStartedAt } =
    useRenameLibrary(ignored);
  return [
    createElement("button", { key: "start", onClick: renameLibrary }, "Start elsewhere"),
    createElement(RunAutomationSection, {
      key: "card",
      options: someOptions(),
      set: ignored,
      dirty: false,
      renamingLibrary,
      runLibraryFeedback,
      runStartedAt,
      onDryRun: ignored,
      onRenameAll: renameLibrary,
    }),
  ];
}

// The dry run starts one too, outside this card.
test("a new run takes away what an earlier undo did, wherever it was started", async () => {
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
  onRoute("POST", "renamer-library", { jobId: "job-under-test", runId: "run-under-test" });
  onRoute("GET", "/api/jobs/job-under-test", { status: "running", progress: 0.5 });
  const user = userEvent.setup();
  render(withQueryClient(createElement(SectionAndAnotherStart)));
  await user.click(await screen.findByRole("button", { name: /Undo last rename/ }));
  await user.click(await screen.findByRole("button", { name: /^Undo \d+ rename/ }));
  await screen.findByText("4 files moved back.");

  await user.click(screen.getByRole("button", { name: "Start elsewhere" }));

  await waitFor(() => expect(screen.queryByText("4 files moved back.")).toBeNull());
});
