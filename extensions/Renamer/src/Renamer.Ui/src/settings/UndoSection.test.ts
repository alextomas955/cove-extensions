// @vitest-environment jsdom
// What the panel says after an undo whose outcome nobody knows. `/undo` cannot be repeated, so a
// transport failure, where the server may have restored all, part or none of the batch, must never
// read as a confident success. The host's own fetch is the one stand-in.
import { test, expect, beforeEach } from "vitest";
import { createElement } from "react";
import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { createTestQueryClient, withQueryClient } from "@cove-extensions/ui-shared/testQueryClient";
import type { LastBatchSummary, UndoResult } from "../wire";
import { callsTo, errorAnswer, onRoute, truncatedAnswer } from "../common/lib/testHost";
import { UndoSection } from "./UndoSection";

// What a summary read answers. The server states all three counters; nothing here derives one from
// the others. Written just now, so the panel offers the button rather than an expired line.
function batch(count: number, remainingCount: number): LastBatchSummary {
  return {
    hasBatch: true,
    count,
    remainingCount,
    unrestorableCount: 0,
    writtenAtUtcTicks: Date.now() * 10000 + 621355968000000000,
    // A week out, as the server states it: the panel prints this and derives nothing.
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

// Ends the undo with `outcome`, and answers each summary read from then on with `after`.
function serveUndo(
  outcome: () => UndoResult | Failure | Promise<never>,
  after: LastBatchSummary | Failure = batch(4, 0),
): void {
  onRoute("POST", "undo", () => {
    onRoute("GET", "last-batch", after);
    return outcome();
  });
}

// Every arm under test ends on one of these sentences.
const VERDICT = /Undone: |Undo finished with problems|Couldn't confirm the undo|Couldn't undo/;

// Mount the section, run the undo to its verdict, and hand back the text a user would read.
async function undoAndReadFeedback(): Promise<string> {
  const user = userEvent.setup();
  const { container } = render(withQueryClient(createElement(UndoSection)));

  await user.click(await screen.findByRole("button", { name: /Undo last rename/ }));
  await user.click(await screen.findByRole("button", { name: /^Undo \d+ rename/ }));
  // The verdict is a sentence the panel assembles from several elements, so it is waited for over
  // the card's whole text rather than queried as one node.
  await waitFor(() => {
    expect(container.textContent).toMatch(VERDICT);
  });

  return container.textContent;
}

beforeEach(() => {
  onRoute("GET", "last-batch", batch(4, 4));
  serveUndo(() => ALL_RESTORED);
});

// Every arm where the server may already have moved part or all of the batch back. The reply that
// will not parse is sent as a real 200 the client then fails to read, because that is the shape the
// generated client produces: a rejection handed straight to the panel would pass whatever the
// boundary does with a reply it did receive.
test.each<[string, () => Failure | Promise<never>]>([
  ["a dropped connection", () => Promise.reject(new TypeError("Failed to fetch"))],
  ["a reply that would not parse", () => truncatedAnswer()],
  ["a server that failed part way", () => errorAnswer(500, "boom")],
])("an undo lost to %s is not reported as a completed undo", async (_case, failure) => {
  serveUndo(failure);
  const text = await undoAndReadFeedback();

  expect(text).not.toContain("Undone: ");
  expect(text).toMatch(/couldn't confirm/i);
  // Not "nothing was changed": that would say there is nothing left to re-check, which is the one
  // claim this arm cannot make. The replay moves the batch back a page at a time, so a 500 can
  // arrive over files that are already restored.
  expect(text).not.toMatch(/nothing was changed/i);
  expect(text).toMatch(/check the batch/i);
});

test("a refusal the server answered still reads as a failure that changed nothing", async () => {
  // 403 is the undo's only refusal, and it is decided before the first file is touched, so the
  // batch really is untouched and saying so is correct here.
  serveUndo(() => errorAnswer(403, "forbidden"));
  const text = await undoAndReadFeedback();

  expect(text).toMatch(/couldn't undo/i);
  expect(text).toMatch(/nothing was changed/i);
});

test("a clean undo still reports the restore it performed, and leaves nothing to undo", async () => {
  const text = await undoAndReadFeedback();

  expect(text).not.toMatch(/couldn't/i);
  expect(text).toContain("Undone: 4 files moved back to their original names.");
  // The line beside the verdict is the re-read summary, not the one the panel opened with.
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

  expect(text).toContain("Undo finished with problems");
  expect(text).toContain("3 of 4 restored · 1 remaining");
  // The row still offers the button, and its confirm quotes what is left rather than the four the
  // batch started as.
  await userEvent.setup().click(screen.getByRole("button", { name: /Undo last rename/ }));
  expect(await screen.findByRole("button", { name: "Undo 1 rename" })).toBeTruthy();
});

test("the line is re-read when the footer mounts, not served from the cache", async () => {
  // A rename started anywhere else - "Rename selected" from a library page, or auto-rename in the
  // host - reaches no QueryClient, so a footer that trusted the host's freshness window would open
  // on the batch from before it. One client across both mounts, standing in for the host's.
  const client = createTestQueryClient();

  const first = render(withQueryClient(createElement(UndoSection), client));
  await screen.findByRole("button", { name: /Undo last rename/ });
  expect(callsTo("GET", "last-batch")).toHaveLength(1);

  first.unmount();
  onRoute("GET", "last-batch", batch(9, 9));

  render(withQueryClient(createElement(UndoSection), client));

  await waitFor(() => {
    expect(screen.getByText(/9 items renamed/)).toBeTruthy();
  });
  expect(callsTo("GET", "last-batch")).toHaveLength(2);
});

test("an undo whose summary re-read fails still reports what the undo did", async () => {
  serveUndo(() => ALL_RESTORED, errorAnswer(503));
  const text = await undoAndReadFeedback();

  expect(text).toContain("Undone: 4 files moved back to their original names.");
  expect(text).toContain("Couldn't check for a recent rename");
});
