// The e2e specs load this module under Node, which resolves only an explicit extension.
import {
  VERB_LABEL,
  counted,
  groupThousands,
  QUALITY_PROFILE,
  SYNC_MY_SCENES_DETAIL,
} from "../common/ui/copy.ts";
import type { SceneBatchVerb } from "../wire";

export const SCENE_BATCH_DETAIL: Record<SceneBatchVerb, string> = {
  sync: SYNC_MY_SCENES_DETAIL,
  monitor: "Only scenes in Whisparr. They can download.",
  unmonitor: "Stops automatic downloads. Nothing is deleted.",
  search: "Only monitored scenes. Whisparr downloads what it finds.",
  searchBetterFiles: "Monitored or not. A better file replaces the old one.",
  exclude: "Whisparr stops monitoring them and does not add them again.",
  removeExclusion: "Whisparr can add them again.",
};

export function searchLimitReason(max: number): string {
  return `Select ${groupThousands(max)} or fewer scenes to search.`;
}

export const SCENE_NOT_ADDED =
  "Whisparr does not have this scene. Add it to monitor it or to search for it.";

export const SCENE_EXCLUDED =
  "This scene is on Whisparr's exclusion list. Remove the exclusion to add, monitor or search for it.";

export const SCENE_ADD = "Add to Whisparr";

export const SCENE_ADD_DOWNLOADS_NOTHING = "Adding a scene downloads nothing.";

export const FACT_TYPE = "Type";

export const TYPE_MOVIE = "Movie";

export const MOVIES_ARE_MANAGED_IN_WHISPARR = "Movies are managed in Whisparr.";

export const MOVIE_NO_LONGER_IN_WHISPARR =
  "Whisparr no longer has this movie. You can add it again in Whisparr.";

export const SCENE_FACT_QUALITY = "File quality";

/** Whether Whisparr's own fingerprint check says that the file is this scene. */
export const SCENE_FACT_FINGERPRINT = "Fingerprint";

export const SCENE_FINGERPRINT_DIFFERS = "Does not match";

export const SCENE_FACT_UPGRADES = "Upgrades until";

export const SCENE_PROFILE_CHANGE = "Change the quality profile";

export function sceneProfileControl(name: string): string {
  return `${QUALITY_PROFILE}: ${name}. Change`;
}

export const SCENE_PROFILE_USE =
  "Whisparr uses it for the next release it finds. It does not search now.";

export function sceneProfileExplanation(hasFile: boolean): string {
  return hasFile
    ? "Whisparr uses it for the next release it finds, also to replace the file it has. It does not search now."
    : SCENE_PROFILE_USE;
}

export const SCENE_PROFILE_NOT_READ = "Cove could not read the quality profile from Whisparr.";

export const SCENE_CAN_DOWNLOAD = {
  monitored: {
    again: "Search can download this scene again.",
    first: "Search can download this scene.",
    better: "Search can download a better file, up to the quality in Upgrades until.",
  },
  unmonitored: {
    again: "Monitor and Search can download this scene again.",
    first: "Monitor and Search can download this scene.",
    better: "Monitor and Search can download a better file, up to the quality in Upgrades until.",
  },
} as const;

/** While a download of an unmonitored scene runs or waits. */
export const SCENE_MONITOR_CAN_DOWNLOAD_AGAIN = "Monitor can download this scene again.";

export const SCENE_EXCLUDE_UNMONITORS = "Exclude also unmonitors it.";

export function downloadPlace(place: number, all: number): string {
  return `${String(place)} of ${String(all)}`;
}

export const DOWNLOAD_REASON_IS_IN_WHISPARR = "The reason is in Whisparr's Activity → Queue.";

export const DOWNLOAD_NEEDS_A_MANUAL_IMPORT =
  "Whisparr downloaded this scene but did not import it. Finish the import in Whisparr's Activity → Queue.";

export const IMPORT_IS_TRIED_AGAIN =
  "Whisparr tries again by itself. To finish the import now, open Whisparr's Activity → Queue.";

export const DOWNLOAD_IS_IN_THE_QUEUE = "To see this download, open Whisparr's Activity → Queue.";

export const LAST_DOWNLOAD_FAILED = "The last download failed";

export const SCENE_FILE_NOTICE_TITLE = "Whisparr does not have your file";

export const SCENE_FILE_NOTICE_UNMONITORED =
  "Link it so that Whisparr knows you have this scene. Nothing is downloaded.";

export const SCENE_FILE_NOTICE_MONITORED =
  "Whisparr downloads this scene again when your indexers offer it. Link your file to stop that.";

export const SCENE_LINK_MY_FILE = "Link my file";

export const SCENE_LINKING = "Linking your file";

export function sceneBatchTitle(verb: SceneBatchVerb, count: number): string {
  if (verb === "sync") return `Sync ${counted(count, "scene")}`;
  if (verb === "searchBetterFiles") {
    return count === 1
      ? "Search for a better file of 1 scene"
      : `${VERB_LABEL[verb]} of ${counted(count, "scene")}`;
  }
  return `${VERB_LABEL[verb]} ${verb === "removeExclusion" ? "of " : ""}${counted(count, "scene")}`;
}

// Cove can have the file of a scene Whisparr has none for.
const DOWNLOADS_AN_OWNED_SCENE_AGAIN =
  "If it does not have your file, it downloads the scene again.";

export function sceneBatchMonitorConfirmation(count: number): string {
  return `Whisparr can download ${count === 1 ? "this scene when your indexers offer it" : "these scenes when your indexers offer them"}. ${DOWNLOADS_AN_OWNED_SCENE_AGAIN}`;
}

export function sceneSearchConfirmation(count: number): string {
  return `Whisparr searches for ${count === 1 ? "the scene if it monitors it" : "the scenes that it monitors"} and downloads what it finds. ${DOWNLOADS_AN_OWNED_SCENE_AGAIN}`;
}

const DELETES_THE_OLD_FILE =
  'When Whisparr downloads a better file, it deletes the old one, also if you added it yourself. You cannot get the old file back, unless "Recycling Bin" is set in Whisparr.';

export function betterFilesConfirmation(count: number): string {
  return `${DELETES_THE_OLD_FILE} ${
    count === 1
      ? "Whisparr searches once for the scene if its file is below the quality in Upgrades until, and downloads what it finds. It does not start to monitor the scene."
      : "Whisparr searches once for the scenes whose file is below the quality in Upgrades until, and downloads what it finds. It does not start to monitor them."
  }`;
}
