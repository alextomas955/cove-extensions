// The e2e specs load this module under Node, which resolves only an explicit extension.
import { counted, dayOf, groupThousands, listWithAnd, resumeAdvice } from "./copy.ts";
import type { FoundRelease, ReleaseFact } from "../../wire";

export const CHOOSE_A_RELEASE = "Choose a release";

export const CHOOSE_DOWNLOADS_ONLY_YOURS = "Choose a release downloads only what you pick.";

/** @param stage of a search that is under way, and null where none is */
export function chooseReleaseSuffix(
  title: string | null,
  stage: "waiting" | "searching" | null,
): string {
  const scene = `for ${title ?? "this scene"}`;
  if (stage === null) return scene;
  return stage === "waiting"
    ? `${scene}. The search waits for other jobs.`
    : `${scene}. Whisparr is still searching.`;
}

export const THIS_SCENE = "This scene";

/** @param day a calendar day, which has no time zone */
export function calendarDay(day: string): string {
  return dayOf(new Date(`${day}T00:00`));
}

export function lengthOf(minutes: number): string {
  return counted(minutes, "minute");
}

export const YOU_HAVE = "You have:";

/** Null where Whisparr says neither. */
export function fileFigures(quality: string | null, sizeBytes: number | null): string | null {
  const figures = [quality, sizeBytes === null ? null : sizeOf(sizeBytes)].filter(
    (figure) => figure !== null,
  );
  return figures.length === 0 ? null : figures.join(", ");
}

/** Null where the scene has nothing to compare with. */
export function howToCheck(hasPicture: boolean, hasLength: boolean): string | null {
  const facts = [hasPicture ? "the pictures" : null, hasLength ? "the length" : null].filter(
    (fact) => fact !== null,
  );
  return facts.length === 0
    ? null
    : `To check a release, open its page and compare ${listWithAnd(facts)} with this scene.`;
}

export function openAt(indexer: string): string {
  return `Open at ${indexer}`;
}

export function downloadedBefore(at: string, hasFailed: boolean): string {
  const said = `Whisparr already downloaded this on ${dayOf(new Date(at))}.`;
  return hasFailed ? `${said} That download failed.` : said;
}

export const SEARCH_AGAIN = "Search again";

const KEPT_FOR = "up to 25 minutes";

const MINUTE_MS = 60_000;
const HOUR_MS = 60 * MINUTE_MS;
const DAY_MS = 24 * HOUR_MS;

function timeAgo(iso: string, nowMs: number): string {
  const minutes = Math.floor((nowMs - Date.parse(iso)) / MINUTE_MS);
  return minutes < 1 ? "just now" : `${counted(minutes, "minute")} ago`;
}

export function releasesFound(count: number, searchedAt: string, nowMs: number): string {
  return `${counted(count, "release")}, found ${timeAgo(searchedAt, nowMs)}. Cove keeps this list for ${KEPT_FOR}.`;
}

export const SEARCH_WAITS = {
  title: "The search waits for other jobs in Cove",
  body: "It starts by itself when they are done, and it downloads nothing. You can close this dialog.",
};

export const SEARCH_RUNS = {
  title: "Whisparr is asking your indexers for releases",
  body: "This takes from 5 seconds to 2 minutes and downloads nothing. You can close this dialog. The search goes on.",
};

export const SEARCH_STOPPED = {
  title: "The search was stopped",
  body: "It was stopped in Cove's Jobs before it ended. Search again to see the releases.",
};

export const LIST_TOO_OLD = {
  title: "This list is too old",
  body: `Cove keeps a list for ${KEPT_FOR}. Search again to see the releases.`,
};

export const NO_RELEASE_FITS = {
  title: "No release looks like this scene",
  body: "Whisparr found releases, but their names do not fit.",
};

export const NO_RELEASE_FOUND = {
  title: "Whisparr found no release",
  body: "None of your indexers gave a release for this scene. You can search again later.",
};

export function searchedAgo(searchedAt: string, nowMs: number): string {
  return `Searched ${timeAgo(searchedAt, nowMs)}.`;
}

export const WHISPARR_DID_NOT_ANSWER = {
  title: "Whisparr did not answer",
  body: "Check that Whisparr is running. Then search again.",
};

export const COVE_DID_NOT_ANSWER = {
  title: "Cove did not answer",
  body: "Check that Cove is running. Then search again.",
};

export const NO_INDEXER_ALLOWS_IT = {
  title: "No indexer allows a search by hand",
  body: "Open an indexer in Whisparr's Settings → Indexers and turn on Enable Interactive Search. Then search again.",
};

