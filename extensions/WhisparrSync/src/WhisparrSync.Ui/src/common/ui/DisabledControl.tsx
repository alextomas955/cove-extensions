/**
 * A control that may be unavailable, and that says why when it is.
 *
 * An unavailable control is `aria-disabled` and ignores the press rather than `disabled`, so it
 * keeps focus and a keyboard reader hears its reason. Its title and accessible name are both
 * `<name>. <reason>`.
 *
 * It draws its own `<button>` because the shared `Button` takes no `aria-*`, `ref` or class. The
 * classes come from the same `BUTTON_CLASS` record, so the two cannot drift apart.
 */
import type { ReactNode, Ref } from "react";
import { BUTTON_CLASS, Spinner, StatusText } from "@cove-extensions/ui-shared";

import { nameWithReason } from "./copy";

const GLYPH_CLASS = "h-3.5 w-3.5 shrink-0";

export function DisabledControl({
  name,
  nameSuffix,
  reason,
  onClick,
  variant = "primary",
  fill = false,
  glyph: Glyph,
  glyphOnly = false,
  busy = false,
  showReason = false,
  className,
  ref,
}: Readonly<{
  /** Announced first, and drawn on screen unless only the glyph is. */
  name: string;
  /**
   * Announced after the name and not drawn, for a control repeated per row that has to say which
   * row it acts on.
   */
  nameSuffix?: string;
  /**
   * Why the control is unavailable, or null when it is available. A reason disables and an absent
   * reason enables, so an unavailable control with no reason cannot be expressed.
   */
  reason: string | null;
  /** Receives the control's own rectangle, for a panel anchored to it. */
  onClick: (rect: DOMRect) => void;
  /** "plain" draws only `className`, for a control set in a bar that draws its own. */
  variant?: "primary" | "ghost" | "plain";
  /** Draw the control as a full-width bar. */
  fill?: boolean;
  /** Drawn before the name. */
  glyph?: (props: Readonly<{ className?: string }>) => ReactNode;
  /** Draw the glyph alone. The control then states its whole name as its title. */
  glyphOnly?: boolean;
  /** A spinner takes the glyph's place while the control's own request runs. */
  busy?: boolean;
  /**
   * Also draw the reason beside the control, hidden from assistive technology because the name
   * already carries it. Not drawn while busy, where the spinner says the same.
   */
  showReason?: boolean;
  /** Appended after the variant's classes. */
  className?: string;
  ref?: Ref<HTMLButtonElement>;
}>) {
  const unavailable = reason !== null;
  const named = nameSuffix === undefined ? name : `${name} ${nameSuffix}`;
  const label = unavailable ? nameWithReason(named, reason) : named;
  const box = fill ? "flex w-full justify-center" : "inline-flex";
  const glyphClass = glyphOnly ? "h-4 w-4 shrink-0" : GLYPH_CLASS;

  return (
    <>
      <button
        ref={ref}
        type="button"
        aria-disabled={unavailable ? "true" : undefined}
        aria-label={label === name && !glyphOnly ? undefined : label}
        title={unavailable || glyphOnly ? label : undefined}
        className={[box, variant === "plain" ? null : BUTTON_CLASS[variant], className]
          .filter((part) => part != null)
          .join(" ")}
        onClick={(event) => {
          if (!unavailable) onClick(event.currentTarget.getBoundingClientRect());
        }}
      >
        {busy ? (
          <Spinner className={glyphClass} />
        ) : Glyph === undefined ? null : (
          <Glyph className={glyphClass} />
        )}
        {glyphOnly ? null : name}
      </button>
      {showReason && unavailable && !busy ? (
        <span aria-hidden="true">
          <StatusText kind="muted">{reason}</StatusText>
        </span>
      ) : null}
    </>
  );
}
