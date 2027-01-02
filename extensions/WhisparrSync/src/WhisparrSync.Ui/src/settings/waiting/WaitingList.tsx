import { useId, useState, type ReactNode } from "react";
import { Button, Spinner, StatusText } from "@cove-extensions/ui-shared";

import { LOADING, READ_IS_STALE, TRY_AGAIN } from "../../common/ui/copy";
import { Notice, noticeTextOf } from "../../common/ui/Notice";
import { useKeptFocus } from "../useKeptFocus";
import { WAITING_LIST_NOT_READ } from "./waitingCopy";

// Cove's navigation bar stays at the top and would cover the heading.
const BELOW_THE_BAR = { scrollMarginTop: "4rem" };

/** One of the two lists on the page. */
export function WaitingList({
  id,
  title,
  count,
  hint,
  isPending,
  notRead,
  hasRows,
  onReadAgain,
  children,
  end,
}: Readonly<{
  id: string;
  title: string;
  /** Null draws no count. */
  count: string | null;
  /** Below the title. */
  hint: ReactNode;
  isPending: boolean;
  /** The last read failed. */
  notRead: boolean;
  /** Whether rows of an earlier read are on screen. */
  hasRows: boolean;
  onReadAgain: () => void;
  children: ReactNode;
  /** Below the notice about a read that failed. */
  end?: ReactNode;
}>) {
  const titleId = useId();
  const [asked, setAsked] = useState(false);
  const place = useKeptFocus<HTMLElement>(asked && !notRead, isPending, true);
  return (
    <section
      ref={place}
      id={id}
      tabIndex={-1}
      aria-labelledby={titleId}
      className="space-y-4 outline-none"
      style={BELOW_THE_BAR}
    >
      <header>
        <div className="flex flex-wrap items-baseline gap-x-3">
          <h4 id={titleId} className="text-base font-semibold text-foreground">
            {title}
          </h4>
          {count !== null && (
            <span className="shrink-0 text-sm text-secondary tabular-nums">{count}</span>
          )}
        </div>
        {hint}
      </header>
      {isPending && (
        <div className="flex items-center gap-3">
          <Spinner />
          <StatusText kind="muted">{LOADING}</StatusText>
        </div>
      )}
      {children}
      {/* Below the rows, so it does not move them. */}
      {notRead && (
        <Notice
          tone="problem"
          text={
            hasRows ? noticeTextOf(READ_IS_STALE) : { title: WAITING_LIST_NOT_READ, body: null }
          }
          heading="h5"
        >
          <Button
            variant="ghost"
            onClick={() => {
              setAsked(true);
              onReadAgain();
            }}
          >
            {TRY_AGAIN}
          </Button>
        </Notice>
      )}
      {end}
    </section>
  );
}
