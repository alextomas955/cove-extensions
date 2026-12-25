/**
 * What a panel says back to the user: the inline validity notes, the badges and status pills, the
 * spinner and the progress track.
 *
 * A colour here is never the only carrier of meaning - every pill takes an icon, and every status
 * line is words. Where the host's prebuilt stylesheet emits no utility for a tint, the tint is an
 * inline style over the host's own custom properties rather than an arbitrary Tailwind value, which
 * would resolve to nothing: the host's JIT never scans this bundle.
 */
import { useSyncExternalStore, type CSSProperties, type ReactNode } from "react";
import { Loader2 } from "lucide-react";

import { isAbsolutePathShape, isRegexValid } from "./primitivesLogic";

/**
 * Inline regex-validity message. Presentational only: the consuming row decides whether to block on
 * it. The verdict is a JS parse, not .NET parity, so a clean result is no promise that the server
 * will accept the pattern.
 */
export function RegexValidity({ pattern, isRegex }: { pattern: string; isRegex: boolean }) {
  if (!isRegex) return null;
  const result = isRegexValid(pattern);
  if (result.valid) return null;
  return <StatusText kind="error">Invalid pattern: {result.message}</StatusText>;
}

/**
 * Advisory hint that a field meant to hold a relative folder template was given something shaped
 * like an absolute path. Never blocking: such a value renders as ordinary folder names under
 * whichever root the field's owner chose, which is confined but rarely what the author meant.
 *
 * `message` is the remedy, and it is the caller's because only the caller knows what it is.
 */
export function PathShapeHint({ value, message }: { value: string; message: string }) {
  if (value.trim().length === 0) return null;
  if (!isAbsolutePathShape(value)) return null;
  return <StatusText kind="warning">{message}</StatusText>;
}

/** A small accent-tinted pill. Host-compiled classes only. */
export function Badge({ children, mono = false }: { children: ReactNode; mono?: boolean }) {
  const base = "inline-flex items-center rounded-md px-2 py-0.5 text-xs font-semibold";
  const color = "border border-accent/40 bg-accent/15 text-accent";
  return (
    <span className={`${base} ${color} ${mono ? "font-mono" : "uppercase tracking-wider"}`}>
      {children}
    </span>
  );
}

export type StatusHue = "amber" | "red" | "green" | "cyan" | "violet";

function subscribeToColorScheme(onChange: () => void): () => void {
  const observer = new MutationObserver(onChange);
  observer.observe(document.documentElement, {
    attributes: true,
    attributeFilter: ["data-color-scheme"],
  });
  return () => {
    observer.disconnect();
  };
}

const isLightScheme = () => document.documentElement.dataset.colorScheme === "light";

/**
 * Whether the page is drawn in a light colour scheme. Cove's light themes replace only its named
 * tokens and mark the page with `data-color-scheme`, so a colour off the hue scale has to ask.
 *
 * @public
 */
export function useLightScheme(): boolean {
  return useSyncExternalStore(subscribeToColorScheme, isLightScheme);
}

/**
 * The text colour of `hue` under the colour scheme `light` names.
 *
 * The hue scale keeps the shades drawn for a dark surface, where a -400 shade on a light surface is
 * close to invisible. There a third of the shade is mixed into the theme's own foreground, which
 * holds every hue above 4.5:1 on each of the Light theme's surfaces. Only the -400 shades are read:
 * the host defines a scale step as a custom property only where its own source uses it.
 *
 * @public
 */
export function hueColor(hue: StatusHue, light: boolean): string {
  const shade = `var(--color-${hue}-400)`;
  return light ? `color-mix(in oklab, ${shade} 35%, var(--color-foreground))` : shade;
}

/** Text, or an icon drawn in `currentColor`, in `hue`. Its size is the surrounding text's. */
export function HueText({ hue, children }: { hue: StatusHue; children: ReactNode }) {
  return <span style={{ color: hueColor(hue, useLightScheme()) }}>{children}</span>;
}

export type StatusPillVariant = StatusHue | "accent" | "gray";

/** A theme color at partial alpha, in the same form the host's own stylesheet emits. */
const tint = (variable: string, percent: number) =>
  `color-mix(in oklab, var(${variable}) ${percent}%, transparent)`;

