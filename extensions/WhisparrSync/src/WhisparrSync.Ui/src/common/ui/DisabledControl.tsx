/**
 * A control that may be disabled, and that says why when it is.
 *
 * The host's `Button` carries no `title` and no `aria-*` prop, so the accessible name is composed
 * from its contents: the name first, then the reason. The reason is off-screen, so many controls
 * sharing one reason do not each draw it. A screen states a shared reason once, through
 * `RefusalNotice`.
 */
import { Button } from "@cove-extensions/ui-shared";

import { OFF_SCREEN } from "./offScreen";

export function DisabledControl({
  name,
  onClick,
  variant,
  fill,
  reason,
  nameSuffix,
}: Readonly<{
  /** Announced first, and drawn on screen. */
  name: string;
  /**
   * Announced after the name and off-screen, for a control repeated per row that has to say which
   * row it acts on.
   */
  nameSuffix?: string;
  onClick: () => void;
  variant?: "primary" | "ghost";
  /** Draw the control as a full-width bar. */
  fill?: boolean;
  /**
   * Why the control is unavailable, or null when it is available. A reason disables and an absent
   * reason enables, so a disabled control with no reason cannot be expressed.
   */
  reason: string | null;
}>) {
  const disabled = reason !== null;

  return (
    <span title={reason ?? undefined} className={fill === true ? "flex w-full" : "inline-flex"}>
      <Button variant={variant} onClick={onClick} disabled={disabled} fill={fill}>
        {name}
        {nameSuffix === undefined ? null : <span style={OFF_SCREEN}> {nameSuffix}</span>}
        {disabled ? <span style={OFF_SCREEN}>{reason}</span> : null}
      </Button>
    </span>
  );
}
