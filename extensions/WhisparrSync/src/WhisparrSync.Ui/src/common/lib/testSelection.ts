import { act, renderHook, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import type { ActionPayload, HandlerResult } from "@cove-extensions/ui-shared";
import { expect } from "vitest";

import type { LibraryCardKind } from "../../wire";
import { useSelectionResult } from "./selectionResultStore";
import { callsTo } from "./testHost";

const RUN_BUDGET = { timeout: 3000 };

/**
 * The handler's promise is returned wrapped. Returned bare, this async function would await it, and
 * it does not settle until the panel is answered.
 */
export async function pressSelectionButton(
  handler: (action: unknown, payload: ActionPayload) => Promise<HandlerResult>,
  entityType: string,
  entityIds: number[],
): Promise<{ running: Promise<HandlerResult> }> {
  let running: Promise<HandlerResult> | undefined;
  await act(() => {
    running = handler(null, { entityType, entityIds });
    return Promise.resolve();
  });
  if (running === undefined) throw new Error("the handler never started");
  return { running };
}

/** Found rather than got: rows can arrive with the setup read. */
export async function chooseRow(label: string): Promise<void> {
  await userEvent.click(await screen.findByRole("menuitem", { name: label }));
}

/** The confirmation mounts once the choice has resolved. */
export async function answerDialog(label: string): Promise<void> {
  const dialog = await screen.findByRole("dialog");
  await userEvent.click(within(dialog).getByRole("button", { name: label }));
}

export function statedBox(): (string | null)[] {
  const stated = within(screen.getByRole("status")).getByRole("region");
  return [
    within(stated).getByRole("heading").textContent,
    within(stated).queryByRole("paragraph")?.textContent ?? null,
  ];
}

/** What the row of a list page states once the run has ended. */
export async function resultOverSelection(kind: LibraryCardKind): Promise<string[]> {
  const { result } = renderHook(() => useSelectionResult(kind));
  return waitFor(() => {
    const stated = result.current;
    if (stated === null || stated.run.kind === "underWay") throw new Error("no result is stated");
    return [stated.title, stated.run.line];
  }, RUN_BUDGET);
}

/**
 * A panel still open takes the keys of the tests that follow, and throws once its nodes are gone.
 */
export async function closeSelectionPanel(): Promise<void> {
  await userEvent.keyboard("{Escape}");
  document.body.innerHTML = "";
}

export async function runToEnd(jobId: string): Promise<void> {
  await waitFor(() => expect(callsTo("GET", `/api/jobs/${jobId}`)).toHaveLength(1), RUN_BUDGET);
  await act(async () => {
    await new Promise((resolve) => setTimeout(resolve, 0));
  });
}