// A utility the host's prebuilt stylesheet never emits contributes no declaration and no error,
// because the host Tailwind JIT does not scan this bundle: a missing fill leaves the pill
// transparent and a missing border color falls back to currentColor. So a hued pill is drawn from
// the host's custom properties instead. Red's fill is Cove's own dark red, which a light scheme
// turns into a dark field under dark text, so there it takes the tint the other hues use.
/** The border and fill of a box or pill in `hue`. @public */
export function hueFrame(hue: StatusHue, light: boolean): CSSProperties {
  if (hue === "red" && !light) {
    return {
      borderColor: tint("--color-red-700", 50),
      backgroundColor: tint("--color-red-950", 40),
    };
  }
  const shade = hue === "green" ? "--color-green-500" : `--color-${hue}-400`;
  return { borderColor: tint(shade, 40), backgroundColor: tint(shade, 10) };
}

// Gray takes the secondary token: Cove's muted token on its card fill reads below 4.5:1 in both its
// default and its Light theme.
const NEUTRAL_PILL_CLASS: Record<"accent" | "gray", string> = {
  accent: "border-accent/40 bg-accent/10 text-accent",
  gray: "border-border bg-card text-secondary",
};

/** A status-tinted pill. `icon` is a leading glyph, so status never rides on color alone. */
export function StatusPill({
  variant,
  icon,
  shape = "pill",
  title,
  children,
}: {
  variant: StatusPillVariant;
  icon?: ReactNode;
  shape?: "pill" | "tag";
  title?: string;
  children: ReactNode;
}) {
  const gap = shape === "pill" ? "gap-1" : "gap-1.5";
  const rounded = shape === "pill" ? "rounded-full" : "rounded-md";
  const light = useLightScheme();
  const neutral = variant === "accent" || variant === "gray";
  return (
    <span
      title={title}
      className={`inline-flex items-center ${gap} ${rounded} border px-2 py-0.5 text-xs ${neutral ? NEUTRAL_PILL_CLASS[variant] : ""}`}
      style={neutral ? undefined : { color: hueColor(variant, light), ...hueFrame(variant, light) }}
    >
      {icon}
      {children}
    </span>
  );
}

export type StatusKind = "success" | "error" | "muted" | "warning";

const STATUS_HUE: Readonly<Record<Exclude<StatusKind, "muted">, StatusHue>> = {
  success: "green",
  error: "red",
  warning: "amber",
};

/** `size="sm"` is for a view-level failure or a section's main state; the default sits beside a control. */
export function StatusText({
  kind,
  size = "xs",
  children,
}: {
  kind: StatusKind;
  size?: "xs" | "sm";
  children: ReactNode;
}) {
  const light = useLightScheme();
  const sizeClass = size === "sm" ? "text-sm" : "text-xs";
  return kind === "muted" ? (
    <span className={`${sizeClass} text-secondary`}>{children}</span>
  ) : (
    <span className={sizeClass} style={{ color: hueColor(STATUS_HUE[kind], light) }}>
      {children}
    </span>
  );
}

/** The one busy mark. `className` sizes it where a chip or a button row needs it smaller. */
export function Spinner({ className = "h-4 w-4" }: { className?: string }) {
  return <Loader2 className={`${className} animate-spin`} aria-hidden="true" />;
}

/**
 * A thin progress track. The caller supplies an already-clamped whole `percent` in 0..100, or omits
 * it for the indeterminate state. The fill width is an element-scoped inline style, because an
 * arbitrary `w-[NN%]` class renders nothing: the host's Tailwind JIT never scans this bundle.
 */
export function ProgressBar({ percent, label }: { percent?: number; label?: string }) {
  const determinate = percent !== undefined;
  return (
    // A native <progress> draws its fill through vendor pseudo-elements, which host utility classes
    // cannot reach.
    <div // NOSONAR
      role="progressbar"
      aria-label={label}
      aria-valuenow={determinate ? percent : undefined}
      aria-valuemin={determinate ? 0 : undefined}
      aria-valuemax={determinate ? 100 : undefined}
      aria-busy={determinate ? undefined : true}
      className="h-1.5 w-full overflow-hidden rounded-full bg-card"
    >
      <div
        className={`h-full rounded-full bg-accent ${determinate ? "transition-all" : "animate-pulse"}`}
        style={{ width: determinate ? `${percent}%` : "100%" }}
      />
    </div>
  );
}
