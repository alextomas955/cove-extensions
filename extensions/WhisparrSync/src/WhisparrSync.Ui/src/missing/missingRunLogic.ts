/**
 * Which cards a background run this browser started is still working through.
 *
 * A run over a selection acts on its scenes one at a time and can refuse any of them, so nothing
 * here is an outcome: it says only that the work is under way. What the instance ends up holding is
 * read when the run stops, and that read is what a card finally draws.
 *
 * A run is identified by the job it is waiting on, because presses overlap: the job id is what
 * tells one finishing run from a second that is still going. It arrives only once the enqueue has
 * answered, so a run begins holding none.
 */

import type { MissingView } from "./missingUrlLogic";

/** The part of a view that decides which scenes are in the list. */
export type RunNarrowing = Pick<MissingView, "q" | "filters">;

/** The scenes one run covers, or every scene the narrowing it was started under covers. */
export type MissingRun = {
  readonly jobId: string | null;
} & (
  | { readonly kind: "scenes"; readonly providerSceneIds: readonly string[] }
  | { readonly kind: "everything"; readonly narrowing: RunNarrowing }
);

/** The run covering exactly `providerSceneIds`. */
export function runOver(providerSceneIds: readonly string[]): MissingRun {
  return { kind: "scenes", providerSceneIds: [...providerSceneIds], jobId: null };
}

/** The run covering everything `narrowing` reaches. */
export function runOverEverything(narrowing: RunNarrowing): MissingRun {
  return { kind: "everything", narrowing, jobId: null };
}

/**
 * Whether `providerSceneId` is one the run is working through.
 *
 * A run over everything names no scene. It is known to cover a card only while the list on screen is
 * narrowed at least as far as the list the run was started over.
 *
 * @param shown the narrowing the card's page is drawn from
 */
export function runCovers(
  run: MissingRun | null,
  providerSceneId: string,
  shown: RunNarrowing,
): boolean {
  if (run === null) return false;
  if (run.kind === "scenes") return run.providerSceneIds.includes(providerSceneId);
  const { q, filters } = run.narrowing;
  return (
    (q === "" || q === shown.q) &&
    Object.entries(filters).every(([key, value]) => shown.filters[key] === value)
  );
}
