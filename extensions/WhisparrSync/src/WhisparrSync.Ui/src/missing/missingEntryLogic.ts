import { describeRefusal } from "../common/lib/refusalLogic";
import type { Press } from "../common/lib/pressLogic";
import { problemIn, type Run } from "../common/lib/run";
import type { Outcome } from "../common/ui/OutcomeLine";
import {
  allScenesConfirmation,
  ALL_SCENES_DETAIL,
  CHANGE_DID_NOT_FINISH,
  NEW_RELEASES_DETAIL,
  newReleasesConfirmation,
  READS_PERFORMER_SCENES_FIRST,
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
  monitorNewReleases: (kind) => NEW_RELEASES_DETAIL[kind],
  monitorAllScenes: () => ALL_SCENES_DETAIL,
};

// Every row covers the one entity whose page the tab is on.
const ONE_ENTITY = 1;

/** Null where the mode asks for none. Given the name of the metadata source. */
export const ENTRY_CONFIRMATION: Record<
  MissingEntryMode,
  ((kind: WhisparrEntityKind, source: string) => string) | null
> = {
  trackOnly: null,
  monitorNewReleases: (kind, source) => newReleasesConfirmation(ONE_ENTITY, kind, source),
  monitorAllScenes: (kind) => allScenesConfirmation(ONE_ENTITY, kind),
};

// The one that monitors nothing first.
const ENTRY_MODES = [
  "trackOnly",
  "monitorNewReleases",
  "monitorAllScenes",
] as const satisfies readonly MissingEntryMode[];

export interface MissingEntryRow {
  readonly mode: MissingEntryMode;
  readonly label: string;
  readonly detail: string;
}

export function missingEntryRows(kind: WhisparrEntityKind): readonly MissingEntryRow[] {
  return ENTRY_MODES.map((mode) => ({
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

/** The entity's icon shows a run that worked, so only one that is under way or did not is stated. */
export function newReleasesOutcome(run: Run | null): Outcome | null {
  if (run === null) return null;
  if (run.kind === "underWay") return { mark: "busy", sentence: READS_PERFORMER_SCENES_FIRST };
  return problemIn(run) === null ? null : { mark: "problem", sentence: run.line };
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
