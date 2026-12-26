/**
 * Pure rules for adding an entity: which rows the panel has, what each one is called and says, which
 * of them asks for confirmation, and why an add did not take.
 */
import type { Press } from "../common/lib/pressLogic";
import {
  allScenesConfirmation,
  ALL_SCENES_DETAIL,
  CHANGE_DID_NOT_FINISH,
  CHOSEN_QUALITY_PROFILE_GONE,
  fillRefusal,
  NEW_RELEASES_ONLY_EXCLUDES_OLDER_SCENES,
  newReleasesConfirmation,
  NO_AGREED_ROOT_FOR_THIS_ENTITY,
  NO_ROOT_FOLDER_FOR_THE_PATH,
  SCOPE_ALL_SCENES,
  SCOPE_FUTURE_SCENES,
} from "../common/ui/copy";
import type {
  MissingEntryMode,
  MissingTrackResult,
  MonitorRefusalKind,
  WhisparrEntityKind,
} from "../wire";
import {
  ADD_TO_WHISPARR_NOT_CONFIRMED,
  ADD_TO_WHISPARR_WITHOUT_MONITORING,
  addsWithoutMonitoring,
  GRID_SENTENCE,
  WHISPARR_HOLDS_NO_ADD_DEFAULTS,
  type ListNames,
} from "./missingCopy";

/** What each mode is called. */
const ENTRY_LABEL: Record<MissingEntryMode, string> = {
  trackOnly: ADD_TO_WHISPARR_WITHOUT_MONITORING,
  monitorNewReleases: SCOPE_FUTURE_SCENES,
  monitorAllScenes: SCOPE_ALL_SCENES,
};

/** What a row does that its name does not say. */
const ENTRY_DETAIL: Record<MissingEntryMode, (kind: WhisparrEntityKind) => string> = {
  trackOnly: (kind) => addsWithoutMonitoring(`this ${kind}`),
  monitorNewReleases: () => NEW_RELEASES_ONLY_EXCLUDES_OLDER_SCENES,
  monitorAllScenes: () => ALL_SCENES_DETAIL,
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
    detail: ENTRY_DETAIL[mode](kind),
  }));
}

export type AddPress = Press<MissingEntryMode, MissingTrackResult>;

// Null is a refusal that says no more than that the add did not take. Total by type, so a kind added
// to the wire enum fails this build.
const ADD_REFUSAL: Record<MonitorRefusalKind, ((names: ListNames) => string) | null> = {
  none: null,
  notConfigured: null,
  callerMayNotReachThisEntity: null,
  noIdentityInThisNamespace: GRID_SENTENCE.noProviderIdForEntity,
  severalIdentitiesInThisNamespace: GRID_SENTENCE.noProviderIdForEntity,
  noQualityProfile: () => WHISPARR_HOLDS_NO_ADD_DEFAULTS,
  noRootFolder: () => WHISPARR_HOLDS_NO_ADD_DEFAULTS,
  noAgreedRootForThisEntity: () => NO_AGREED_ROOT_FOR_THIS_ENTITY,
  noRootFolderInThisLibraryPath: () => NO_ROOT_FOLDER_FOR_THE_PATH,
  chosenQualityProfileGone: () => CHOSEN_QUALITY_PROFILE_GONE,
  didNotReachWhisparr: () => CHANGE_DID_NOT_FINISH,
  instanceRefused: null,
  answerTooLargeToRead: null,
  metadataSourceNotRead: null,
  instanceHoldsNoSuchEntity: null,
  instanceDidNotReportTheChange: () => ADD_TO_WHISPARR_NOT_CONFIRMED,
};

/**
 * Why the last add did not take, or null where it did or has not answered.
 *
 * @param notAdded what an add that was not made says where nothing says why
 */
export function addFailure(press: AddPress, names: ListNames, notAdded: string): string | null {
  switch (press.kind) {
    case "atRest":
    case "inFlight":
      return null;
    case "refused":
      return notAdded;
    case "unanswered":
      return CHANGE_DID_NOT_FINISH;
    case "answered": {
      if (press.answer.outcome === "added") return null;
      const why = ADD_REFUSAL[press.answer.refusal];
      return why === null ? notAdded : fillRefusal(why(names), press.answer);
    }
  }
}
