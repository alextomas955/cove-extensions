import type { ReactNode } from "react";
import { useId, useState } from "react";
import { ChevronDown, ChevronUp } from "lucide-react";

import { SUBTITLE_CLASS, Toggle } from "@cove-extensions/ui-shared";

export function Badge({ children }: Readonly<{ children: ReactNode }>) {
  return (
    <span className="inline-flex items-center rounded-md border border-accent/40 bg-accent/15 px-2 py-0.5 font-mono text-xs font-semibold text-accent">
      {children}
    </span>
  );
}

export function GroupCard({
  title,
  description,
  badge,
  children,
}: Readonly<{
  title: string;
  description?: string;
  badge?: ReactNode;
  children: ReactNode;
}>) {
  const headingId = useId();
  return (
    <section aria-labelledby={headingId} className="rounded-xl border border-border bg-card p-4">
      <div className="flex min-w-0 items-start gap-2">
        {badge ? <span className="mt-0.5 shrink-0">{badge}</span> : null}
        <h3 id={headingId} className={SUBTITLE_CLASS}>
          {title}
        </h3>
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
  const switchId = useId();
  const descriptionId = useId();
  return (
    <section
      aria-labelledby={headingId}
      className="overflow-hidden rounded-xl border border-border bg-card"
    >
      <div className="flex items-center gap-3 px-4 py-3">
        <div className="min-w-0 flex-1">
          <h3 id={headingId} className={SUBTITLE_CLASS}>
            <label htmlFor={switchId} className="block cursor-pointer">
              {title}
            </label>
          </h3>
          {description ? (
            <p id={descriptionId} className="mt-1 text-sm text-secondary">
              {description}
            </p>
          ) : null}
        </div>
        <div className="shrink-0">
          <Toggle
            id={switchId}
            label=""
            describedBy={description ? descriptionId : undefined}
            checked={enabled}
            onChange={onToggle}
          />
        </div>
      </div>
      {enabled ? (
        <div className="space-y-4 border-t border-border px-4 pb-4 pt-4">{children}</div>
      ) : null}
    </section>
  );
}

/** Cove does not export its `CollapsibleSection` to extensions, so this copies its classes. */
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
            <span className="mt-1 block break-words text-xs text-secondary">{summary}</span>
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
