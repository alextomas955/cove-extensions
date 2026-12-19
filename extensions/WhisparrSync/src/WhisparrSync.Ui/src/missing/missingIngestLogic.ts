/**
 * Whether Whisparr is still building the entity's catalogue, read from the two figures the page
 * carries and from how the first of them moved over the reads so far.
 *
 * Whisparr adds an entity's scenes over the minutes after it is told about the entity, so until
 * that finishes it lists fewer than the metadata source counts and the tab's list is short without
 * saying so. Whisparr never adds a scene on its Import List Exclusions, so the list can also stay
 * short for good. Neither figure tells the two apart, so a count that stops moving is read as
 * Whisparr having finished.
 *
 * An entity Whisparr created by itself, when one of its scenes was added, is never read at all until
 * something asks for it.
 */
import type { EntityMonitoringView } from "../wire";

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
  /** Whether `listed` had held for `SETTLE_AFTER_MS` when the last read landed. */
  readonly settled: boolean;
}

/**
 * The watch after a read that landed at `now` answered `listed`. Null is the watch before any read.
 */
export function watchArrival(
  watch: ArrivalWatch | null,
  listed: number,
  now: number,
): ArrivalWatch {
  const listedSince = watch !== null && watch.listed === listed ? watch.listedSince : now;
  return { listed, listedSince, settled: now - listedSince >= SETTLE_AFTER_MS };
}

/** The two figures the tab states while Whisparr lists fewer scenes than the source counts. */
export interface CatalogueGap {
  /** How many scenes Whisparr lists for the entity. */
  readonly listed: number;
  /** How many the metadata source counts in the same catalogue. */
  readonly counted: number;
  /**
   * Why the list is short. `neverRead` is an entity Whisparr was never asked to read the list of.
   * `stopped` is a count that stopped moving, so the gap is scenes Whisparr will not list. It is
   * never answered at zero: Whisparr excluding every scene is far less likely than an add that has
   * not started yet.
   */
  readonly cause: "arriving" | "stopped" | "neverRead";
}

interface CatalogueFigures {
  readonly instanceCatalogueCount: number;
  readonly providerCatalogueCount: number | null;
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
 * @param entity what the entity's monitoring read answered, or undefined before it has
 * @param watch how the count moved over the reads so far
 */
export function catalogueGap(
  view: CatalogueFigures,
  entity: EntityCatalogueReading | undefined,
  watch: ArrivalWatch | null,
): CatalogueGap | null {
  const counted = view.providerCatalogueCount;
  if (entity === undefined || entity.scope === "futureScenes") return null;
  if (counted === null || view.instanceCatalogueCount >= counted) return null;
  const listed = view.instanceCatalogueCount;
  if (entity.readsCatalogue === false) return { listed, counted, cause: "neverRead" };
  return { listed, counted, cause: listed > 0 && countHasSettled(watch) ? "stopped" : "arriving" };
}

/** Whether the page is worth reading again on its own: a gap is open and the count still moves. */
export function keepsRereading(
  view: CatalogueFigures,
  entity: EntityCatalogueReading | undefined,
  watch: ArrivalWatch | null,
): boolean {
  const gap = catalogueGap(view, entity, watch);
  return gap !== null && gap.cause !== "neverRead" && !countHasSettled(watch);
}

function countHasSettled(watch: ArrivalWatch | null): boolean {
  return watch?.settled ?? false;
}
