/**
 * How the last run over a selection ended, for the page it was started on.
 *
 * Module scope, because the selection handler that follows the run owns no React tree, and the row
 * that states the result is a slot Cove mounts.
 */
import { useEffect, useSyncExternalStore } from "react";

import type { LibraryCardKind } from "../../wire";
import type { EndedRun } from "./run";

export interface SelectionResult {
  readonly kind: LibraryCardKind;
  /** The path of the page the run was started on. A filter changes only the query. */
  readonly page: string;
  readonly title: string;
  readonly run: EndedRun;
  /** True for a search that a pause held back, so no run was started. */
  readonly searchHeldBack?: boolean;
}

let stated: SelectionResult | null = null;
const listeners = new Set<() => void>();

function subscribe(listener: () => void): () => void {
  listeners.add(listener);
  return () => {
    listeners.delete(listener);
  };
}

/** Says nothing once the user has moved to another page. */
export function stateSelectionResult(result: SelectionResult | null): void {
  if (result !== null && window.location.pathname !== result.page) return;
  stated = result;
  for (const listener of listeners) listener();
}

/** The pause can be over since the search that it held back. The result of a run stays. */
export function forgetSearchHeldBack(): void {
  if (stated?.searchHeldBack === true) stateSelectionResult(null);
}

export function useSelectionResult(kind: LibraryCardKind): SelectionResult | null {
  useEffect(
    () => () => {
      // Cove can mount the row again on the same page, and the result stays there.
      if (stated !== null && window.location.pathname !== stated.page) stateSelectionResult(null);
    },
    [],
  );
  const result = useSyncExternalStore(subscribe, () => stated);
  return result?.kind === kind && result.page === window.location.pathname ? result : null;
}
