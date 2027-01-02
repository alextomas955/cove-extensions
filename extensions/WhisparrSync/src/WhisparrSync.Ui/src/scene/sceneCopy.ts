// The e2e specs load this module under Node, which resolves only an explicit extension.
import {
  VERB_LABEL,
  counted,
  DELETES_THE_OLD_FILE,
  groupThousands,
  QUALITY_PROFILE,
  sceneExcludeConfirmation,
  SYNC_MY_SCENES_DETAIL,
} from "../common/ui/copy.ts";
import type { SceneBatchVerb } from "../wire";

export const SCENE_BATCH_DETAIL: Record<SceneBatchVerb, string> = {
  sync: SYNC_MY_SCENES_DETAIL,
  monitor: "Only scenes already in Whisparr. Whisparr can then download them.",
  unmonitor: "Stops automatic downloads. Nothing is deleted.",
  search: "Only monitored scenes. Whisparr downloads what it finds.",
  searchBetterFiles: "Also for unmonitored scenes. A better file replaces the old one.",
  exclude: "Whisparr stops monitoring them and does not add them again.",
  removeExclusion: "Monitored studios and performers can then add and monitor them.",
};

export function searchLimitReason(max: number): string {
  return `Select ${groupThousands(max)} or fewer scenes to search.`;
}

export const SCENE_NOT_ADDED =
  "Add this scene to monitor or search for it. Adding it does not download anything.";

export const SCENE_EXCLUDED = "Remove the exclusion to add, monitor or search for this scene.";

export const SCENE_ADD = "Add to Whisparr";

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

export const SCENE_PROFILE_STARTS_NO_SEARCH = "This does not start a search.";

export function sceneProfileExplanation(hasFile: boolean): string {
  const replaces = hasFile ? ", which can replace the file it has" : "";
  return `Used for the next release Whisparr finds${replaces}. ${SCENE_PROFILE_STARTS_NO_SEARCH}`;
}

export const SCENE_PROFILE_NOT_READ = "Cove could not read the quality profile from Whisparr.";

export const SCENE_CAN_DOWNLOAD = {
  monitored: {
    again: "Search can download this scene again.",
    first: "Search can download this scene.",
    better: (cutoff: string) => `Search can replace the file with a better one, up to ${cutoff}.`,
  },
  unmonitored: {
    again: "Monitor and Search can download this scene again.",
    first: "Monitor and Search can download this scene.",
    better: (cutoff: string) =>
      `Monitor and Search can replace the file with a better one, up to ${cutoff}.`,
  },
} as const;

/** While a download of an unmonitored scene runs or waits. */
export const SCENE_MONITOR_CAN_DOWNLOAD_AGAIN = "Monitor can download this scene again.";

export const SCENE_EXCLUDE_UNMONITORS = "Also unmonitors the scene.";

export function downloadPlace(place: number, all: number): string {
  return `${String(place)} of ${String(all)}`;
}

export const DOWNLOAD_REASON_IS_IN_WHISPARR = "The reason is in Whisparr's Activity → Queue.";

export const DOWNLOAD_NEEDS_A_MANUAL_IMPORT = "Finish the import in Whisparr's Activity → Queue.";

export const IMPORT_IS_TRIED_AGAIN =
  "Whisparr tries again by itself. To finish the import now, open Whisparr's Activity → Queue.";

export const DOWNLOAD_IS_IN_THE_QUEUE = "To see this download, open Whisparr's Activity → Queue.";

export const LAST_DOWNLOAD_FAILED = "The last download failed";

export const SCENE_FILE_NOTICE_TITLE = "Whisparr does not have your file";

export const SCENE_FILE_NOTICE_UNMONITORED =
  "Link it so that Whisparr knows you have this scene. Nothing is downloaded.";

export const SCENE_FILE_NOTICE_MONITORED =
  "Whisparr will download this scene again when your indexers have it. Link your file to stop that.";

export const SCENE_LINK_MY_FILE = "Link my file";

export const SCENE_LINKING = "Linking your file";

export function sceneBatchTitle(verb: SceneBatchVerb, count: number): string {
  if (verb === "sync") return `Sync ${counted(count, "scene")}`;
  if (verb === "searchBetterFiles") {
    return count === 1
      ? "Search for a better file for 1 scene"
      : `${VERB_LABEL[verb]} for ${counted(count, "scene")}`;
  }
  return `${VERB_LABEL[verb]} ${verb === "removeExclusion" ? "of " : ""}${counted(count, "scene")}`;
}

// Cove can have the file of a scene Whisparr has none for.
const DOWNLOADS_AN_OWNED_SCENE_AGAIN =
  "If it does not have your file, it downloads the scene again.";

export function sceneBatchMonitorConfirmation(count: number): string {
  return `Whisparr can download ${count === 1 ? "this scene when your indexers have it" : "these scenes when your indexers have them"}. ${DOWNLOADS_AN_OWNED_SCENE_AGAIN}`;
}

export function sceneSearchConfirmation(count: number): string {
  const searches =
    count === 1
      ? "If this scene is monitored, Whisparr searches for it"
      : "Whisparr searches for the monitored scenes";
  return `${searches} and downloads what it finds. ${DOWNLOADS_AN_OWNED_SCENE_AGAIN}`;
}

export function betterFilesConfirmation(count: number): string {
  const scenes = count === 1 ? "the scene if its file is" : "the scenes with a file";
  return `Whisparr searches once for ${scenes} below "Upgrades until", and downloads what it finds. ${DELETES_THE_OLD_FILE}`;
}

export function sceneBatchExcludeConfirmation(count: number): string {
  const them = count === 1 ? "it" : "them";
  return `${sceneExcludeConfirmation(count)}\n\nYou can undo this with ${VERB_LABEL.removeExclusion}, but that does not monitor ${them} again, unless a monitored studio or performer adds ${them}.`;
}
