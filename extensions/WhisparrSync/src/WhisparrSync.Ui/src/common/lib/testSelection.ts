/** The steps of a press on the Whisparr button of a selection bar, for the tests of its handlers. */
import { act, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import type { ActionPayload, HandlerResult } from "@cove-extensions/ui-shared";
import { expect } from "vitest";

import { callsTo } from "./testHost";

const RUN_BUDGET = { timeout: 3000 };

/**
 * Presses the button over the selection.
 *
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

/** Presses a row of the panel. Found rather than got: rows can arrive with the setup read. */
export async function chooseRow(label: string): Promise<void> {
  await userEvent.click(await screen.findByRole("menuitem", { name: label }));
}

/** Presses a button of the confirmation, which mounts once the choice has resolved. */
export async function answerDialog(label: string): Promise<void> {
  const dialog = await screen.findByRole("dialog");
  await userEvent.click(within(dialog).getByRole("button", { name: label }));
}

/** The heading and the body of the box the panel states a problem or a result in. */
export function statedBox(): (string | null)[] {
  const stated = within(screen.getByRole("status")).getByRole("region");
  return [
    within(stated).getByRole("heading").textContent,
    within(stated).queryByRole("paragraph")?.textContent ?? null,
  ];
}

/** What the panel over a selection of `count` states once the run that covers it has ended. */
export async function resultOverSelection(count: number): Promise<(string | null)[]> {
  await screen.findByRole("menu", { name: `Whisparr, ${String(count)} selected` }, RUN_BUDGET);
  return statedBox();
}

/**
 * Closes a panel that a failed test left open, then empties the page. A panel still open takes the
 * keys of the tests that follow, and throws once its nodes are gone.
 */
export async function closeSelectionPanel(): Promise<void> {
  await userEvent.keyboard("{Escape}");
  document.body.innerHTML = "";
}

/** Waits for the one status read that a wait for a run makes, and for what follows its answer. */
export async function runToEnd(jobId: string): Promise<void> {
  await waitFor(() => {
    expect(callsTo("GET", `job-status/${jobId}`)).toHaveLength(1);
  }, RUN_BUDGET);
  await act(async () => {
    await new Promise((resolve) => setTimeout(resolve, 0));
  });
}
