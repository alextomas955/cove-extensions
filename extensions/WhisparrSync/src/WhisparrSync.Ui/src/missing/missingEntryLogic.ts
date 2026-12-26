/**
 * Pure rules for the panel that adds an entity: which rows exist, what each one is called and
 * says, and which of them asks for confirmation.
 */
import {
  allScenesConfirmation,
  ADD_TO_WHISPARR_WITHOUT_MONITORING,
  ADD_TO_WHISPARR_TRACKS_ONLY,
  ALL_SCENES_DETAIL,
  NEW_RELEASES_ONLY_EXCLUDES_OLDER_SCENES,
  newReleasesConfirmation,
  SCOPE_ALL_SCENES,
  SCOPE_FUTURE_SCENES,
} from "../common/ui/copy";
import type { MissingEntryMode, WhisparrEntityKind } from "../wire";

/** What each mode is called. */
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

// The ways to add each kind, the one that monitors nothing first. Whisparr has the choice of new
// releases only for a studio alone.
const ENTRY_MODES: Record<WhisparrEntityKind, readonly MissingEntryMode[]> = {
  studio: ["trackOnly", "monitorNewReleases", "monitorAllScenes"],
  performer: ["trackOnly", "monitorAllScenes"],
};

/** One row the panel offers. */
export interface MissingEntryRow {
  readonly mode: MissingEntryMode;
  readonly label: string;
  readonly detail: string;
}

/** The rows the panel offers for an entity of `kind`. */
export function missingEntryRows(kind: WhisparrEntityKind): readonly MissingEntryRow[] {
  return ENTRY_MODES[kind].map((mode) => ({
    mode,
    label: ENTRY_LABEL[mode],
    detail: ENTRY_DETAIL[mode].replace("{entity}", `this ${kind}`),
  }));
}
