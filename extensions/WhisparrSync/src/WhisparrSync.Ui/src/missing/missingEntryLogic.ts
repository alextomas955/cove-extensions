import { describeRefusal } from "../common/lib/refusalLogic";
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

const ENTRY_LABEL: Record<MissingEntryMode, string> = {
  trackOnly: ADD_TO_WHISPARR_WITHOUT_MONITORING,
  monitorNewReleases: SCOPE_FUTURE_SCENES,
  monitorAllScenes: SCOPE_ALL_SCENES,
};

const ENTRY_DETAIL: Record<MissingEntryMode, (kind: WhisparrEntityKind) => string> = {
  trackOnly: (kind) => addsWithoutMonitoring(`this ${kind}`),
  monitorNewReleases: () => NEW_RELEASES_ONLY_EXCLUDES_OLDER_SCENES,
  monitorAllScenes: () => ALL_SCENES_DETAIL,
};

// Every row covers the one entity whose page the tab is on.
const ONE_ENTITY = 1;

/** Null where the mode asks for none. A mode asks where Cove cannot undo it. */
export const ENTRY_CONFIRMATION: Record<
  MissingEntryMode,
  ((kind: WhisparrEntityKind) => string) | null
> = {
  trackOnly: null,
  monitorNewReleases: () => newReleasesConfirmation(ONE_ENTITY),
  monitorAllScenes: (kind) => allScenesConfirmation(ONE_ENTITY, kind),
};

// The one that monitors nothing first. Whisparr has the choice of new releases only for a studio
// alone.
const ENTRY_MODES: Record<WhisparrEntityKind, readonly MissingEntryMode[]> = {
  studio: ["trackOnly", "monitorNewReleases", "monitorAllScenes"],
  performer: ["trackOnly", "monitorAllScenes"],
};

export interface MissingEntryRow {
  readonly mode: MissingEntryMode;
  readonly label: string;
  readonly detail: string;
}

export function missingEntryRows(kind: WhisparrEntityKind): readonly MissingEntryRow[] {
  return ENTRY_MODES[kind].map((mode) => ({
    mode,
    label: ENTRY_LABEL[mode],
    detail: ENTRY_DETAIL[mode](kind),
  }));
}

export type AddPress = Press<MissingEntryMode, MissingTrackResult>;

export interface AddAbout {
  readonly kind: WhisparrEntityKind;
  /** Null where the entity's last read named none. */
  readonly source: MetadataSource | null;
  readonly names: ListNames;
  /** The tab already says why nothing can be sent to Whisparr. */
  readonly refusalIsStated: boolean;
}

/** Null where the add took, has not answered, or the tab says why. */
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
  switch (answer.refusal.kind) {
    case "noIdentityInThisNamespace":
      return GRID_SENTENCE.noProviderIdForEntity(about.names);
    case "didNotReachWhisparr":
      return CHANGE_DID_NOT_FINISH;
    case "instanceDidNotReportTheChange":
      return ADD_TO_WHISPARR_NOT_CONFIRMED;
    default:
      return describeRefusal(answer.refusal, about, "action");
  }
}
