import type { DownloadsPauseResult, DownloadsPauseView } from "../../wire";
import type { Press } from "../../common/lib/press";
import { describeRefusal } from "../../common/lib/refusal";
import { CHANGE_WAS_REFUSED, COULD_NOT_REACH_WHISPARR, dayOf } from "../../common/ui/copy";
import type { LineMark } from "../../common/ui/MarkedLine";
import { noticeTextOf } from "../../common/ui/Notice";
import type { Outcome } from "../../common/ui/OutcomeLine";
import { hasFailed, requestFailure } from "../changeFailure";
import {
  AUTOMATIC_SEARCH_IS_OFF,
  DOWNLOADS_ARE_ON,
  DOWNLOADS_ARE_ON_DETAIL,
  heldPauseNotKnown,
  NEW_RELEASES_ARE_OFF,
  NO_INDEXERS,
  NO_INDEXERS_DETAIL,
  NOT_COMPLETE,
  notCompleteDetail,
  OFF_IN_WHISPARR,
  OFF_IN_WHISPARR_DETAIL,
  PAUSE_NOT_KNOWN,
  PAUSE_NOT_STORED,
  PAUSE_STATE_AFTER_NO_ANSWER,
  PAUSED_DETAIL,
  pausedOn,
  pausedSince,
  PROWLARR_TURNS_SEARCH_ON,
} from "./pauseCopy";

export type PauseAsk = "pause" | "resume";

export type PausePress = Press<PauseAsk, DownloadsPauseResult>;

export interface PauseStatus {
  readonly mark: LineMark;
  readonly title: string;
  /** Null where the title says all that is known. */
  readonly detail: string | null;
  readonly note: string | null;
}

export const OWN_READ_FAILED: PauseStatus = {
  mark: "problem",
  title: PAUSE_NOT_KNOWN,
  detail: null,
  note: null,
};

export function pauseStatus(view: DownloadsPauseView): PauseStatus {
  const { pausedAtUtc } = view;
  // Every state that names the day has one.
  const day = pausedAtUtc === null ? "" : dayOf(new Date(pausedAtUtc));
  switch (view.state) {
    case "running":
      return { mark: "done", title: DOWNLOADS_ARE_ON, detail: whatRuns(view), note: null };
    case "partlyPaused":
      return {
        mark: "problem",
        title: NOT_COMPLETE,
        detail: notCompleteDetail(day),
        note:
          view.searchesAutomatically === true && view.hasProwlarrIndexer === true
            ? PROWLARR_TURNS_SEARCH_ON
            : null,
      };
    case "paused":
      return { mark: "paused", title: pausedSince(day), detail: PAUSED_DETAIL, note: null };
    case "offInWhisparr":
      return { mark: "info", title: OFF_IN_WHISPARR, detail: OFF_IN_WHISPARR_DETAIL, note: null };
    case "noIndexers":
      return { mark: "problem", title: NO_INDEXERS, detail: NO_INDEXERS_DETAIL, note: null };
    case "notRead": {
      // The general sentence sends the user to this page. The setup above says what is wrong.
      if (view.notReadBecause === "notConfigured") {
        return { ...OWN_READ_FAILED, detail: pausedAtUtc === null ? null : pausedOn(day) };
      }
      const { title, body } = noticeTextOf(whyNotRead(view));
      const known = pausedAtUtc === null ? `${PAUSE_NOT_KNOWN}.` : heldPauseNotKnown(day);
      return {
        mark: "problem",
        title,
        detail: body === null ? known : `${known} ${body}`,
        note: null,
      };
    }
  }
}

function whatRuns({ readsNewReleases, searchesAutomatically }: DownloadsPauseView): string {
  if (readsNewReleases !== true) return NEW_RELEASES_ARE_OFF;
  return searchesAutomatically === true ? DOWNLOADS_ARE_ON_DETAIL : AUTOMATIC_SEARCH_IS_OFF;
}

function whyNotRead({ notReadBecause }: DownloadsPauseView): string {
  const about = { kind: "scene", source: null } as const;
  return describeRefusal({ kind: notReadBecause }, about, "read") ?? COULD_NOT_REACH_WHISPARR;
}

/**
 * @param view the settings as they were read last
 * @returns null where the status already shows what came of the press, and once a later read finds
 * another state than the one the press left
 */
export function pauseOutcome(press: PausePress, view: DownloadsPauseView): Outcome | null {
  if (press.kind === "atRest" || press.kind === "inFlight") return null;
  const askedFor = press.sent === "pause" ? "paused" : "running";
  if (view.state === "notRead" || view.state === askedFor) return null;
  if (hasFailed(press)) return { mark: "problem", sentence: requestFailure(press) };
  const { outcome, pause } = press.answer;
  if (pause.state !== view.state) return null;
  switch (outcome) {
    case "done":
    case "nothingPaused":
      return null;
    case "notStored":
      return { mark: "problem", sentence: PAUSE_NOT_STORED };
    case "notAnswered":
      return { mark: "problem", sentence: PAUSE_STATE_AFTER_NO_ANSWER };
    case "refused":
      return { mark: "problem", sentence: CHANGE_WAS_REFUSED };
  }
}