export function searchIsPaused(canResume: boolean): { title: string; body: string } {
  return {
    title: "Nothing was searched, because downloads are paused",
    body: resumeAdvice(canResume),
  };
}

export const NO_LONGER_IN_WHISPARR = {
  title: "This scene is no longer in Whisparr",
  body: "Reload the page.",
};

export const NOT_IN_WHISPARR_YET = {
  title: "Whisparr does not have this scene yet",
  body: "To search, Cove must add it to Whisparr first. Cove adds it unmonitored, and adding it downloads nothing.",
};

export const ADD_AND_SEARCH = "Add and search";

export const SCENE_ON_EXCLUSION_LIST = {
  title: "This scene is on Whisparr's exclusion list",
  body: "Remove the exclusion to search for releases.",
};

export function likelyMatches(count: number): { title: string; body: string } {
  return count === 1
    ? {
        title: "Likely match",
        body: "The name fits this scene, or Whisparr matched it. Cove cannot be sure, so read the name first.",
      }
    : {
        title: "Likely matches",
        body: "The names fit this scene, or Whisparr matched them. Cove cannot be sure, so read the names first.",
      };
}

export function possibleMatches(count: number): { title: string; body: string } {
  return count === 1
    ? {
        title: "Possible match",
        body: "This release fits the scene, but it has another date, or Whisparr matched it to another scene.",
      }
    : {
        title: "Possible matches",
        body: "These releases fit the scene, but they have another date, or Whisparr matched them to another scene.",
      };
}

export function otherReleases(count: number, shown: boolean): string {
  return `${shown ? "Hide" : "Show"} ${counted(count, "other release")}`;
}

export function othersAreOtherScenes(count: number): string {
  return count === 1
    ? "This is nearly always another scene."
    : "These are nearly always another scene.";
}

const matches = (count: number, kind: string) =>
  `${groupThousands(count)} ${kind} ${count === 1 ? "match" : "matches"}`;

/** What a screen reader says once the search ends. */
export function searchResult(all: number, likely: number, possible: number): string {
  const fits = [
    likely === 0 ? null : matches(likely, "likely"),
    possible === 0 ? null : matches(possible, "possible"),
  ].filter((part) => part !== null);
  return `Whisparr found ${counted(all, "release")}. ${fits.length === 0 ? NO_RELEASE_FITS.title : listWithAnd(fits)}.`;
}

const SIZE_UNITS = ["B", "KB", "MB", "GB", "TB"];

/** As Cove writes a size. */
export function sizeOf(bytes: number): string {
  const unit =
    bytes < 1 ? 0 : Math.min(SIZE_UNITS.length - 1, Math.floor(Math.log(bytes) / Math.log(1024)));
  return `${String(Number((bytes / 1024 ** unit).toFixed(1)))} ${SIZE_UNITS[unit]}`;
}

export function ageOf(publishedAt: string, nowMs: number): string {
  const age = nowMs - Date.parse(publishedAt);
  const days = Math.floor(age / DAY_MS);
  if (days < 1) return `${counted(Math.max(1, Math.floor(age / HOUR_MS)), "hour")} old`;
  return days < 365
    ? `${counted(days, "day")} old`
    : `${counted(Math.floor(days / 365), "year")} old`;
}

const USENET = "Usenet";

/** Null for a torrent whose indexer gives no numbers. */
export function peersOf({
  fromUsenet,
  seeders,
  leechers,
}: Pick<FoundRelease, "fromUsenet" | "seeders" | "leechers">): string | null {
  if (fromUsenet) return USENET;
  const peers = [
    seeders === null ? null : counted(seeders, "seeder"),
    leechers === null ? null : counted(leechers, "leecher"),
  ].filter((part) => part !== null);
  return peers.length === 0 ? null : peers.join(", ");
}

const FACT_NAME: Record<Exclude<ReleaseFact, "matchedByWhisparr">, string> = {
  title: "title",
  sceneNumber: "scene number",
  studio: "studio",
  performer: "performer",
  date: "date",
};

/** Null where the name of the release says nothing of the scene. */
export function sameFacts(facts: readonly ReleaseFact[]): string | null {
  const names = facts.filter((fact) => fact !== "matchedByWhisparr").map((fact) => FACT_NAME[fact]);
  return names.length === 0 ? null : `Same ${listWithAnd(names)}`;
}

export const MATCHED_TO_THIS_SCENE = "Whisparr matched it to this scene";

export const MATCHED_TO_ANOTHER_SCENE = "Whisparr matched it to another scene";

export function otherDate(date: string): string {
  return `Other date, ${date}`;
}

export const WHISPARR_ACCEPTS = "Whisparr accepts this release.";

