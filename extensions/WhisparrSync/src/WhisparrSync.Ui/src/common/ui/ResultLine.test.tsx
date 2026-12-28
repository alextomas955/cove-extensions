// @vitest-environment jsdom
import { expect, test, vi } from "vitest";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import type { EndedRun } from "../lib/run";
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
