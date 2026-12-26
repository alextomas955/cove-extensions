/** Pure rules for what the selection bar offers for a selection of studios or performers. */
import type { MonitorBulkVerb, MonitorScope, WhisparrEntityKind } from "../wire";
import { ALL_SCENES_DETAIL, VERB_LABEL } from "../common/ui/copy";
import { monitorSelectionTitle, UNMONITOR_KEEPS_MONITORED_SCENES } from "./monitoringCopy";
import {
  type MonitorMenuItemKey,
  type MenuRow,
  type SecondaryAction,
  monitorMenuItemKey,
  OFFERS_A_SCOPE_PAIR,
  SCOPE_ORDER,
  SCOPE_LABEL,
  SCOPE_DETAIL,
  SECONDARY_ACTIONS,
  SECONDARY_LABEL,
  SECONDARY_DETAIL,
} from "./monitorMenuLogic";

/** One action the selection overlay offers, already decided. */
export interface BulkMonitorAction {
  readonly key: MonitorMenuItemKey;
  readonly label: string;
  readonly verb: MonitorBulkVerb;
  /** The scope the request carries, or null where the verb expresses none. */
  readonly scope: MonitorScope | null;
  /** The same detail the entity menu states for this row. */
  readonly detail: string | null;
  /** Which menu row this is, which decides its confirmation. */
  readonly row: MenuRow;
}

/**
 * Which bulk verb each secondary action is carried out as, or null where the bulk route carries
 * none. Total by type.
 */
const SECONDARY_BULK_VERB: Record<SecondaryAction, MonitorBulkVerb | null> = {
  addAllMissing: null,
  reflectOwned: null,
  searchAllMonitored: "searchAllMonitored",
};

/** `row` and the selection it covers, heading its confirmation and its result. */
export function selectionTitle(row: MenuRow, count: number, kind: WhisparrEntityKind): string {
  switch (row.item) {
    case "scope":
      return monitorSelectionTitle(
        row.scope === "futureScenes" ? "newReleases" : "allScenes",
        count,
        kind,
      );
    case "secondary":
      return monitorSelectionTitle("searchAllMonitored", count, kind);
    default:
      return monitorSelectionTitle(row.item, count, kind);
  }
}

/**
 * What the selection bar offers for a selection of `kind` once every setup check passes.
 *
 * A selection can hold entities in every state, so no one entity's monitored state or refusal is
 * read. The scope rows are the monitor verb carrying that scope, and a studio already monitored is
 * moved to it.
 *
 * @param kind the entity kind of the selection
 */
export function bulkMonitorActions(kind: WhisparrEntityKind): readonly BulkMonitorAction[] {
  // The key comes from the row, through the same rules the menu uses.
  const action = (
    row: MenuRow,
    label: string,
    detail: string | null,
    verb: MonitorBulkVerb,
    scope: MonitorScope | null,
  ): BulkMonitorAction => ({ key: monitorMenuItemKey(row), label, verb, scope, detail, row });

  const monitor = OFFERS_A_SCOPE_PAIR[kind]
    ? SCOPE_ORDER.map((scope) =>
        action({ item: "scope", scope }, SCOPE_LABEL[scope], SCOPE_DETAIL[scope], "monitor", scope),
      )
    : [action({ item: "monitor" }, VERB_LABEL.monitor, ALL_SCENES_DETAIL, "monitor", null)];

  const unmonitor = action(
    { item: "unmonitor" },
    VERB_LABEL.unmonitor,
    UNMONITOR_KEEPS_MONITORED_SCENES,
    "unmonitor",
    null,
  );

  const secondary = SECONDARY_ACTIONS.flatMap((secondaryAction) => {
    const verb = SECONDARY_BULK_VERB[secondaryAction];
    return verb === null
      ? []
      : [
          action(
            { item: "secondary", action: secondaryAction },
            SECONDARY_LABEL[secondaryAction],
            SECONDARY_DETAIL[secondaryAction],
            verb,
            null,
          ),
        ];
  });

  return [...monitor, unmonitor, ...secondary];
}
