/**
 * Cove's Tailwind build does not read this bundle, so a class that Cove's own source never uses has
 * no style and gives no error. A tint without a class is an inline style over Cove's custom
 * properties.
 *
 * Colour is never the only sign of a state.
 */
import { useSyncExternalStore, type CSSProperties, type ReactNode } from "react";
import { Loader2 } from "lucide-react";

export type StatusHue = "amber" | "red" | "green" | "cyan" | "violet";

function subscribeToColorScheme(onChange: () => void): () => void {
  const observer = new MutationObserver(onChange);
  observer.observe(document.documentElement, {
    attributes: true,
    attributeFilter: ["data-color-scheme"],
  });
  return () => observer.disconnect();
}

const isLightScheme = () => document.documentElement.dataset.colorScheme === "light";

/**
 * Cove's light themes replace only the named tokens and mark the page with `data-color-scheme`, so
 * a colour off the hue scale has to ask.
 *
 * @public
 */
export function useLightScheme(): boolean {
  return useSyncExternalStore(subscribeToColorScheme, isLightScheme);
}

const onLight = (color: string) => `color-mix(in oklab, ${color} 35%, var(--color-foreground))`;

/**
 * The -400 shades are drawn for a dark surface. On a light one, mixing a third of the shade into
 * the theme's foreground keeps every hue above 4.5:1 on the surfaces of the Light theme.
 *
 * Cove's stylesheet declares a shade's custom property only where Cove's own source uses the shade.
 *
 * @public
 */
export function hueColor(hue: StatusHue, light: boolean): string {
  const shade = `var(--color-${hue}-400)`;
  return light ? onLight(shade) : shade;
}

export function HueText({ hue, children }: Readonly<{ hue: StatusHue; children: ReactNode }>) {
  return <span style={{ color: hueColor(hue, useLightScheme()) }}>{children}</span>;
}

export type StatusPillVariant = StatusHue | "accent" | "gray";

const tint = (variable: string, percent: number) =>
  `color-mix(in oklab, var(${variable}) ${percent}%, transparent)`;

// On a light surface Cove's dark red fill is a dark field under dark text, so red takes the tint of
// the other hues there.
/** @public */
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

// Gray takes the secondary token: Cove's muted token on its card fill is below 4.5:1 in both the
// default and the Light theme. So is the accent on its own tint in the Light theme, which
// `ACCENT_ON_LIGHT` replaces there.
const NEUTRAL_PILL_CLASS: Record<"accent" | "gray", string> = {
  accent: "border-accent/40 bg-accent/10 text-accent",
  gray: "border-border bg-card text-secondary",
};

const ACCENT_ON_LIGHT: CSSProperties = { color: onLight("var(--color-accent)") };

function pillStyle(variant: StatusPillVariant, light: boolean): CSSProperties | undefined {
  if (variant === "gray") return undefined;
  if (variant === "accent") return light ? ACCENT_ON_LIGHT : undefined;
  return { color: hueColor(variant, light), ...hueFrame(variant, light) };
}

export function StatusPill({
  variant,
  icon,
  shape = "pill",
  title,
  children,
}: Readonly<{
  variant: StatusPillVariant;
  icon?: ReactNode;
  shape?: "pill" | "tag";
  title?: string;
  children: ReactNode;
}>) {
  const gap = shape === "pill" ? "gap-1" : "gap-1.5";
  const rounded = shape === "pill" ? "rounded-full" : "rounded-md";
  const light = useLightScheme();
  const neutral = variant === "accent" || variant === "gray";
  return (
    <span
      title={title}
      className={`inline-flex items-center ${gap} ${rounded} border px-2 py-0.5 text-xs ${neutral ? NEUTRAL_PILL_CLASS[variant] : ""}`}
      style={pillStyle(variant, light)}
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

/** `sm` is for the failure of a whole view or for a section's main state. */
export function StatusText({
  kind,
  size = "xs",
  children,
}: Readonly<{
  kind: StatusKind;
  size?: "xs" | "sm";
  children: ReactNode;
}>) {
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

export function Spinner({ className = "h-4 w-4" }: Readonly<{ className?: string }>) {
  return <Loader2 className={`${className} animate-spin`} aria-hidden="true" />;
}

/** `percent` is a whole number in 0..100, already clamped. Omit it for the indeterminate state. */
export function ProgressBar({
  percent,
  label,
  valueText,
}: Readonly<{
  percent?: number;
  label?: string;
  /** Read aloud in place of the percentage. */
  valueText?: string;
}>) {
  const determinate = percent !== undefined;
  return (
    // A native <progress> draws its fill through vendor pseudo-elements, which a class cannot
    // reach.
    <div // NOSONAR
      role="progressbar"
      aria-label={label}
      aria-valuenow={determinate ? percent : undefined}
      aria-valuemin={determinate ? 0 : undefined}
      aria-valuemax={determinate ? 100 : undefined}
      aria-valuetext={valueText}
      aria-busy={determinate ? undefined : true}
      className="h-2 w-full overflow-hidden rounded-full bg-muted/40"
    >
      <div
        className={`h-full rounded-full bg-accent ${determinate ? "transition-all" : "animate-pulse"}`}
        style={{ width: determinate ? `${percent}%` : "100%" }}
      />
    </div>
  );
}
