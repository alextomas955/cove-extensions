/**
 * Pure rules for the scene tab: which controls a scene offers, what they can download, and what the
 * tab says of a refusal, a download or a file Whisparr lacks.
 *
 * A control that can never act in a state is not offered in it.
 */
import type {
  MetadataSource,
  SceneDetailView,
  SceneDownload,
  SceneRefusalKind,
  WhisparrEntityState,
} from "../wire";
import {
  callerMayNotReach,
  callerMayNotRead,
  CHANGE_DID_NOT_FINISH,
  CHOSEN_QUALITY_PROFILE_GONE,
  CHOSEN_ROOT_FOLDER_GONE,
  COULD_NOT_REACH_WHISPARR,
  DOWNLOAD_NEEDS_A_MANUAL_IMPORT,
  DOWNLOAD_REASON_IS_IN_WHISPARR,
  downloadStage,
  fillRefusal,
  INSTANCE_ANSWER_WAS_TOO_LARGE_TO_READ,
  INSTANCE_OFFERS_NO_QUALITY_PROFILE,
  INSTANCE_OFFERS_NO_ROOT_FOLDER,
  INSTANCE_REFUSED,
  JOB_WAITS_FOR_OTHERS,
  NO_AGREED_ROOT_FOR_THIS_ENTITY,
  NO_ROOT_FOLDER_FOR_THE_PATH,
  noLinkFromTheInstanceSource,
  NO_INSTANCE_CONNECTED,
  RUN_IS_RUNNING,
  RUN_IS_WAITING,
  SCENE_ADD,
  SCENE_ADD_DOWNLOADS_NOTHING,
  SCENE_CAN_DOWNLOAD,
  SCENE_EXCLUDE_UNMONITORS,
  SCENE_EXCLUDED,
  SCENE_FILE_NOTICE_MONITORED,
  SCENE_FILE_NOTICE_TITLE,
  SCENE_FILE_NOTICE_UNMONITORED,
  SCENE_LINK_MY_FILE,
  SCENE_LINKING,
  SCENE_NOT_ADDED,
  SCENE_SEARCH_IS_WITH_WHISPARR,
  SCENE_SEARCH_NOT_CONFIRMED,
  severalLinksFromTheInstanceSource,
  VERB_LABEL,
  WAITING_FOR_WHISPARR,
  WHISPARR_REFUSED_THE_READ,
} from "../common/ui/copy";
import type { FollowedRun } from "../common/lib/runReport";
import type { NoticeText } from "../common/ui/Notice";

export type SceneVerb = "add" | "monitor" | "unmonitor" | "search" | "exclude" | "removeExclusion";

interface SceneControl {
  readonly verb: SceneVerb;
  readonly label: string;
  readonly variant: "primary" | "ghost";
}

export interface SceneControls {
  /** One sentence for a state its name does not explain, or null. */
  readonly explanation: string | null;
  /** In the order the tab draws them, side by side. */
  readonly controls: readonly SceneControl[];
  /** What pressing them can download, or null. */
  readonly caption: string | null;
  readonly offersExclude: boolean;
  /** What Exclude does here besides excluding the scene, or null. */
  readonly excludeCaption: string | null;
}

export interface SceneStatusLine {
  readonly sentence: string;
  /** Decides the tone the sentence reads in. */
  readonly failed: boolean;
}

const control = (
  verb: SceneVerb,
  variant: SceneControl["variant"] = "ghost",
  label: string = VERB_LABEL[verb],
): SceneControl => ({ verb, label, variant });

/** Whether Whisparr has an entry for the scene that is not on its exclusion list. */
export const isHeld = (state: WhisparrEntityState): state is "monitored" | "unmonitored" =>
  state === "monitored" || state === "unmonitored";

/** What the tab's heading marks the scene as: its state, or that Whisparr was never asked for one. */
export type SceneMark = WhisparrEntityState | "notLinked";

