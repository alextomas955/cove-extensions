/** The sentences of the scene tab and of a selection of videos. */
import type { SceneBatchVerb } from "../wire";
// The e2e specs load this module under Node, which resolves only an explicit extension.
import { VERB_LABEL, counted, groupThousands } from "../common/ui/copy.ts";

/** What each row over a video selection does. */
export const SCENE_BATCH_DETAIL: Record<SceneBatchVerb, string> = {
  add: "Nothing is monitored or downloaded.",
  monitor: "Only scenes in Whisparr. They can download.",
  unmonitor: "Stops automatic downloads. Nothing is deleted.",
  search: "Only monitored scenes. Whisparr downloads what it finds.",
  exclude: "Whisparr stops monitoring them and does not add them again.",
  removeExclusion: "Whisparr can add them again.",
};

/** Why the Search row is unavailable over a video selection larger than one search may hold. */
export function searchLimitReason(max: number): string {
  return `Select ${groupThousands(max)} or fewer scenes to search.`;
}

/** What the scene tab says of a scene Whisparr does not have. */
export const SCENE_NOT_ADDED =
  "Whisparr does not have this scene. Add it to monitor it or to search for it.";

/** What the scene tab says of a scene on Whisparr's exclusion list. */
export const SCENE_EXCLUDED =
  "This scene is on Whisparr's exclusion list. Remove the exclusion to add, monitor or search for it.";

/** The scene tab's control that adds the scene. */
export const SCENE_ADD = "Add to Whisparr";

/** The caption under {@link SCENE_ADD}. */
export const SCENE_ADD_DOWNLOADS_NOTHING = "Adding a scene downloads nothing.";

/** The label on the scene tab's quality row, which names the file Whisparr has. */
export const SCENE_FACT_QUALITY = "File quality";

/** The label on the scene tab's profile row. */
export const SCENE_FACT_PROFILE = "Quality profile";

/** The label on the row naming the quality a profile stops upgrading at, in Whisparr's words. */
export const SCENE_FACT_UPGRADES = "Upgrades until";

/** The scene was read and its quality profile was not. */
export const SCENE_PROFILE_NOT_READ = "Cove could not read the quality profile from Whisparr.";

/**
 * What a press on the scene tab can download: the scene again where Cove has a file Whisparr lacks,
 * the scene for the first time where neither has one, or a better file.
 */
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

/** What else Exclude does on a scene Whisparr monitors, after {@link SCENE_CAN_DOWNLOAD}. */
export const SCENE_EXCLUDE_UNMONITORS = "Exclude also unmonitors it.";

/** Where Whisparr states why a download or its import went wrong. */
export const DOWNLOAD_REASON_IS_IN_WHISPARR = "The reason is in Whisparr's Activity → Queue.";

/** What to do about a download Whisparr did not import by itself. */
export const DOWNLOAD_NEEDS_A_MANUAL_IMPORT =
  "Whisparr downloaded this scene but did not import it. Finish the import in Whisparr's Activity → Queue.";

/** Heads the scene tab's notice on a file Cove has and Whisparr does not. */
export const SCENE_FILE_NOTICE_TITLE = "Whisparr does not have your file";

/** That notice's text on a scene Whisparr does not monitor. */
export const SCENE_FILE_NOTICE_UNMONITORED =
  "Link it so that Whisparr knows you have this scene. Nothing is downloaded.";

/** That notice's text on a scene Whisparr monitors. */
export const SCENE_FILE_NOTICE_MONITORED =
  "Whisparr downloads this scene again when your indexers offer it. Link your file to stop that.";

/** The scene tab's control that hands the file Cove has to Whisparr's entry for the scene. */
export const SCENE_LINK_MY_FILE = "Link my file";

/** The same control while its job runs. */
export const SCENE_LINKING = "Linking your file";

/** A chosen row and the selection it covers, heading its confirmation and its result. */
export function sceneBatchTitle(verb: SceneBatchVerb, count: number): string {
  return `${VERB_LABEL[verb]} ${verb === "removeExclusion" ? "of " : ""}${counted(count, "scene")}`;
}

// Cove can have the file of a scene Whisparr has none for.
const DOWNLOADS_AN_OWNED_SCENE_AGAIN =
  "If it does not have your file, it downloads the scene again.";

/** What the confirmation in front of a video selection's monitor states. */
export function sceneBatchMonitorConfirmation(count: number): string {
  return `Whisparr can download ${count === 1 ? "this scene when your indexers offer it" : "these scenes when your indexers offer them"}. ${DOWNLOADS_AN_OWNED_SCENE_AGAIN}`;
}

/** What the confirmation in front of a video selection's search states. */
export function sceneSearchConfirmation(count: number): string {
  return `Whisparr searches for ${count === 1 ? "the scene if it monitors it" : "the scenes that it monitors"} and downloads what it finds. ${DOWNLOADS_AN_OWNED_SCENE_AGAIN}`;
}

/** What the confirmation in front of a video selection's exclusion states. */
export function sceneExcludeConfirmation(count: number): string {
  const [these, them] = count === 1 ? ["this scene", "it"] : ["these scenes", "them"];
  return `Whisparr stops monitoring ${these} and does not add ${them} again, even for a monitored studio or performer. No file is deleted. ${VERB_LABEL.removeExclusion} does not monitor ${them} again.`;
}
