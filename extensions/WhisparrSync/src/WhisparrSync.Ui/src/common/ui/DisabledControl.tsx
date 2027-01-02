/**
 * A control that says why when it is unavailable. It is then `aria-disabled` rather than
 * `disabled`, so it keeps focus and a screen reader reads its reason. It draws its own `<button>`
 * because the shared `Button` takes no `aria-*`, `ref` or class.
 */
import type { CSSProperties, ReactNode, Ref } from "react";
import { BUTTON_CLASS, Spinner, StatusText } from "@cove-extensions/ui-shared";

import { nameWithReason } from "./copy";

/** For a button that has a line of its own on a phone, and stands beside a text or a field above that. */
export const WIDE_ON_A_PHONE = "w-full justify-center whitespace-nowrap shrink-0 sm:w-auto";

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
  style,
  ref,
}: Readonly<{
  /** Announced first, and drawn unless only the glyph is. */
  name: string;
  /** Announced after the name and not drawn, for a control repeated per row. */
  nameSuffix?: string;
  /** Null when the control is available. */
  reason: string | null;
  /** Receives the control itself, for a panel anchored to it. */
  onClick: (control: HTMLElement) => void;
  /** "plain" draws only `className`, for a control set in a bar that draws its own. */
  variant?: "primary" | "ghost" | "plain";
  fill?: boolean;
  glyph?: (props: Readonly<{ className: string }>) => ReactNode;
  /** The control then has its whole name as its title. */
  glyphOnly?: boolean;
  /** Draws a spinner in the glyph's place. */
  busy?: boolean;
  /**
   * Hidden from a screen reader, because the name already carries the reason. Not drawn while busy.
   */
  showReason?: boolean;
  className?: string;
  style?: CSSProperties;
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
        style={style}
        onClick={(event) => {
          if (!unavailable) onClick(event.currentTarget);
        }}
      >
        {busy ? (
          <Spinner className={glyphClass} />
        ) : (
          Glyph !== undefined && <Glyph className={glyphClass} />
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