/** The heading's mark for the last answer, or null while the first read is on its way. */
export function sceneMark(view: SceneDetailView | null, reading: boolean): SceneMark | null {
  if (view === null) return reading ? null : "statusUnknown";
  switch (view.refusal) {
    case "noIdentityInThisNamespace":
    case "severalIdentitiesInThisNamespace":
      return "notLinked";
    default:
      return view.state;
  }
}

/** What the tab offers for a scene in the state its last read answered. */
export function sceneControls(view: SceneDetailView): SceneControls {
  const nothing = {
    explanation: null,
    controls: [],
    caption: null,
    offersExclude: false,
    excludeCaption: null,
  };
  switch (view.state) {
    case "statusUnknown":
      return nothing;
    case "excluded":
      return { ...nothing, explanation: SCENE_EXCLUDED, controls: [control("removeExclusion")] };
    case "notAdded":
      return {
        ...nothing,
        explanation: SCENE_NOT_ADDED,
        controls: [control("add", "primary", SCENE_ADD)],
        caption: SCENE_ADD_DOWNLOADS_NOTHING,
        offersExclude: true,
      };
    case "monitored":
      // Whisparr's exclusion list stops an add and nothing else, so a scene that is both monitored
      // and excluded still downloads. Exclude unmonitors the scene for that reason.
      return {
        ...nothing,
        ...heldControls(view, "monitored", control("unmonitor")),
        offersExclude: true,
        excludeCaption: SCENE_EXCLUDE_UNMONITORS,
      };
    case "unmonitored":
      // While Whisparr lacks the file Cove has, Link my file takes the fill: monitoring the scene
      // then would download a file the reader already has.
      return {
        ...nothing,
        ...heldControls(
          view,
          "unmonitored",
          control("monitor", view.coveFileNotInWhisparr ? "ghost" : "primary"),
        ),
        offersExclude: true,
      };
  }
}

function heldControls(
  view: SceneDetailView,
  state: "monitored" | "unmonitored",
  monitoring: SceneControl,
): Pick<SceneControls, "controls" | "caption"> {
  if (view.download != null && !downloadHasFailed(view.download)) {
    return { controls: [monitoring], caption: null };
  }
  return { controls: [monitoring, control("search")], caption: downloadCaption(view, state) };
}

// The read names the file's quality only when Whisparr has the file, and the quality upgrades stop
// at only when the profile allows upgrades.
function downloadCaption(view: SceneDetailView, state: "monitored" | "unmonitored"): string | null {
  const captions = SCENE_CAN_DOWNLOAD[state];
  if (view.coveFileNotInWhisparr) return captions.again;
  if (view.qualityName === null) return captions.first;
  return view.cutoffName === null ? null : captions.better;
}

const downloadHasFailed = (download: SceneDownload): boolean =>
  download.stage === "downloadFailed" || download.stage === "importFailed";

/** The notice for a download that needs the reader, or null for one that goes on by itself. */
export function downloadNotice(download: SceneDownload): NoticeText | null {
  if (download.stage === "importBlocked") {
    return { title: downloadStage(download.stage), body: DOWNLOAD_NEEDS_A_MANUAL_IMPORT };
  }
  return downloadHasFailed(download) || download.stage === "warning"
    ? { title: downloadStage(download.stage), body: DOWNLOAD_REASON_IS_IN_WHISPARR }
    : null;
}

// Total by type, so a member added to the wire enum fails this build. Null is a kind only a verb
// can answer, or one of the two link refusals, which namingTheSource states.
const SENTENCE_FOR_A_READ_REFUSAL: Record<SceneRefusalKind, string | null> = {
  none: null,
  noInstanceConnected: NO_INSTANCE_CONNECTED,
  callerMayNotReachThisScene: callerMayNotRead("scene"),
  noIdentityInThisNamespace: null,
  severalIdentitiesInThisNamespace: null,
  didNotReachWhisparr: COULD_NOT_REACH_WHISPARR,
  instanceRefused: WHISPARR_REFUSED_THE_READ,
  answerTooLargeToRead: INSTANCE_ANSWER_WAS_TOO_LARGE_TO_READ,
  instanceOffersNoQualityProfile: null,
  instanceOffersNoRootFolder: null,
  noAgreedRootForThisEntity: null,
  noRootFolderInThisLibraryPath: null,
  chosenQualityProfileGone: null,
  chosenRootFolderGone: null,
  whisparrHasNoEntryForScene: null,
  whisparrAlreadyHoldsThisScene: null,
  whisparrIsNotMonitoringThisScene: null,
  sceneIsExcluded: null,
  sceneIsNotExcluded: null,
  sceneIsAlreadyExcluded: null,
  sceneIsAlreadyInThatState: null,
};

