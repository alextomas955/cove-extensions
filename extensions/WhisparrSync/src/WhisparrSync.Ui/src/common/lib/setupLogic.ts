/**
 * Why a control that changes Whisparr is unavailable, read off the setup checks. The server refuses
 * the same requests until every check passes, so a control that offered one would only be refused.
 */
import type { SetupCheckView } from "../../wire";
import { SETUP_COULD_NOT_BE_READ, SETUP_IS_BEING_CHECKED, setupIncompleteReason } from "../ui/copy";

/** The setup read as a surface holds it: the last answer, and whether the last read failed. */
export interface SetupRead {
  readonly view: SetupCheckView | null;
  readonly failed: boolean;
}

/**
 * The reason every Whisparr-changing control states, or null once every check passed. Names the
 * first failed check, because the checks run in order and a later one may depend on it.
 *
 * A failed read holds the controls even beside an earlier ready answer, because the query keeps that
 * answer after a later read fails. Before any answer there is nothing to say a check passed.
 */
export function setupBlockReason(read: SetupRead): string | null {
  if (read.failed) return SETUP_COULD_NOT_BE_READ;
  if (read.view === null) return SETUP_IS_BEING_CHECKED;
  if (read.view.ready) return null;
  return setupIncompleteReason(read.view.items.find((item) => item.state === "failed")?.kind);
}

/**
 * The reason for the import webhook registration, or null. Registering is how the webhook check
 * comes to pass, so only a failed connection check stops it.
 */
export function connectionBlockReason(read: SetupRead): string | null {
  if (read.failed) return SETUP_COULD_NOT_BE_READ;
  if (read.view === null) return SETUP_IS_BEING_CHECKED;
  const connectionFailed = read.view.items.some(
    (item) => item.kind === "connection" && item.state === "failed",
  );
  return connectionFailed ? setupIncompleteReason("connection") : null;
}
