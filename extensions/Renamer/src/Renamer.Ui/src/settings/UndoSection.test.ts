// @vitest-environment jsdom
// An undo cannot be repeated, so an unknown outcome must never read as a success.
import { test, expect, beforeEach } from "vitest";
import { createElement } from "react";
import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { createTestQueryClient, withQueryClient } from "@cove-extensions/ui-shared/testQueryClient";
import type { LastBatchSummary, UndoResult } from "../wire";
import { callsTo, errorAnswer, onRoute, truncatedAnswer } from "../common/lib/testHost";
import { UndoSection } from "./UndoSection";

// Opened just now, so that it is not expired.
function batch(count: number, remainingCount: number): LastBatchSummary {
  return {
    hasBatch: true,
    count,
    remainingCount,
    unrestorableCount: 0,
    writtenAtUtcTicks: Date.now() * 10000 + 621355968000000000,
    // A week from now, in .NET ticks.
    expiresAtUtcTicks: (Date.now() + 604_800_000) * 10000 + 621355968000000000,
    consumed: remainingCount === 0,
  };
}

const ALL_RESTORED: UndoResult = {
  undone: 4,
  failedCount: 0,
  failedSample: [],
  skippedCount: 0,
  skippedSample: [],
  warningCount: 0,
  warningSample: [],
};

type Failure = ReturnType<typeof errorAnswer>;

function serveUndo(
  outcome: () => UndoResult | Failure | Promise<never>,
  after: LastBatchSummary | Failure = batch(4, 0),
): void {
  onRoute("POST", "undo", () => {
    onRoute("GET", "last-batch", after);
    return outcome();
  });
}

const VERDICT = /moved back|Couldn't confirm the undo|Couldn't undo/;

async function undoAndReadFeedback(): Promise<string> {
  const user = userEvent.setup();
  const { container } = render(withQueryClient(createElement(UndoSection)));

  await user.click(await screen.findByRole("button", { name: /Undo last rename/ }));
  await user.click(await screen.findByRole("button", { name: /^Undo \d+ rename/ }));
  // The verdict spans several elements.
  await waitFor(() => expect(container.textContent).toMatch(VERDICT));

  return container.textContent;
}

beforeEach(() => {
  onRoute("GET", "last-batch", batch(4, 4));
  serveUndo(() => ALL_RESTORED);
});

// The server may have moved files back in each of these. The unreadable reply is a real 200,
// because that is what the generated client meets.
test.each<[string, () => Failure | Promise<never>]>([
  ["a dropped connection", () => Promise.reject(new TypeError("Failed to fetch"))],
  ["a reply that would not parse", () => truncatedAnswer()],
  ["a server that failed part way", () => errorAnswer(500, "boom")],
])("an undo lost to %s is not reported as a completed undo", async (_case, failure) => {
  serveUndo(failure);
  const text = await undoAndReadFeedback();

  expect(text).not.toContain("moved back");
  expect(text).toMatch(/couldn't confirm/i);
  expect(text).not.toMatch(/nothing was changed/i);
  expect(text).toMatch(/check the last rename before you try again/);
});

test("a refusal the server answered still reads as a failure that changed nothing", async () => {
  // The undo's only refusal, decided before it moves a file.
  serveUndo(() => errorAnswer(403, "forbidden"));
  const text = await undoAndReadFeedback();

  expect(text).toMatch(/couldn't undo/i);
  expect(text).toMatch(/nothing was changed/i);
});

test("a clean undo still reports the restore it performed, and leaves nothing to undo", async () => {
  const text = await undoAndReadFeedback();

  expect(text).not.toMatch(/couldn't/i);
  expect(text).toContain("4 files moved back.");
  // From the summary read after the undo.
  expect(text).toContain("No rename to undo.");
  expect(screen.queryByRole("button", { name: /Undo last rename/ })).toBeNull();
});

test("a partial undo leaves the line offering only what is still to restore", async () => {
  serveUndo(
    () => ({
      ...ALL_RESTORED,
      undone: 3,
      failedCount: 1,
      failedSample: [
        {
          fileId: 7,
          oldPath: "/library/old.mp4",
          newPath: "/library/new.mp4",
          reason: "the file is open in another program",
        },
      ],
    }),
    batch(4, 1),
  );

  const text = await undoAndReadFeedback();

  expect(text).toContain(
    "3 files moved back, but 1 couldn't: the file is open in another program.",
  );
  expect(text).toContain("3 of 4 restored · 1 remaining");
  // The confirmation counts what is left, not the four the batch started with.
  await userEvent.setup().click(screen.getByRole("button", { name: /Undo last rename/ }));
  expect(await screen.findByRole("button", { name: "Undo 1 rename" })).toBeTruthy();
  expect(
    screen.getByText(
      "This moves 1 file back to its original name and folder. You can't reverse this.",
    ),
  ).toBeTruthy();
});

test("the line is re-read when it mounts, not served from the cache", async () => {
  // A rename from a library page or an auto-rename cannot invalidate this query. One client stands
  // for Cove's across both mounts.
  const client = createTestQueryClient();

  const first = render(withQueryClient(createElement(UndoSection), client));
  await screen.findByRole("button", { name: /Undo last rename/ });
  expect(callsTo("GET", "last-batch")).toHaveLength(1);

  first.unmount();
  onRoute("GET", "last-batch", batch(9, 9));

  render(withQueryClient(createElement(UndoSection), client));

  await waitFor(() => expect(screen.getByText(/Last rename: 9 files ·/)).toBeTruthy());
  expect(callsTo("GET", "last-batch")).toHaveLength(2);
});

test("an undo whose summary re-read fails still reports what the undo did", async () => {
  serveUndo(() => ALL_RESTORED, errorAnswer(503));
  const text = await undoAndReadFeedback();

  expect(text).toContain("4 files moved back.");
  expect(text).toContain("Couldn't check for a recent rename");
});
