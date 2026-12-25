/** Which of the dashboard widget's screens the setup reading asks for. */
import type { SetupCheckView } from "../wire";
import {
  SETUP_COULD_NOT_BE_READ_ELSEWHERE,
  SETUP_IS_BEING_CHECKED,
  SETUP_NEEDS_VIDEOS_VIEW,
} from "../common/ui/copy";

/**
 * `unread` is a setup that could not be read, which is not known to be unfinished. It, `checking`
 * and `ready` draw the figures. Each other kind draws one notice in their place.
 */
export type WidgetState =
  | { readonly kind: "checking" | "unread" | "ready" | "unreachable" | "notConnected" }
  | { readonly kind: "refused" | "setupNotFinished"; readonly reason: string };

/**
 * @param setupReason why Whisparr Sync cannot work, or null once every check passed
 * @param setup the last setup reading that arrived
 */
export function widgetStateFor(
  setupReason: string | null,
  setup: SetupCheckView | undefined,
): WidgetState {
  switch (setupReason) {
    case null:
      return { kind: "ready" };
    case SETUP_IS_BEING_CHECKED:
      return { kind: "checking" };
    case SETUP_COULD_NOT_BE_READ_ELSEWHERE:
      return { kind: "unread" };
    case SETUP_NEEDS_VIDEOS_VIEW:
      return { kind: "refused", reason: setupReason };
  }
  const connection = setup?.items.find(
    (item) => item.kind === "connection" && item.state === "failed",
  );
  switch (connection?.reason) {
    case "unreachable":
      return { kind: "unreachable" };
    case "notConfigured":
      return { kind: "notConnected" };
    default:
      return { kind: "setupNotFinished", reason: setupReason };
  }
}
