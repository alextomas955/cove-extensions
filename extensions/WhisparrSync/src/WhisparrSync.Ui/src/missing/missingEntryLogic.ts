/**
 * Pure rules for the panel that adds an entity: which rows exist, what each one is called and
 * says, and which of them asks for confirmation.
 *
 * The offer carries the modes the connected instance can carry out for the entity, so a mode it
 * cannot is absent rather than drawn and refused on press.
 */
import {
  allScenesConfirmation,
  ADD_TO_WHISPARR_WITHOUT_MONITORING,
  ADD_TO_WHISPARR_TRACKS_ONLY,
  ALL_SCENES_DETAIL,
  NEW_RELEASES_ONLY_EXCLUDES_OLDER_SCENES,
  newReleasesConfirmation,
  NO_INSTANCE_CONNECTED,
  SCOPE_ALL_SCENES,
  SCOPE_FUTURE_SCENES,
} from "../common/ui/copy";
import { membersOf } from "../common/lib/totalTableLogic";
import type { MissingEntryMode, MissingEntryOffer, WhisparrEntityKind } from "../wire";
import { fillNames } from "./missingStatesLogic";

/** What each mode is called, in the order the rows render. */
const ENTRY_LABEL: Record<MissingEntryMode, string> = {
  trackOnly: ADD_TO_WHISPARR_WITHOUT_MONITORING,
  monitorNewReleases: SCOPE_FUTURE_SCENES,
  monitorAllScenes: SCOPE_ALL_SCENES,
};

/** What a row does that its name does not say. */
const ENTRY_DETAIL: Record<MissingEntryMode, string> = {
  trackOnly: ADD_TO_WHISPARR_TRACKS_ONLY,
  monitorNewReleases: NEW_RELEASES_ONLY_EXCLUDES_OLDER_SCENES,
  monitorAllScenes: ALL_SCENES_DETAIL,
};

// Every row here covers the one entity whose page the tab is open on.
const ONE_ENTITY = 1;

/**
 * What the confirmation in front of each mode states, or null where the mode asks for none. A mode
 * asks where Cove cannot undo it.
 *
 * Total by type, so a mode added to the wire enum fails this build rather than reaching the server
 * with no confirmation in front of it.
 */
export const ENTRY_CONFIRMATION: Record<
  MissingEntryMode,
  ((kind: WhisparrEntityKind) => string) | null
> = {
  trackOnly: null,
  monitorNewReleases: () => newReleasesConfirmation(ONE_ENTITY),
  monitorAllScenes: (kind) => allScenesConfirmation(ONE_ENTITY, kind),
};

// The order the rows render in, which is the label table's own rather than the offer's, so the
// cheap option does not move under the cursor when the server names the modes in another order.
const ENTRY_MODE_ORDER: readonly MissingEntryMode[] = membersOf(ENTRY_LABEL);

/** One row the panel offers. */
export interface MissingEntryRow {
  readonly mode: MissingEntryMode;
  readonly label: string;
  readonly detail: string;
}

/** What the panel offers for one entity against one connection. */
export interface MissingEntryChoice {
  readonly rows: readonly MissingEntryRow[];
  /** The one sentence saying why nothing is offered, or null when something is. */
  readonly reason: string | null;
}

/**
 * The rows `offer` leaves to choose from.
 *
 * An offer naming no mode is nothing connected. The other empty offer is a tag's, and no tag page
 * mounts this panel.
 *
 * @param offer what the entity's own offer read answered
 * @param provider the source the page was read from, for a detail's `{provider}` slot
 * @param entityName what a detail's `{entity}` slot reads as
 */
export function missingEntryChoice(
  offer: MissingEntryOffer,
  provider: string,
  entityName: string,
): MissingEntryChoice {
  const named = new Set(offer.modes);
  const rows = ENTRY_MODE_ORDER.filter((mode) => named.has(mode)).map((mode) => ({
    mode,
    label: ENTRY_LABEL[mode],
    detail: fillNames(ENTRY_DETAIL[mode], provider, entityName),
  }));

  return { rows, reason: rows.length > 0 ? null : NO_INSTANCE_CONNECTED };
}
