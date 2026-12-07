/**
 * Why a library page could not be answered for, and the one sentence each reason states.
 *
 * One of the server's reasons is settled before anything leaves Cove: nothing is connected. A
 * sentence about reaching Whisparr is false for it.
 */
import {
  NO_WHISPARR_CONNECTED,
  THE_STATUS_READ_DID_NOT_COMPLETE,
  WHISPARR_STATUS_COULD_NOT_BE_READ,
} from "../common/ui/copy";
import type { LibraryStatusRefusalKind } from "../wire";

/**
 * Why a page could not be answered for, including the one reason the browser establishes itself.
 *
 * `LibraryStatusRefusalKind` is the server's vocabulary. A request that produced no body carries a
 * reason of its own rather than one naming a conclusion nobody reached.
 */
export type LibraryPageRefusal = LibraryStatusRefusalKind | "statusCouldNotBeRead";

/**
 * The sentence each refusal states beside the control's name, or null where the page was answered.
 *
 * Total by type, so a reason added to either vocabulary fails the build rather than compiling with
 * no decision made about it.
 */
export const LIBRARY_REFUSAL_SENTENCES: Record<LibraryPageRefusal, string | null> = {
  none: null,
  noInstanceConnected: NO_WHISPARR_CONNECTED,
  instanceUnreachable: WHISPARR_STATUS_COULD_NOT_BE_READ,
  statusCouldNotBeRead: THE_STATUS_READ_DID_NOT_COMPLETE,
};