// Total by type. Null is a refusal naming a state: every verb is followed by a read, which puts
// that state on the tab. Whisparr can carry out a verb whose answer never arrived, so that sentence
// does not say that nothing was changed.
const SENTENCE_FOR_A_VERB_REFUSAL: Record<SceneRefusalKind, string | null> = {
  none: null,
  noInstanceConnected: NO_INSTANCE_CONNECTED,
  callerMayNotReachThisScene: callerMayNotReach("scene"),
  noIdentityInThisNamespace: null,
  severalIdentitiesInThisNamespace: null,
  didNotReachWhisparr: CHANGE_DID_NOT_FINISH,
  instanceRefused: INSTANCE_REFUSED,
  answerTooLargeToRead: INSTANCE_ANSWER_WAS_TOO_LARGE_TO_READ,
  instanceOffersNoQualityProfile: INSTANCE_OFFERS_NO_QUALITY_PROFILE,
  instanceOffersNoRootFolder: INSTANCE_OFFERS_NO_ROOT_FOLDER,
  noAgreedRootForThisEntity: NO_AGREED_ROOT_FOR_THIS_ENTITY,
  noRootFolderInThisLibraryPath: NO_ROOT_FOLDER_FOR_THE_PATH,
  chosenQualityProfileGone: CHOSEN_QUALITY_PROFILE_GONE,
  chosenRootFolderGone: CHOSEN_ROOT_FOLDER_GONE,
  whisparrHasNoEntryForScene: null,
  whisparrAlreadyHoldsThisScene: null,
  whisparrIsNotMonitoringThisScene: null,
  sceneIsExcluded: null,
  sceneIsNotExcluded: null,
  sceneIsAlreadyExcluded: null,
  sceneIsAlreadyInThatState: null,
};

// A missing or conflicting link is stated against the source the instance reads, which only the
// answer knows.
function namingTheSource(
  kind: SceneRefusalKind,
  source: MetadataSource | null,
  sentence: string | null,
): string | null {
  if (kind === "noIdentityInThisNamespace") return noLinkFromTheInstanceSource("scene", source);
  if (kind === "severalIdentitiesInThisNamespace") {
    return severalLinksFromTheInstanceSource("scene", source);
  }
  return sentence;
}

/** Why a read established nothing about the scene, or null where it did. */
export function sceneReadRefusal(
  kind: SceneRefusalKind,
  source: MetadataSource | null,
): string | null {
  return namingTheSource(kind, source, SENTENCE_FOR_A_READ_REFUSAL[kind]);
}

function verbRefusal(kind: SceneRefusalKind | null, source: MetadataSource | null) {
  return kind === null ? null : namingTheSource(kind, source, SENTENCE_FOR_A_VERB_REFUSAL[kind]);
}

// The states that show a verb took effect. A search leaves the state as it was.
const STATES_ASKED_FOR: Record<SceneVerb, readonly WhisparrEntityState[]> = {
  add: ["unmonitored", "monitored"],
  monitor: ["monitored"],
  unmonitor: ["unmonitored"],
  search: [],
  exclude: ["excluded"],
  removeExclusion: ["notAdded", "unmonitored", "monitored"],
};

