/** One value of the connection, with the form that changes it opened in place. */
import { useEffect, useRef, useState, type ReactNode } from "react";
import { SUBTITLE_CLASS } from "@cove-extensions/ui-shared";

import { ROW_CANCEL, ROW_CHANGE, ROW_CLOSE } from "./settingsCopy";

export function ConnectionRow({
  name,
  value,
  edited = false,
  onDiscard,
  outcome,
  children,
}: Readonly<{
  name: string;
  /** What is stored, which an edit in the form does not change. */
  value: string;
  /** The form holds an edit nothing else on the page names, so the row stays open over it. */
  edited?: boolean;
  /** Drops that edit. */
  onDiscard?: () => void;
  /** What the last save under this row came to, which stays once the row closes. */
  outcome?: ReactNode;
  /** The form. */
  children: ReactNode;
}>) {
  const [opened, setOpened] = useState(false);
  const form = useRef<HTMLDivElement>(null);
  useEffect(() => {
    if (opened) form.current?.querySelector<HTMLInputElement>("input:enabled")?.focus();
  }, [opened]);
  const open = opened || edited;
  let action = ROW_CHANGE;
  if (open) action = edited ? ROW_CANCEL : ROW_CLOSE;

  return (
    <div className="border-t border-border py-3">
      <div className="grid grid-cols-1 items-center gap-x-6 gap-y-0.5 sm:grid-cols-3">
        <h4 className={`break-all ${SUBTITLE_CLASS}`}>{name}</h4>
        <div className="flex min-w-0 items-center justify-between gap-3 sm:col-span-2">
          <p className="min-w-0 break-all font-mono text-sm text-secondary">{value}</p>
          <button
            type="button"
            aria-label={`${action} ${name}`}
            aria-expanded={open}
            className="shrink-0 py-1 text-sm text-accent hover:underline"
            onClick={() => {
              if (edited) onDiscard?.();
              setOpened(!open);
            }}
          >
            {action}
          </button>
        </div>
      </div>
      {open ? (
        <div ref={form} className="space-y-4 pt-4">
          {children}
        </div>
      ) : null}
      {outcome}
    </div>
  );
}
