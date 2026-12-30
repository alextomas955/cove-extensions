/** The server refuses every change to Whisparr until every setup check passes. */
import type {
  MetadataSource,
  SetupCheckKind,
  SetupCheckView,
  SetupFailureReason,
} from "../../wire";
import {
  SETUP_COULD_NOT_BE_READ_ELSEWHERE,
  SETUP_IS_BEING_CHECKED,
  SETUP_NEEDS_VIDEOS_VIEW,
  setupIncompleteReason,
} from "../ui/copy";
import { isPermissionRefusal } from "./wireErrors";

/**
 * `notPermitted` is a read that Cove refused for want of a permission, which reading again needs
 * too.
 */
export type SetupState =
  | {
      readonly kind: "ready";
      readonly sentence: null;
      readonly limits: Pick<SetupCheckView, "maxSelected" | "maxSearched">;
      readonly source: MetadataSource | null;
      readonly downloadsPaused: boolean;
    }
  | { readonly kind: "checking" | "notPermitted" | "unread"; readonly sentence: string }
  | {
      readonly kind: "failed";
      /**
       * The failed check of the step the settings page shows as current: the connection, then the
       * webhook, then the first other one. Undefined where the answer named none.
       */
      readonly check: SetupCheckKind | undefined;
      readonly reason: SetupFailureReason | null;
      readonly sentence: string;
    };

export type ReadySetup = Extract<SetupState, { readonly kind: "ready" }>;

const STEP_ORDER: readonly SetupCheckKind[] = ["connection", "callback"];

/**
 * A failed read holds the controls even beside an earlier ready answer, because a query keeps that
 * answer after a later read fails.
 */
export function setupStateOf(view: SetupCheckView | undefined, error: unknown): SetupState {
  if (isPermissionRefusal(error)) {
    return { kind: "notPermitted", sentence: SETUP_NEEDS_VIDEOS_VIEW };
  }
  if (error !== null) return { kind: "unread", sentence: SETUP_COULD_NOT_BE_READ_ELSEWHERE };
  if (view === undefined) return { kind: "checking", sentence: SETUP_IS_BEING_CHECKED };
  if (view.ready) {
    const { source, downloadsPaused } = view;
    return { kind: "ready", sentence: null, limits: view, source, downloadsPaused };
  }

  const failed = view.items.filter((item) => item.state === "failed");
  const step =
    STEP_ORDER.map((kind) => failed.find((item) => item.kind === kind)).find(
      (item) => item !== undefined,
    ) ?? failed.at(0);
  const reason = step?.reason ?? null;
  return {
    kind: "failed",
    check: step?.kind,
    reason,
    sentence: setupIncompleteReason(step?.kind, reason),
  };
}

/** The source Whisparr uses, and null where that was not read. */
export function sourceIn(setup: SetupState): MetadataSource | null {
  return setup.kind === "ready" ? setup.source : null;
}

/** Whether Cove holds a pause of Whisparr's downloads, and false where that was not read. */
export function pausedIn(setup: SetupState): boolean {
  return setup.kind === "ready" && setup.downloadsPaused;
}

/**
 * Other reads answer a refused key the same as another fault, and a Whisparr that is too old the same
 * as none, so the setup says it.
 */
export function connectionSentence(setup: SetupState): string | null {
  return setup.kind === "failed" &&
    (setup.reason === "keyRejected" || setup.reason === "versionTooOld")
    ? setup.sentence
    : null;
}
