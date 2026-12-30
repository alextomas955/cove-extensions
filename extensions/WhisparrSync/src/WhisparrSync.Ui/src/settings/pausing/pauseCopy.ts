export const PAUSE_DOWNLOADS = "Pause downloads";

export const RESUME_DOWNLOADS = "Resume downloads";

export const PAUSE_AGAIN = "Pause again";

export const PAUSE_REACH =
  "Stops new downloads in all of Whisparr, not only for the scenes from Cove. Everything stays monitored.";

export const DOWNLOADS_ARE_ON = "Downloads are on";

export const DOWNLOADS_ARE_ON_DETAIL =
  "Whisparr looks for new releases and searches automatically.";

export const AUTOMATIC_SEARCH_IS_OFF = "Automatic search is off in Whisparr's Settings → Indexers.";

export const NEW_RELEASES_ARE_OFF =
  "Looking for new releases is off in Whisparr's Settings → Indexers.";

export const NO_INDEXERS = "Whisparr has no indexers";

export const NO_INDEXERS_DETAIL =
  "Nothing can download until you add one in Whisparr's Settings → Indexers.";

/** @param day the user's calendar day */
export function pausedSince(day: string): string {
  return `Paused since ${day}`;
}

export const PAUSED_DETAIL =
  "Whisparr does not look for new releases and does not search automatically. Downloads that had already started continue.";

export const NOT_COMPLETE = "The pause is not complete";

/** @param day the user's calendar day */
export function notCompleteDetail(day: string): string {
  return `Cove paused downloads on ${day}. Search in Cove stays off until you resume.`;
}

export const PROWLARR_TURNS_SEARCH_ON =
  'Prowlarr turns automatic search on again about every 6 hours, unless its Sync Level in Settings → Apps is "Add and Remove Only".';

export const OFF_IN_WHISPARR = "Downloads are off in Whisparr";

export const OFF_IN_WHISPARR_DETAIL =
  "They were turned off in Whisparr, not with Cove. To turn them on, open Whisparr's Settings → Indexers.";

export const PAUSE_NOT_READ = "Cove could not read this";

export const PAUSE_NOT_KNOWN = "Cove cannot tell if downloads are on or paused.";

/** @param day the user's calendar day */
export function heldPauseNotKnown(day: string): string {
  return `Cove paused downloads on ${day}, but cannot tell if they are still paused.`;
}

export const PAUSE_CONFIRMATION =
  "This pauses all of Whisparr, not only the scenes from Cove. Whisparr stops looking for new releases and stops automatic searches.\n\nDownloads that have started continue. Everything stays monitored.";

export const RESUME_CONFIRMATION =
  "Whisparr looks for releases again within a minute. For every scene you monitor, it can also download releases that came out during the pause.\n\nThis applies to all of Whisparr, not only the scenes from Cove.";

export const PAUSE_STATE_AFTER_NO_ANSWER =
  "Whisparr did not answer in time. This is its state now.";

export const PAUSE_NOT_STORED =
  "Nothing was changed, because Cove could not save the pause. Try again.";

/** Under the address field, while the address in it is not the stored one. */
export const RESUME_THE_OLD_ONE_FIRST =
  "Downloads are paused. If this is another Whisparr, resume the old one first.";
