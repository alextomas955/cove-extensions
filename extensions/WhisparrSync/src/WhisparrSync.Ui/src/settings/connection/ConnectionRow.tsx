import { useEffect, useRef, useState, type ReactNode } from "react";
import { SUBTITLE_CLASS } from "@cove-extensions/ui-shared";

import { ROW_ACTION_CLASS } from "../rowAction";
import { ROW_CANCEL, ROW_CHANGE, ROW_CLOSE } from "../settingsCopy";

export function ConnectionRow({
  name,
  value,
  note,
  edited = false,
  onDiscard,
  children,
}: Readonly<{
  name: string;
  /** What is stored, not what is typed. */
  value: string;
  /** Under the value, and only while the row is closed. */
  note?: ReactNode;
  /** The form holds an edit that nothing else on the page names, so the row stays open over it. */
  edited?: boolean;
  onDiscard?: () => void;
  children: ReactNode;
}>) {
  // An edit found in the form opens the row until its button closes it, and takes no focus.
  const [openedBy, setOpenedBy] = useState<"press" | "edit" | null>(null);
  if (edited && openedBy === null) setOpenedBy("edit");
  const form = useRef<HTMLDivElement>(null);
  useEffect(() => {
    if (openedBy === "press")
      form.current?.querySelector<HTMLInputElement>("input:enabled")?.focus();
  }, [openedBy]);
  const open = openedBy !== null;
  let action = ROW_CHANGE;
  if (open) action = edited ? ROW_CANCEL : ROW_CLOSE;

  return (
    <div className="border-t border-border py-3">
      <div className="grid grid-cols-1 items-center gap-x-6 gap-y-0.5 sm:grid-cols-3">
        <h4 className={`break-all ${SUBTITLE_CLASS}`}>{name}</h4>
        <div className="flex min-w-0 items-center justify-between gap-3 sm:col-span-2">
          <p className="min-w-0 break-words py-1 font-mono text-sm text-secondary">{value}</p>
          <button
            type="button"
            aria-label={`${action} ${name}`}
            aria-expanded={open}
            className={ROW_ACTION_CLASS}
            onClick={() => {
              if (edited) onDiscard?.();
              setOpenedBy(open ? null : "press");
            }}
          >
            {action}
          </button>
        </div>
      </div>
      {open || note === undefined ? null : (
        <div className="grid grid-cols-1 gap-x-6 sm:grid-cols-3">
          <div className="hidden sm:block" />
          <div className="min-w-0 pt-1 sm:col-span-2">{note}</div>
        </div>
      )}
      {open ? (
        <div ref={form} className="space-y-4 pt-4">
          {children}
        </div>
      ) : null}
    </div>
  );
}
