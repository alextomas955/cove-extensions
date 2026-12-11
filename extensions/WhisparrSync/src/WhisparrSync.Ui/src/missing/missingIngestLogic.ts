/**
 * Whether Whisparr is still building the entity's catalogue, read from the two figures the page
 * carries.
 *
 * Whisparr adds an entity's scenes over the minutes after it is told about the entity, so until
 * that finishes it lists fewer than the metadata source counts and the tab's list is short without
 * saying so.
 */
import type { MonitorScope } from "../wire";

/** The two figures the sentence names, once there is something to say. */
export interface ScenesStillArriving {
  /** How many scenes Whisparr lists for the entity. */
  readonly listed: number;
  /** How many the metadata source counts in the same catalogue. */
  readonly counted: number;
}

/**
 * The figures to state, or null where there is nothing to say.
 *
 * Null where the source answered no figure, which states nothing about the catalogue and is a
 * different answer from a source counting zero.
 *
 * Null under new releases only, and before the scope has been read. Whisparr excludes every scene
 * such an entity released before its date, so its list never reaches the source's count.
 *
 * @param view the page's own counts of the whole catalogue, before any subtraction or narrowing
 * @param scope the entity's monitor scope; null where it has none, undefined before it is read
 */
export function scenesStillArriving(
  view: {
    instanceCatalogueCount: number;
    providerCatalogueCount: number | null;
  },
  scope: MonitorScope | null | undefined,
): ScenesStillArriving | null {
  const counted = view.providerCatalogueCount;
  if (scope === undefined || scope === "futureScenes") return null;
  if (counted === null || view.instanceCatalogueCount >= counted) return null;
  return { listed: view.instanceCatalogueCount, counted };
}
