/** A list page with its status row and its cards, over a host that answers for the cards. */
import { expect } from "vitest";
import { render, screen, waitFor } from "@testing-library/react";

import { type HostCall, onRoute } from "../common/lib/testHost";
import { libraryStatus } from "../common/lib/testAnswers";
import { withQueryClient } from "../common/lib/testQueryClient";
import type { Sent } from "../common/lib/testRoutes";
import { WHISPARR_LOGO_NAME } from "../common/ui/copy";
import type { LibraryCardKind, LibraryCardReading, LibraryStatusRefusalKind } from "../wire";
import { WhisparrVideoCardBadge } from "./CardStatusBadge";
import { cardStatusOf } from "./cardStatusStore";
import { WhisparrVideoLibraryRow } from "./LibraryStatusRow";
import { libraryStatusOn, toggleLibraryStatus } from "./libraryToggleStore";

export function idsIn(call: HostCall): number[] {
  return (call.body as { coveIds: number[] }).coveIds;
}

export function showBadges(): void {
  if (!libraryStatusOn()) toggleLibraryStatus();
}

export function answering(
  readings: (Sent<LibraryCardReading> | null)[],
  refusal: LibraryStatusRefusalKind = "none",
): void {
  onRoute("POST", "library/video/status", (call) =>
    libraryStatus({
      rows: idsIn(call).map((coveId, index) => ({ coveId, reading: readings[index] ?? null })),
      refusal,
      source: "stashDb",
    }),
  );
}

export async function answered(kind: LibraryCardKind, coveIds: number[]): Promise<void> {
  await waitFor(() => {
    expect(coveIds.every((coveId) => cardStatusOf(kind, coveId).settled)).toBe(true);
  });
}

// The row and the cards are mounted together, as the host mounts them. Fed its own numbers, the row
// would agree with itself while the two surfaces disagreed on screen.
export async function showCards(ids: number[], filter?: { perPage: number }): Promise<void> {
  render(
    withQueryClient(
      <div>
        <WhisparrVideoLibraryRow totalCount={ids.length} isLoading={false} filter={filter} />
        {ids.map((id) => (
          <WhisparrVideoCardBadge key={id} video={{ id }} />
        ))}
      </div>,
    ),
  );
  if (libraryStatusOn()) await answered("video", ids);
}

export async function pageOf(
  readings: (Sent<LibraryCardReading> | null)[],
  refusal: LibraryStatusRefusalKind = "none",
): Promise<void> {
  answering(readings, refusal);
  await showCards(readings.map((_reading, index) => index + 1));
}

// What the row draws on screen.
export function rowText(): string {
  return screen.getByRole("heading", { name: WHISPARR_LOGO_NAME }).parentElement?.textContent ?? "";
}

// What a screen reader hears. Only this copy is live.
export function announced(): string {
  return screen.getByRole("status").textContent;
}
