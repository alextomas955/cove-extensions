/**
 * A line that opens its details under itself. The shared `CollapsibleSection` is a bordered box with
 * a title, and its first state is fixed when it mounts.
 */
import { useState, type ReactNode } from "react";
import { ChevronDown, ChevronRight } from "lucide-react";

export function Disclosure({
  summary,
  icon,
  defaultOpen = false,
  children,
}: Readonly<{
  summary: string;
  icon?: ReactNode;
  /** Whether it is open until the first press, which can change while nothing was pressed. */
  defaultOpen?: boolean;
  children: ReactNode;
}>) {
  const [chosen, setChosen] = useState<boolean | null>(null);
  const open = chosen ?? defaultOpen;
  const Chevron = open ? ChevronDown : ChevronRight;
  return (
    <div className="space-y-2">
      <button
        type="button"
        aria-expanded={open}
        className="inline-flex items-center gap-1.5 py-0.5 text-left text-sm text-secondary hover:text-foreground"
        onClick={() => {
          setChosen(!open);
        }}
      >
        <Chevron className="h-3.5 w-3.5 shrink-0 text-muted" aria-hidden="true" />
        {icon}
        {summary}
      </button>
      {open ? <div className="pl-5">{children}</div> : null}
    </div>
  );
}
