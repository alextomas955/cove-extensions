/** The Missing tab of one studio over a host that answers its routes, and what a reader does on it. */
import { act, render, screen, within } from "@testing-library/react";
import type userEvent from "@testing-library/user-event";
import { vi } from "vitest";

import {
  FULL_ACCESS,
  missingCard,
  missingPage,
  monitoringView,
  SETUP_READY,
  YEAR,
} from "../common/lib/testAnswers";
import { callsTo, onRoute } from "../common/lib/testHost";
import { withQueryClient } from "@cove-extensions/ui-shared/testQueryClient";
import { createSetupQueryClient } from "../common/lib/testSetup";
import type { AccessView, MissingPageView, MonitorScope, SetupCheckView } from "../wire";
import { WhisparrStudioMissingTab } from "./MissingTab";

export const MISSING = "entity/studio/7/missing";

export const CARD = missingCard({ title: "A scene the library does not hold" });

export const NEIGHBOUR = missingCard({
  providerSceneId: "9d1f0e5c-0000-4000-8000-000000000002",
  title: "Its neighbour",
});

/** The line above the cards while Whisparr can still be adding the studio's scenes. */
export function canStillGrow(listed: string, counted: string): string {
  return `Whisparr has ${listed} of about ${counted} scenes for this studio. It can still be adding scenes. This list updates by itself.`;
}

/** What the notice states once Whisparr was asked for the scenes, or its count rose. */
export function addProgress(listed: string, counted: string): string {
  return `Whisparr has ${listed} of about ${counted} scenes for this studio so far. This can take several minutes. The list updates by itself.`;
}

/**
 * The tab of studio 7, whose list read answers `view`.
 *
 * @returns what the reader's page unmounts and the client it was mounted under
 */
export function tabOver(
  view: MissingPageView,
  scope: MonitorScope = "allScenes",
  address = "/studios/7",
  setup: SetupCheckView = SETUP_READY,
  access: AccessView = FULL_ACCESS,
) {
  onRoute("GET", MISSING, view);
  onRoute(
    "GET",
    "entity/studio/7/monitoring",
    monitoringView({ monitored: true, scope, readsCatalogue: true }),
  );
  window.history.replaceState({}, "", address);
  const client = createSetupQueryClient(setup, access);
  const { unmount } = render(withQueryClient(<WhisparrStudioMissingTab entityId={7} />, client));
  return { client, unmount };
}

export function listPage(): HTMLElement | null {
  return screen.queryByRole("region", { name: "Missing" });
}

// The real clock keeps running, so a scripted reply still settles while the interval is faked.
export function fakeClock(): void {
  vi.useFakeTimers({ shouldAdvanceTime: true });
}

export async function advance(ms: number): Promise<void> {
  await act(() => vi.advanceTimersByTimeAsync(ms));
}

// Whisparr creates a studio by itself when one of its scenes is added, and does not read in the rest.
export function studioNotAsked(): { asked: boolean } {
  const whisparr = { asked: false };
  onRoute("GET", "entity/studio/7/monitoring", () =>
    monitoringView({ readsCatalogue: whisparr.asked }),
  );
  return whisparr;
}

/** Adds the studio Whisparr does not have, by the choice that monitors nothing. */
export async function addWithoutMonitoring(
  user: ReturnType<typeof userEvent.setup>,
): Promise<void> {
  await user.click(await screen.findByRole("button", { name: "Add to Whisparr…" }));
  await user.click(await screen.findByRole("menuitem", { name: /^Add without monitoring/ }));
}

export async function monitorTheSelection(user: ReturnType<typeof userEvent.setup>): Promise<void> {
  await user.click(await screen.findByRole("button", { name: `Select ${CARD.title}` }));
  await user.click(screen.getByRole("button", { name: "Monitor" }));
  await user.click(within(screen.getByRole("dialog")).getByRole("button", { name: "Monitor" }));
}

/** Cove's selection bar, which stays in view however far the list is scrolled. */
export function selectionBar(): HTMLElement {
  return screen.getByRole("group", { name: "Selection actions" });
}

export const OLDER = missingCard({ providerSceneId: "a-2023-scene", title: "A scene from 2023" });

// The studio's list, which holds one more scene without its year filter than with it.
export function tabFilteredTo2024(
  wholeList: () => MissingPageView | Promise<MissingPageView>,
): void {
  tabOver(missingPage(), "allScenes", "/studios/7?wsmFilters=year%3A2024");
  onRoute("GET", MISSING, (call) =>
    call.query.has("filters")
      ? missingPage({
          cards: [CARD],
          catalogueSize: 1,
          facets: [YEAR],
        })
      : wholeList(),
  );
}

export const WHOLE_LIST = missingPage({
  cards: [CARD, OLDER],
  catalogueSize: 2,
  facets: [YEAR],
});

export function lastRead(): string {
  return callsTo("GET", MISSING).at(-1)?.query.toString() ?? "";
}
