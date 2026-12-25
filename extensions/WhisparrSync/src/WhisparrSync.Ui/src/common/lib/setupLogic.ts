/**
 * Why a control that changes Whisparr is unavailable, read off the setup checks. The server refuses
 * the same requests until every check passes, so a control that offered one would only be refused.
 */
import type { SetupCheckKind, SetupCheckView, SetupFailureReason } from "../../wire";
import {
  SETUP_COULD_NOT_BE_READ,
  SETUP_COULD_NOT_BE_READ_ELSEWHERE,
  SETUP_IS_BEING_CHECKED,
  SETUP_NEEDS_VIDEOS_VIEW,
  setupIncompleteReason,
  unavailableUntilCheckPasses,
} from "../ui/copy";

/**
 * The setup read as a surface holds it: the last answer, whether the last read failed, and whether
 * Cove refused it for want of a permission, which reading again needs too.
 */
export interface SetupRead {
  readonly view: SetupCheckView | null;
  readonly failed: boolean;
  readonly refused: boolean;
}

/**
 * The reason every Whisparr-changing control states, or null once every check passed. Names the
 * failed check of the step the settings page shows as current: the connection, then the webhook,
 * then the first other failed check, as the server's refusal does.
 *
 * A failed read holds the controls even beside an earlier ready answer, because the query keeps that
 * answer after a later read fails. Before any answer there is nothing to say a check passed.
 *
 * @param sentence how the failed check is named, which differs on the page that lists the checks
 * @param unread what a failed read says, which names Check again only on the page that has it
 */
export function setupBlockReason(
  read: SetupRead,
  sentence: (
    kind: SetupCheckKind | undefined,
    reason?: SetupFailureReason | null,
  ) => string = setupIncompleteReason,
  unread: string = SETUP_COULD_NOT_BE_READ_ELSEWHERE,
): string | null {
  if (read.refused) return SETUP_NEEDS_VIDEOS_VIEW;
  if (read.failed) return unread;
  if (read.view === null) return SETUP_IS_BEING_CHECKED;
  if (read.view.ready) return null;
  const failed = read.view.items.filter((item) => item.state === "failed");
  const step =
    STEP_ORDER.map((kind) => failed.find((item) => item.kind === kind)).find(
      (item) => item !== undefined,
    ) ?? failed.at(0);
  return sentence(step?.kind, step?.reason);
}

const STEP_ORDER: readonly SetupCheckKind[] = ["connection", "callback"];

/**
 * The settings page's reason for a control that only needs Whisparr to answer, or null. Registering
 * the import webhook is one: it is how the webhook check comes to pass.
 */
export function connectionBlockReason(read: SetupRead): string | null {
  if (read.refused) return SETUP_NEEDS_VIDEOS_VIEW;
  if (read.failed) return SETUP_COULD_NOT_BE_READ;
  if (read.view === null) return SETUP_IS_BEING_CHECKED;
  const connectionFailed = read.view.items.some(
    (item) => item.kind === "connection" && item.state === "failed",
  );
  return connectionFailed ? unavailableUntilCheckPasses("connection") : null;
}