export interface SceneActionOutcome {
  /** The last verb, or null where none was pressed. */
  readonly verb: SceneVerb | null;
  /** The state the tab shows, which is read again after every verb. */
  readonly state: WhisparrEntityState;
  /** The last verb produced no answer at all. */
  readonly failed: boolean;
  readonly refusal: SceneRefusalKind | null;
  /** The stored choice the refusal names, or null where it names none. */
  readonly goneChoice: string | null;
  /** The library path the refusal names, or null where it names none. */
  readonly libraryPath: string | null;
  readonly source: MetadataSource | null;
  /** The last search was read back off the instance under its own command id. */
  readonly searchIsWithWhisparr: boolean;
}

/** What the last press did, or null where the tab already shows it. */
export function actionLine(action: SceneActionOutcome): SceneStatusLine | null {
  const unanswered = action.failed || action.refusal === "didNotReachWhisparr";
  if (unanswered && action.verb !== null && STATES_ASKED_FOR[action.verb].includes(action.state)) {
    return null;
  }
  // A failure reads ahead of a refusal: a verb that never arrived cannot also have been declined.
  if (action.failed) return { sentence: CHANGE_DID_NOT_FINISH, failed: true };
  // Exclude can unmonitor the scene before Whisparr refuses to exclude it, so its refusal does not
  // say that nothing was changed.
  const refused =
    action.verb === "exclude" && action.refusal === "instanceRefused"
      ? WHISPARR_REFUSED_THE_READ
      : verbRefusal(action.refusal, action.source);
  if (refused !== null) return { sentence: fillRefusal(refused, action), failed: true };
  if (action.searchIsWithWhisparr) {
    return { sentence: SCENE_SEARCH_IS_WITH_WHISPARR, failed: false };
  }
  return action.verb === "search" && action.refusal === "none"
    ? { sentence: SCENE_SEARCH_NOT_CONFIRMED, failed: true }
    : null;
}

/** How the tab reads while a Link my file run has not ended. */
interface LinkUnderWay {
  readonly sentence: string;
  readonly controlName: string;
  /** Why the control cannot be pressed. */
  readonly reason: string;
}

/** What a Link my file run is doing, or null where none is under way. */
export function linkUnderWay(run: FollowedRun | null): LinkUnderWay | null {
  switch (run?.state) {
    case "pending":
      return {
        sentence: RUN_IS_WAITING,
        controlName: SCENE_LINK_MY_FILE,
        reason: JOB_WAITS_FOR_OTHERS,
      };
    case "running":
      return {
        sentence: RUN_IS_RUNNING,
        controlName: SCENE_LINKING,
        reason: WAITING_FOR_WHISPARR,
      };
    default:
      return null;
  }
}

/** The notice on a file Cove has and Whisparr does not, or null where it does not apply. */
export function fileNotice(
  view: SceneDetailView,
  underWay: LinkUnderWay | null,
): { readonly tone: "problem" | "info"; readonly text: NoticeText } | null {
  if (!view.coveFileNotInWhisparr || !isHeld(view.state)) return null;
  const monitored = view.state === "monitored";
  const body = monitored ? SCENE_FILE_NOTICE_MONITORED : SCENE_FILE_NOTICE_UNMONITORED;
  return {
    // Only a monitored scene downloads by itself.
    tone: monitored ? "problem" : "info",
    text: { title: SCENE_FILE_NOTICE_TITLE, body: underWay?.sentence ?? body },
  };
}

export interface FileLinkOutcome {
  /** The last Link my file press produced no answer at all. */
  readonly failed: boolean;
  readonly refusal: SceneRefusalKind | null;
  readonly source: MetadataSource | null;
  readonly run: FollowedRun | null;
}

/** What the last Link my file press produced. Its result stays once the notice is gone. */
export function fileLinkLine(link: FileLinkOutcome): SceneStatusLine | null {
  if (link.failed) return { sentence: CHANGE_DID_NOT_FINISH, failed: true };
  const refused = verbRefusal(link.refusal, link.source);
  if (refused !== null) return { sentence: refused, failed: true };
  return link.run?.state === "ended"
    ? { sentence: link.run.line, failed: link.run.tone !== "info" }
    : null;
}