export const WHISPARR_REFUSES = "Whisparr refuses this release:";

export const DOWNLOAD = "Download";

export const SENT = "Sent";

/** @param on what shows the download once Whisparr has it */
export function sentToTheClient(on: "tab" | "card"): string {
  return `Whisparr gave it to the download client. The ${on === "tab" ? "Whisparr tab" : "card"} shows the progress.`;
}

const notDownloaded = (why: string) => `Not downloaded. ${why}`;

export const NOT_DOWNLOADED = {
  listIsTooOld: notDownloaded("Whisparr no longer has this list. Search again."),
  indexer: notDownloaded(
    "The indexer did not give the release. Choose another release, or try again later.",
  ),
  client: notDownloaded(
    "No download client took this release. Check Whisparr's Settings → Download Clients.",
  ),
  refused: notDownloaded(
    "Whisparr refused the download. Choose another release, or try again later.",
  ),
  excluded: notDownloaded(
    "This scene is on Whisparr's exclusion list. Remove the exclusion, then try again.",
  ),
  unreachable: notDownloaded("Cove could not reach Whisparr. Check that Whisparr is running."),
  cove: notDownloaded("Cove could not send it to Whisparr. Try again."),
};

export function notDownloadedWhilePaused(canResume: boolean): string {
  return `Not downloaded, because downloads are paused. ${resumeAdvice(canResume)}`;
}

export const DOWNLOAD_NOT_CONFIRMED =
  "Whisparr did not answer, so the download can be running. Look in Whisparr's Activity → Queue before you try again.";

export interface DownloadQuestion {
  readonly title: string;
  readonly confirm: string;
  readonly message: string;
  /** Cove cannot undo it: another scene's file, or a file that Whisparr replaces. */
  readonly destructive: boolean;
}

const WRONG_FILE = "If it is another scene, Whisparr links the wrong file to this scene.";

const REPLACES_THE_FILE =
  'Whisparr has a file for this scene. If the new file is better, Whisparr replaces the old one and deletes it. You cannot get the old file back, unless "Recycling Bin" is set in Whisparr.';

function sameFileAgain(at: string, hasFailed: boolean): string {
  const said = `Whisparr already downloaded this release on ${dayOf(new Date(at))}.`;
  return `${said} ${hasFailed ? "That download failed." : "You get the same file again."}`;
}

const MAY_ALREADY_HAVE_IT = "You may already have this scene in Cove.";

function whyItCanBeWrong(release: FoundRelease, scene: string): string {
  const matched = release.facts.includes("matchedByWhisparr");
  // Beside a match of Whisparr, a studio or a date alone does not say that the name fits.
  const nameFits =
    !matched || release.facts.includes("title") || release.facts.includes("sceneNumber");
  const fits = nameFits ? `The name fits ${scene}` : `Whisparr matched this release to ${scene}`;
  if (release.otherDate !== null) {
    const date = `its date, ${release.otherDate}, is not the date of the scene`;
    return release.matchedToAnotherScene
      ? `${fits}, but ${date}, and Whisparr matched it to another scene. ${WRONG_FILE}`
      : `${fits}, but ${date}. ${WRONG_FILE}`;
  }
  if (release.matchedToAnotherScene) {
    return `${fits}, but Whisparr matched it to another scene. If Whisparr is right, it links the wrong file to this scene.`;
  }
  return matched && nameFits
    ? `${fits} and Whisparr matched it, but Cove cannot be sure. ${WRONG_FILE}`
    : `${fits}, but Cove cannot be sure. ${WRONG_FILE}`;
}

export function downloadQuestion(
  release: FoundRelease,
  {
    title,
    hasFile,
    mayBeOwned,
  }: { readonly title: string | null; readonly hasFile: boolean; readonly mayBeOwned: boolean },
): DownloadQuestion {
  const scene = title === null ? "this scene" : `"${title}"`;
  const other = release.match === "other";
  return {
    title: other ? "Download a release that does not fit" : "Download this release",
    confirm: other ? "Download anyway" : DOWNLOAD,
    destructive: other || hasFile,
    message: [
      release.title,
      other
        ? `This is probably not ${scene}. Whisparr then downloads another scene and links the wrong file to this scene.`
        : whyItCanBeWrong(release, scene),
      release.downloadedAt === null
        ? null
        : sameFileAgain(release.downloadedAt, release.downloadFailed),
      hasFile ? REPLACES_THE_FILE : null,
      mayBeOwned ? MAY_ALREADY_HAVE_IT : null,
    ]
      .filter((part) => part !== null)
      .join("\n\n"),
  };
}
