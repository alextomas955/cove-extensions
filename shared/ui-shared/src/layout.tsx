import type { ReactNode } from "react";
import { useId } from "react";

export const SUBTITLE_CLASS = "text-sm font-medium text-foreground";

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

/** Cove does not export its `SettingsSection` to extensions, so this copies its classes. */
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
