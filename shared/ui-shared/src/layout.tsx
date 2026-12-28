/**
 * Cove exports neither its `SettingsSection` nor its `CollapsibleSection` to extensions, so these
 * copy their classes.
 */
import type { ReactNode } from "react";
import { useId, useState } from "react";
import { ChevronDown, ChevronUp } from "lucide-react";

import { Toggle } from "./fields";

export const SUBTITLE_CLASS = "text-sm font-medium text-foreground";

export function GroupCard({
  title,
  description,
  badge,
  headerRight,
  children,
}: Readonly<{
  title: string;
  description?: string;
  badge?: ReactNode;
  headerRight?: ReactNode;
  children: ReactNode;
}>) {
  const headingId = useId();
  return (
    <section aria-labelledby={headingId} className="rounded-xl border border-border bg-card p-4">
      <div className="flex items-start justify-between gap-4">
        <div className="flex min-w-0 items-start gap-2">
          {badge ? <span className="mt-0.5 shrink-0">{badge}</span> : null}
          <h3 id={headingId} className={SUBTITLE_CLASS}>
            {title}
          </h3>
        </div>
        {headerRight ? <div className="shrink-0">{headerRight}</div> : null}
      </div>
      {description ? (
        <p className="mb-4 mt-1 text-sm text-secondary">{description}</p>
      ) : (
        <div className="mb-4" />
      )}
      <div className="space-y-4">{children}</div>
    </section>
  );
}

export function CardSection({
  title,
  description,
  divided = false,
  children,
}: Readonly<{
  title: string;
  description?: string;
  divided?: boolean;
  children: ReactNode;
}>) {
  const headingId = useId();
  return (
    <section
      aria-labelledby={headingId}
      className={divided ? "border-t border-border pt-4" : undefined}
    >
      <h4 id={headingId} className={SUBTITLE_CLASS}>
        {title}
      </h4>
      {description ? <p className="mt-1 text-sm text-secondary">{description}</p> : null}
      <div className="mt-4 space-y-4">{children}</div>
    </section>
  );
}

export function SectionCard({
  title,
  description,
  badge,
  headerRight,
  children,
}: Readonly<{
  title?: string;
  description?: string;
  badge?: ReactNode;
  headerRight?: ReactNode;
  children: ReactNode;
}>) {
  const headingId = useId();
  const hasHeader = Boolean(title) || Boolean(description) || badge != null || headerRight != null;
  return (
    <section
      aria-labelledby={title ? headingId : undefined}
      className="rounded-2xl border border-border bg-surface p-5"
      // Cove's `SettingsSection` shadow.
      style={{ boxShadow: "0 12px 30px -20px rgba(0,0,0,0.7)" }}
    >
      {hasHeader ? (
        <header className="mb-4 flex items-start justify-between gap-4">
          <div className="flex min-w-0 items-start gap-3">
            {badge ? <span className="mt-0.5 shrink-0">{badge}</span> : null}
            <div className="min-w-0">
              {title ? (
                <h3 id={headingId} className="text-base font-semibold text-foreground">
                  {title}
                </h3>
              ) : null}
              {description ? <p className="mt-1 text-sm text-secondary">{description}</p> : null}
            </div>
          </div>
          {headerRight ? <div className="shrink-0">{headerRight}</div> : null}
        </header>
      ) : null}
      <div className="space-y-4">{children}</div>
    </section>
  );
}

export function ToggleHeaderCard({
  title,
  description,
  enabled,
  onToggle,
  children,
}: Readonly<{
  title: string;
  description?: string;
  enabled: boolean;
  onToggle: (enabled: boolean) => void;
  children: ReactNode;
}>) {
  const headingId = useId();
  return (
    <section
      aria-labelledby={headingId}
      className="overflow-hidden rounded-xl border border-border bg-card"
    >
      <div className="flex items-center gap-3 px-4 py-3">
        <div className="min-w-0 flex-1">
          <h3 id={headingId} className={SUBTITLE_CLASS}>
            {title}
          </h3>
          {description ? <p className="mt-1 text-sm text-secondary">{description}</p> : null}
        </div>
        <div className="shrink-0">
          <Toggle label="" ariaLabel={`Enable ${title}`} checked={enabled} onChange={onToggle} />
        </div>
      </div>
      {enabled ? (
        <div className="space-y-4 border-t border-border px-4 pb-4 pt-4">{children}</div>
      ) : null}
    </section>
  );
}

export function CollapsibleSection({
  title,
  summary,
  defaultOpen = false,
  children,
}: Readonly<{
  title: string;
  summary?: string;
  defaultOpen?: boolean;
  children: ReactNode;
}>) {
  const [open, setOpen] = useState(defaultOpen);
  return (
    <div className="overflow-hidden rounded-xl border border-border">
      <button
        type="button"
        onClick={() => setOpen((v) => !v)}
        aria-expanded={open}
        className="flex w-full items-center justify-between gap-4 bg-card px-4 py-3 text-left transition-colors hover:bg-card-hover"
      >
        <span className="min-w-0">
          <span className={`block ${SUBTITLE_CLASS}`}>{title}</span>
          {summary ? (
            <span className="mt-1 block truncate text-xs text-muted">{summary}</span>
          ) : null}
        </span>
        {open ? (
          <ChevronUp className="h-4 w-4 shrink-0 text-muted" />
        ) : (
          <ChevronDown className="h-4 w-4 shrink-0 text-muted" />
        )}
      </button>
      {open ? <div className="space-y-4 border-t border-border px-4 py-3">{children}</div> : null}
    </div>
  );
}
