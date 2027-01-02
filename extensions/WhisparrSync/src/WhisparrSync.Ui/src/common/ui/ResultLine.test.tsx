// @vitest-environment jsdom
import { expect, test, vi } from "vitest";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import type { EndedRun } from "../lib/run";
import { CoveLinksContext } from "./PlaceSentence";
import { ResultLine } from "./ResultLine";

vi.mock("@cove/runtime/components", () => ({ navigateToUrl: () => true }));

test("the live region is there before the result, and holds the action and what came of it", async () => {
  const onDismiss = vi.fn();
  const { rerender } = render(<ResultLine result={null} onDismiss={onDismiss} />);
  const region = screen.getByRole("status");
  expect(region.textContent).toBe("");
  expect(screen.queryByRole("button")).toBeNull();

  rerender(
    <ResultLine
      result={{ title: "Monitor 6 scenes", run: { kind: "done", line: "6 scenes monitored." } }}
      onDismiss={onDismiss}
    />,
  );

  expect(screen.getByRole("status")).toBe(region);
  expect(region.textContent).toBe("Monitor 6 scenes: 6 scenes monitored.");
  await userEvent.click(screen.getByRole("button", { name: "Dismiss" }));
  expect(onDismiss).toHaveBeenCalledOnce();
});

test("a run that goes on states how far it is and cannot be dismissed", () => {
  const part = { line: "Adding scenes, 40 of 128.", figures: "40 of 128" };
  const run = { kind: "underWay", queued: false, part } as const;
  render(<ResultLine result={{ title: "Sync 6 scenes", run }} onDismiss={vi.fn()} />);

  const region = screen.getByRole("status");
  expect(region.textContent).toBe(
    "Sync 6 scenes: Adding scenes, 40 of 128. You can leave this page.",
  );
  // A change of the part is read out, and a change of the count is not.
  expect(region.getAttribute("aria-live")).toBe("polite");
  expect(screen.getByText("40 of 128").getAttribute("aria-live")).toBe("off");
  expect(screen.queryByRole("button")).toBeNull();
});

test("each reason of a run stands on a line of its own, with its places as links", () => {
  const line = [
    "31 scenes added, 94 files linked.",
    "Nothing under D:/Videos was linked: Whisparr has no file of the right size at /media/a.mp4. Enter the folder's path in Settings → Extensions → Whisparr Sync.",
    "Some files were not linked: they are not on disk.",
  ].join("\n");
  const run = { kind: "partly", failed: true, line } as const;
  render(
    <CoveLinksContext value={true}>
      <ResultLine result={{ title: "Sync my scenes of 4 studios", run }} onDismiss={vi.fn()} />
    </CoveLinksContext>,
  );

  expect(reasons()).toEqual(line.split("\n").slice(1));
  expect(
    screen
      .getByRole("link", { name: "Settings → Extensions → Whisparr Sync" })
      .getAttribute("href"),
  ).toBe("/settings/whisparr-sync");
});

test("of more than two reasons the rest is in Cove's list of jobs", () => {
  const run = { kind: "partly", failed: true, line: "1 file linked.\nOne.\nTwo.\nThree." } as const;
  render(<ResultLine result={{ title: "Sync 6 scenes", run }} onDismiss={vi.fn()} />);

  expect(reasons()).toEqual(["One.", "Two.", "More reasons are in Settings → Operations → Jobs."]);
});

const reasons = () =>
  [...screen.getByRole("status").querySelectorAll(".block")].map((one) => one.textContent);

test.each<[string, EndedRun, string, string]>([
  ["changed everything", { kind: "done", line: "" }, "lucide-check", "var(--color-green-400)"],
  ["skipped some", { kind: "partly", failed: false, line: "" }, "lucide-info", ""],
  ["found nothing to do", { kind: "nothingToDo", line: "" }, "lucide-info", ""],
  [
    "was refused some",
    { kind: "partly", failed: true, line: "" },
    "lucide-triangle-alert",
    "var(--color-amber-400)",
  ],
  [
    "was cancelled",
    { kind: "stopped", cancelled: true, line: "" },
    "lucide-triangle-alert",
    "var(--color-amber-400)",
  ],
  [
    "could not be read",
    { kind: "unknown", line: "" },
    "lucide-triangle-alert",
    "var(--color-amber-400)",
  ],
])("a run that %s has its own mark", (_named, run, icon, color) => {
  render(<ResultLine result={{ title: "Monitor 6 scenes", run }} onDismiss={vi.fn()} />);

  const mark = screen.getByRole("status").querySelector("svg");
  expect(mark?.classList.contains(icon)).toBe(true);
  expect(mark?.style.color).toBe(color);
});
