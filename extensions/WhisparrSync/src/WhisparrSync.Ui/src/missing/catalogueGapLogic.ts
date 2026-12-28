/**
 * Whether Whisparr lists every scene the metadata source has for the entity.
 *
 * Whisparr adds an entity's scenes over the minutes after it is told about the entity, and never
 * adds one on its Import List Exclusions. The counts alone do not tell the two apart. The server can
 * name them for an entity with few scenes. For any other, a count that stops moving is read as
 * Whisparr having finished. Whisparr does not read in the scenes of an entity it does not monitor.
 */
import type { EntityMonitoringView, MissingPageView } from "../wire";
import type { ShortList } from "./missingCopy";

export type EntityCatalogueReading = Pick<
  EntityMonitoringView,
  "kind" | "scope" | "readsCatalogue"
>;

/**
 * Whether Whisparr excludes every scene the entity released before a date. It does so for a studio
 * under new releases only. A performer under it has the older scenes listed, unmonitored.
 */
export function excludesOlderScenes(entity: EntityCatalogueReading | undefined): boolean {
  return entity?.kind === "studio" && entity.scope === "futureScenes";
}

export const REREAD_MS = 15_000;

/**
 * Whisparr reads the entity's whole scene list from its source before it adds the first one, so a
 * count can sit still for a minute or more and then jump. Measured in time and not in reads, so
 * turning pages does not settle the count early.
 */
const SETTLE_AFTER_MS = 120_000;

export interface ArrivalWatch {
  /** How many scenes Whisparr lists. */
  readonly listed: number;
  /** When the first read to answer `listed` landed, in epoch milliseconds. */
  readonly listedSince: number;
  /** The newest read or ask, in epoch milliseconds. */
  readonly asOf: number;
  /** Whether `listed` had held for `SETTLE_AFTER_MS` when the last read landed. */
  readonly settled: boolean;
  /**
   * Whisparr was seen to add scenes, or was asked to while the tab was open, and has not settled.
   */
  readonly adding: boolean;
}

type CatalogueFigures = Pick<
  MissingPageView,
  "refusal" | "instanceCatalogueCount" | "providerCatalogueCount" | "onlyExcludedAreUnlisted"
>;

// Every other refusal answers zero for both figures.
function carriesCounts({ refusal }: Pick<CatalogueFigures, "refusal">): boolean {
  return refusal === "none" || refusal === "whisparrExclusionsNotRead";
}

/**
 * Unchanged for a page older than the newest already counted: a page kept from an earlier visit
 * answers a lower count, and the read after it would look like a rise.
 */
export function watchArrival(
  watch: ArrivalWatch | null,
  page: Pick<CatalogueFigures, "refusal" | "instanceCatalogueCount">,
  readAt: number,
): ArrivalWatch | null {
  if (!carriesCounts(page) || (watch !== null && readAt < watch.asOf)) return watch;
  const listed = page.instanceCatalogueCount;
  const listedSince = watch?.listed === listed ? watch.listedSince : readAt;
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

/** How long the count held before Whisparr was asked says nothing about whether it has finished. */
export function watchFromAsk(watch: ArrivalWatch | null, now: number): ArrivalWatch {
  return { listed: watch?.listed ?? 0, listedSince: now, asOf: now, settled: false, adding: true };
}

export type CatalogueGap =
  | OpenGap
  /**
   * `canStillGrow` is a count not seen to move that has not held long enough to be final. `stopped`
   * is a count that held. It is never answered at zero, where an add that has not started is more
   * likely than Whisparr excluding every scene.
   */
  | (ShortList & { readonly cause: "canStillGrow" | "stopped" });

/** Stated by the notice above the list, with the control that closes it. */
export interface OpenGap {
  readonly listed: number;
  /** Null where the source gave no count. */
  readonly counted: number | null;
  /** `notAsked` is an entity Whisparr does not read the scenes of. */
  readonly cause: "notAsked" | "adding";
}

/**
 * Null where Whisparr excludes the older scenes, because its list then never reaches the source's
 * count. Null also where nothing says why the list is short.
 *
 * @param view the page's own counts of the whole catalogue, before any subtraction or narrowing
 * @param entity undefined before the entity's monitoring read has answered
 */
export function catalogueGap(
  view: CatalogueFigures,
  entity: EntityCatalogueReading | undefined,
  watch: ArrivalWatch | null,
): CatalogueGap | null {
  if (!carriesCounts(view)) return null;
  if (entity === undefined || excludesOlderScenes(entity)) return null;

  const listed = view.instanceCatalogueCount;
  const counted = view.providerCatalogueCount;
  if ((counted !== null && listed >= counted) || view.onlyExcludedAreUnlisted) return null;
  if (entity.readsCatalogue === false) return { listed, counted, cause: "notAsked" };
  if (watch?.adding === true) return { listed, counted, cause: "adding" };
  if (counted === null || entity.readsCatalogue === null) return null;
  return { listed, counted, cause: listed > 0 && watch?.settled ? "stopped" : "canStillGrow" };
}

/** A gap is open and the count can still move. */
export function keepsRereading(
  view: CatalogueFigures,
  entity: EntityCatalogueReading | undefined,
  watch: ArrivalWatch | null,
): boolean {
  const cause = catalogueGap(view, entity, watch)?.cause;
  return cause === "adding" || (cause === "canStillGrow" && watch?.settled !== true);
}
