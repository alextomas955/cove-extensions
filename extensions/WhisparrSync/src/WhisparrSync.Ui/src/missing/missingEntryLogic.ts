/**
 * Pure rules for adding an entity: which rows the panel has, what each one is called and says, which
 * of them asks for confirmation, and why an add did not take.
 */
import { describeMonitorRefusal } from "../common/lib/monitorRefusalLogic";
import type { Press } from "../common/lib/pressLogic";
import {
  allScenesConfirmation,
  ALL_SCENES_DETAIL,
  CHANGE_DID_NOT_FINISH,
  NEW_RELEASES_ONLY_EXCLUDES_OLDER_SCENES,
  newReleasesConfirmation,
  SCOPE_ALL_SCENES,
  SCOPE_FUTURE_SCENES,
} from "../common/ui/copy";
import type {
  MetadataSource,
  MissingEntryMode,
  MissingTrackResult,
  WhisparrEntityKind,
} from "../wire";
import {
  ADD_TO_WHISPARR_NOT_CONFIRMED,
  ADD_TO_WHISPARR_WITHOUT_MONITORING,
  addsWithoutMonitoring,
  GRID_SENTENCE,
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

/** What an add that did not take is told against. */
export interface AddAbout {
  readonly kind: WhisparrEntityKind;
  /** The source Whisparr identifies the entity by, or null where its last read named none. */
  readonly source: MetadataSource | null;
  readonly names: ListNames;
  /** The tab says why nothing can be sent to Whisparr, which is why Cove did not take the add. */
  readonly refusalIsStated: boolean;
}

/** Why the last add did not take, or null where it did, has not answered or the tab says why. */
export function addFailure(press: AddPress, about: AddAbout): string | null {
  switch (press.kind) {
    case "atRest":
    case "inFlight":
      return null;
    case "refused":
      return about.refusalIsStated ? null : CHANGE_DID_NOT_FINISH;
    case "unanswered":
      return CHANGE_DID_NOT_FINISH;
    case "answered":
      return answeredFailure(press.answer, about);
  }
}

function answeredFailure(answer: MissingTrackResult, about: AddAbout): string | null {
  switch (answer.refusal) {
    // As the grid says it.
    case "noIdentityInThisNamespace":
      return GRID_SENTENCE.noProviderIdForEntity(about.names);
    case "didNotReachWhisparr":
      return CHANGE_DID_NOT_FINISH;
    case "instanceDidNotReportTheChange":
      return ADD_TO_WHISPARR_NOT_CONFIRMED;
    default:
      return describeMonitorRefusal(answer, about, "action");
  }
}
