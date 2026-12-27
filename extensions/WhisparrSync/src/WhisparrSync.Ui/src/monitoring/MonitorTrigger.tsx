/** The Whisparr button of a detail page's action row. It says and shows what Whisparr has. */
import type { Ref } from "react";
import { Check } from "lucide-react";
import { Spinner } from "@cove-extensions/ui-shared";

import { nameWithReason, WAITING_FOR_WHISPARR, WHISPARR_LOGO_NAME } from "../common/ui/copy";
import { WhisparrLogo } from "../common/ui/WhisparrLogo";
import type { EntityMonitoringView } from "../wire";
import {
  whisparrMonitoredName,
  WHISPARR_IN_WHISPARR_NOT_MONITORED,
  WHISPARR_MONITORED,
  WHISPARR_NO_USABLE_ID,
  WHISPARR_NOT_CONNECTED,
  WHISPARR_NOT_MONITORED,
  WHISPARR_STATUS_UNKNOWN,
} from "./monitoringCopy";

/**
 * Cove's own action-row button styling, copied from the host because it cannot be imported across
 * repositories. Every class in it is one the host's source writes, so the host emits it.
 *
 * `border-border` is held out. The host's stylesheet declares that class twice, and the later rule
 * sets the `border` shorthand, which resets the colour. `border-accent` alongside it would compute
 * grey.
 */
const HERO_ACTION_BUTTON_CLASS =
  "inline-flex h-10 w-10 items-center justify-center rounded-lg border bg-card text-secondary transition-colors";

const HERO_ACTION_ENABLED_CLASS = "hover:border-accent hover:text-foreground";

// The cursor cannot come from a class. The host declares `cursor: pointer` on every button outside
// any layer, and an unlayered declaration beats every layered utility whatever its specificity.
const CURSOR_FOR_A_DEAD_CONTROL = { cursor: "not-allowed" } as const;

// A read that has not answered names no state, so the control claims neither. A read answering a
// refusal carries a monitored flag of false that no instance stated. An entity Whisparr has reads
// apart from one it does not, so an add without monitoring is heard to have taken.
export function controlName(view: EntityMonitoringView | null, readFailed: boolean): string {
  if (view === null) return readFailed ? WHISPARR_STATUS_UNKNOWN : WHISPARR_LOGO_NAME;
  switch (view.refusal.kind) {
    case "none":
      break;
    case "notConfigured":
      return WHISPARR_NOT_CONNECTED;
    // Whisparr was never asked, so its state is not unknown.
    case "noIdentityInThisNamespace":
    case "severalIdentitiesInThisNamespace":
      return WHISPARR_NO_USABLE_ID;
    default:
      return WHISPARR_STATUS_UNKNOWN;
  }
  if (view.monitored) {
    return view.scope === null ? WHISPARR_MONITORED : whisparrMonitoredName(view.scope);
  }
  return view.present === true ? WHISPARR_IN_WHISPARR_NOT_MONITORED : WHISPARR_NOT_MONITORED;
}

/** The control itself. The tint and the tick wait for an answer. The mark is drawn without one. */
export function MonitorTrigger({
  ref,
  name,
  monitored,
  waiting,
  open,
  onPress,
}: Readonly<{
  ref: Ref<HTMLButtonElement>;
  name: string;
  monitored: boolean;
  /** The first read is still on its way, so there is nothing to open. */
  waiting: boolean;
  open: boolean;
  onPress: () => void;
}>) {
  const label = waiting ? nameWithReason(name, WAITING_FOR_WHISPARR) : name;
  return (
    <button
      ref={ref}
      type="button"
      className={[
        "relative",
        HERO_ACTION_BUTTON_CLASS,
        monitored ? "border-accent" : "border-border",
        waiting ? "opacity-60" : HERO_ACTION_ENABLED_CLASS,
      ].join(" ")}
      style={waiting ? CURSOR_FOR_A_DEAD_CONTROL : undefined}
      aria-disabled={waiting ? "true" : undefined}
      aria-haspopup="menu"
      aria-expanded={open}
      // With no visible label the accessible name is the only name the control has. The hover
      // text is that same string.
      aria-label={label}
      title={label}
      onClick={() => {
        if (!waiting) onPress();
      }}
    >
      {monitored && <span className="absolute inset-0 rounded-lg bg-accent/10" />}
      {waiting ? (
        <Spinner className="relative h-4 w-4" />
      ) : (
        <WhisparrLogo className="relative h-4 w-4" />
      )}
      {monitored && (
        <Check
          className="absolute bottom-0 right-0 h-3 w-3 rounded-full bg-card text-accent"
          strokeWidth={3}
          aria-hidden="true"
        />
      )}
    </button>
  );
}
