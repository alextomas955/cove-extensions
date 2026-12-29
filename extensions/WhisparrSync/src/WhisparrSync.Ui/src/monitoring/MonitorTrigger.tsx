import type { Ref } from "react";

import { nameWithReason, WAITING_FOR_WHISPARR, WHISPARR_LOGO_NAME } from "../common/ui/copy";
import { StateGlyph } from "../common/ui/StateGlyph";
import { WhisparrLogo, type LogoLook } from "../common/ui/WhisparrLogo";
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

/** Cove's own action-row button classes, and a focus ring. */
const HERO_ACTION_BUTTON_CLASS =
  "inline-flex h-10 w-10 items-center justify-center rounded-lg border border-border bg-card text-secondary transition-colors focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-accent";

const HERO_ACTION_ENABLED_CLASS = "hover:border-accent hover:text-foreground";

// Not a class: Cove sets `cursor: pointer` on every button outside any layer, which beats every
// layered utility.
const CURSOR_FOR_A_DEAD_CONTROL = { cursor: "not-allowed" } as const;

// A refused read carries a monitored flag of false that Whisparr never stated.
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

export function MonitorTrigger({
  ref,
  name,
  inWhisparr,
  monitored,
  waiting,
  changing,
  open,
  onPress,
}: Readonly<{
  ref: Ref<HTMLButtonElement>;
  name: string;
  inWhisparr: boolean;
  monitored: boolean;
  /** Nothing is known yet, so the control cannot open. */
  waiting: boolean;
  changing: boolean;
  open: boolean;
  onPress: () => void;
}>) {
  let look: LogoLook = inWhisparr ? "colour" : "outline";
  if (waiting || changing) look = "waiting";
  const label = waiting ? nameWithReason(name, WAITING_FOR_WHISPARR) : name;
  return (
    <button
      ref={ref}
      type="button"
      className={[
        "relative",
        HERO_ACTION_BUTTON_CLASS,
        waiting ? "opacity-60" : HERO_ACTION_ENABLED_CLASS,
      ].join(" ")}
      style={waiting ? CURSOR_FOR_A_DEAD_CONTROL : undefined}
      aria-disabled={waiting ? "true" : undefined}
      aria-haspopup="menu"
      aria-expanded={open}
      aria-label={label}
      title={label}
      onClick={() => {
        if (!waiting) onPress();
      }}
    >
      <WhisparrLogo look={look} className="h-7 w-7" />
      {monitored && (
        <span className="absolute bottom-0 right-0 flex rounded-full bg-card p-0.5 text-foreground">
          <StateGlyph iconKey="bookmark" />
        </span>
      )}
    </button>
  );
}
