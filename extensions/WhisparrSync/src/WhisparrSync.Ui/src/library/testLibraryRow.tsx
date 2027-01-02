import { expect } from "vitest";
import { render, screen, waitFor } from "@testing-library/react";

import { type HostCall, onRoute } from "../common/lib/testHost";
import { libraryStatus } from "../common/lib/testAnswers";
import { withQueryClient } from "@cove-extensions/ui-shared/testQueryClient";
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
  readings: (LibraryCardReading | null)[],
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
  await waitFor(() =>
    expect(coveIds.every((coveId) => cardStatusOf(kind, coveId).settled)).toBe(true),
  );
}

// Mounted together, as Cove mounts them, so a row that disagrees with its cards fails.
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
  readings: (LibraryCardReading | null)[],
  refusal: LibraryStatusRefusalKind = "none",
): Promise<void> {
  answering(readings, refusal);
  await showCards(readings.map((_reading, index) => index + 1));
}

export function rowText(): string {
  return screen.getByRole("heading", { name: WHISPARR_LOGO_NAME }).parentElement?.textContent ?? "";
}

// Of the figures only this copy is live. The live region above it holds the result of a run over a
// selection.
export function announced(): string {
  return screen.getAllByRole("status").at(-1)?.textContent ?? "";
}
