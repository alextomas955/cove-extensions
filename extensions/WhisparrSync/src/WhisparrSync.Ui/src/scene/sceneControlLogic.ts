import type { SceneBatchVerb, SceneDetailView, SceneDownload, WhisparrEntityState } from "../wire";
import { DOWNLOAD_STAGE, VERB_LABEL } from "../common/ui/copy";
import {
  DOWNLOAD_NEEDS_A_MANUAL_IMPORT,
  DOWNLOAD_REASON_IS_IN_WHISPARR,
  SCENE_ADD,
  SCENE_ADD_DOWNLOADS_NOTHING,
  SCENE_CAN_DOWNLOAD,
  SCENE_EXCLUDE_UNMONITORS,
  SCENE_EXCLUDED,
  SCENE_FILE_NOTICE_MONITORED,
  SCENE_FILE_NOTICE_TITLE,
  SCENE_FILE_NOTICE_UNMONITORED,
  SCENE_NOT_ADDED,
} from "./sceneCopy";
import type { LinkUnderWay } from "./scenePressLogic";
import type { NoticeText } from "../common/ui/Notice";

interface SceneControl {
  readonly verb: SceneBatchVerb;
  readonly label: string;
  readonly variant: "primary" | "ghost";
}

export interface SceneControls {
  /** For a state its name does not explain. */
  readonly explanation: string | null;
  readonly controls: readonly SceneControl[];
  readonly caption: string | null;
  readonly offersExclude: boolean;
  /** What Exclude does here besides excluding the scene. */
  readonly excludeCaption: string | null;
}

const control = (
  verb: SceneBatchVerb,
  variant: SceneControl["variant"] = "ghost",
  label: string = VERB_LABEL[verb],
): SceneControl => ({ verb, label, variant });

export const isHeld = (state: WhisparrEntityState): state is "monitored" | "unmonitored" =>
  state === "monitored" || state === "unmonitored";

export type SceneMark = WhisparrEntityState | "notLinked";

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
      // While Whisparr lacks the file Cove has, monitoring the scene would download it again, so
      // Link my file is the main control.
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
  if (view.download !== null && !downloadHasFailed(view.download)) {
    return { controls: [monitoring], caption: null };
  }
  return { controls: [monitoring, control("search")], caption: downloadCaption(view, state) };
}

// The read names an upgrade limit only when the profile allows upgrades.
function downloadCaption(view: SceneDetailView, state: "monitored" | "unmonitored"): string | null {
  const captions = SCENE_CAN_DOWNLOAD[state];
  if (view.coveFileNotInWhisparr) return captions.again;
  if (view.qualityName === null) return captions.first;
  return view.cutoffName === null ? null : captions.better;
}

const downloadHasFailed = (download: SceneDownload): boolean =>
  download.stage === "downloadFailed" || download.stage === "importFailed";

/** The notice for a download that needs the user, or null for one that goes on by itself. */
export function downloadNotice(download: SceneDownload): NoticeText | null {
  if (download.stage === "importBlocked") {
    return { title: DOWNLOAD_STAGE[download.stage], body: DOWNLOAD_NEEDS_A_MANUAL_IMPORT };
  }
  return downloadHasFailed(download) || download.stage === "warning"
    ? { title: DOWNLOAD_STAGE[download.stage], body: DOWNLOAD_REASON_IS_IN_WHISPARR }
    : null;
}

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
