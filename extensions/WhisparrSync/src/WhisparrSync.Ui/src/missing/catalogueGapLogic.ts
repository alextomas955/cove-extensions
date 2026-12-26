/**
 * Whether Whisparr lists every scene the metadata source has for the entity, read from the two
 * figures the page carries and from how the first of them moved over the reads so far.
 *
 * Whisparr adds an entity's scenes over the minutes after it is told about the entity, so until
 * that finishes it lists fewer than the metadata source counts. Whisparr never adds a scene on its
 * Import List Exclusions, so the list can also stay short for good. Neither figure tells the two
 * apart, so a count that stops moving is read as Whisparr having finished.
 *
 * Whisparr does not read in the scenes of an entity it does not monitor, such as one it created by
 * itself when one of its scenes was added.
 */
import type { EntityMonitoringView, MissingPageView } from "../wire";
import type { ShortList } from "./missingCopy";

/** What the entity's own monitoring read says about how Whisparr treats its catalogue. */
export type EntityCatalogueReading = Pick<EntityMonitoringView, "scope" | "readsCatalogue">;

/** How often the tab reads the page again while Whisparr may still be adding scenes. */
export const ARRIVAL_REREAD_MS = 15_000;

/**
 * How long the count must hold before Whisparr is taken to have finished.
 *
 * Whisparr reads the entity's whole scene list from its source before it adds the first one, so a
 * count can sit still for a minute or more and then jump. Measured in time rather than reads, so a
 * reader turning pages does not settle the count early.
 */
const SETTLE_AFTER_MS = 120_000;

/** What the reads so far say about how Whisparr's count moved. */
export interface ArrivalWatch {
  /** How many scenes the last read said Whisparr lists. */
  readonly listed: number;
  /** When the first read to answer `listed` landed, in epoch milliseconds. */
  readonly listedSince: number;
  /** When the newest read or ask the watch counts was made, in epoch milliseconds. */
  readonly asOf: number;
  /** Whether `listed` had held for `SETTLE_AFTER_MS` when the last read landed. */
  readonly settled: boolean;
  /** Whisparr was seen to add scenes, or was asked to while the tab was open, and has not settled. */
  readonly adding: boolean;
}

type CatalogueFigures = Pick<
  MissingPageView,
  "refusal" | "instanceCatalogueCount" | "providerCatalogueCount"
>;

// Every other refusal answers zero for both figures, which counts nothing.
function carriesCounts({ refusal }: Pick<CatalogueFigures, "refusal">): boolean {
  return refusal === "none" || refusal === "whisparrExclusionsNotRead";
}

/**
 * The watch after `page`, read at `readAt`, reached the screen. Null is the watch before any read.
 *
 * Unchanged for a page that counts nothing, and for one older than the newest already counted: a
 * page kept from an earlier visit answers a lower count, and the read after it would look like a
 * rise.
 */
export function watchArrival(
  watch: ArrivalWatch | null,
  page: Pick<CatalogueFigures, "refusal" | "instanceCatalogueCount">,
  readAt: number,
): ArrivalWatch | null {
  if (!carriesCounts(page) || (watch !== null && readAt < watch.asOf)) return watch;
  const listed = page.instanceCatalogueCount;
  const listedSince = watch !== null && watch.listed === listed ? watch.listedSince : readAt;
  const settled = readAt - listedSince >= SETTLE_AFTER_MS;
  const rose = watch !== null && listed > watch.listed;
  return {
    listed,
    listedSince,
    asOf: readAt,
    settled,
    adding: !settled && (rose || watch?.adding === true),
  };
}

/**
 * The watch once Whisparr was asked for the entity's scenes at `now`. How long the count held before
 * that says nothing about whether Whisparr has finished.
 */
export function watchFromAsk(watch: ArrivalWatch | null, now: number): ArrivalWatch {
  return { listed: watch?.listed ?? 0, listedSince: now, asOf: now, settled: false, adding: true };
}

/** What the tab states while Whisparr's list can be short of the source's, and why it is short. */
export type CatalogueGap =
  | OpenGap
  /**
   * `canStillGrow` is a count that has not been seen to move and has not held long enough to be
   * final. `stopped` is a count that held, so the gap is scenes Whisparr will not list. It is never
   * answered at zero: Whisparr excluding every scene is far less likely than an add that has not
   * started yet.
   */
  | (ShortList & { readonly cause: "canStillGrow" | "stopped" });

/** A gap the notice above the list states, with the control that closes it or how far it closed. */
export interface OpenGap {
  /** How many scenes Whisparr lists for the entity. */
  readonly listed: number;
  /** How many the metadata source counts in the same catalogue, or null where it gave no count. */
  readonly counted: number | null;
  /**
   * `notAsked` is an entity Whisparr does not read the scenes of. `adding` is a count that Whisparr
   * is raising.
   */
  readonly cause: "notAsked" | "adding";
}

/**
 * Why Whisparr's list is short of the source's, or null where there is nothing to say.
 *
 * Null on a refused page, which counts nothing on either side and states its own reason.
 *
 * Null under new releases only, and before the scope has been read. Whisparr excludes every scene
 * such an entity released before its date, so its list never reaches the source's count.
 *
 * Null where the source gave no count and Whisparr does read the entity's scenes, and where the
 * monitoring read could not say whether it does. Nothing then says why the list is short, unless
 * Whisparr is adding to it now.
 *
 * @param view the page's own counts of the whole catalogue, before any subtraction or narrowing
 * @param entity what the entity's monitoring read answered, or undefined before it has
 * @param watch how the count moved over the reads so far
 */
export function catalogueGap(
  view: CatalogueFigures,
  entity: EntityCatalogueReading | undefined,
  watch: ArrivalWatch | null,
): CatalogueGap | null {
  if (!carriesCounts(view)) return null;
  if (entity === undefined || entity.scope === "futureScenes") return null;

  const listed = view.instanceCatalogueCount;
  const counted = view.providerCatalogueCount;
  if (counted !== null && listed >= counted) return null;
  if (entity.readsCatalogue === false) return { listed, counted, cause: "notAsked" };
  if (watch?.adding === true) return { listed, counted, cause: "adding" };
  if (counted === null || entity.readsCatalogue === null) return null;
  return { listed, counted, cause: listed > 0 && watch?.settled ? "stopped" : "canStillGrow" };
}

/** Whether the page is worth reading again on its own: a gap is open and the count can still move. */
export function keepsRereading(
  view: CatalogueFigures,
  entity: EntityCatalogueReading | undefined,
  watch: ArrivalWatch | null,
): boolean {
  const cause = catalogueGap(view, entity, watch)?.cause;
  return cause === "adding" || (cause === "canStillGrow" && watch?.settled !== true);
}
