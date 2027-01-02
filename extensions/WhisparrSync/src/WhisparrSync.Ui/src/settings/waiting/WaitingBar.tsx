import { useId, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { Button } from "@cove-extensions/ui-shared";
import { navigateToUrl } from "@cove/runtime/components";

import { whisparrSyncCountWaitingOptions } from "../../wire";
import { REVIEW, TRY_AGAIN, WAITING_FOR_WHISPARR, WAITING_HREF } from "../../common/ui/copy";
import { DisabledControl } from "../../common/ui/DisabledControl";
import { Notice } from "../../common/ui/Notice";
import { NOTICE_TITLE_CLASS, NoticeBox } from "../../common/ui/NoticeBox";
import { useKeptFocus } from "../useKeptFocus";
import { thingsWaiting } from "./amount";
import { thingsAreWaiting, WAITING_NOT_READ, whatIsWaiting } from "./waitingCopy";

/**
 * Says on the settings page that something waits for the user. A failed read draws a notice, because an
 * absent bar says that nothing waits.
 */
export function WaitingBar({
  isConnected,
}: Readonly<{
  /** False on the first run, where no download can wait. */
  isConnected: boolean;
}>) {
  const titleId = useId();
  const { data, isError, isPending, isFetched, isFetching, refetch } = useQuery(
    whisparrSyncCountWaitingOptions(),
  );
  const waiting = data === undefined || isConnected ? data : { ...data, downloads: 0 };
  const waits = waiting !== undefined && thingsWaiting(waiting).count > 0;
  // A read that failed is pending again while it is repeated. The button stays then, and keeps the focus.
  const notRead = !waits && (isError || (isPending && isFetched));
  const [asked, setAsked] = useState(false);
  const place = useKeptFocus(asked && !notRead, false, true);

  if (!waits && !notRead && !asked) return null;
  return (
    <div ref={place} tabIndex={-1} className="outline-none">
      {notRead && (
        <Notice tone="problem" text={{ title: WAITING_NOT_READ, body: null }} heading="h3">
          <DisabledControl
            name={TRY_AGAIN}
            variant="ghost"
            reason={isFetching ? WAITING_FOR_WHISPARR : null}
            busy={isFetching}
            onClick={() => {
              setAsked(true);
              void refetch();
            }}
          />
        </Notice>
      )}
      {waits && (
        <NoticeBox
          titleId={titleId}
          text={
            <>
              <h3 id={titleId} className={NOTICE_TITLE_CLASS}>
                {thingsAreWaiting(thingsWaiting(waiting))}
              </h3>
              <p>{whatIsWaiting(waiting)}</p>
            </>
          }
        >
          <Button
            className="shrink-0 justify-center"
            onClick={() => {
              void navigateToUrl(WAITING_HREF);
            }}
          >
            {REVIEW}
          </Button>
        </NoticeBox>
      )}
    </div>
  );
}
