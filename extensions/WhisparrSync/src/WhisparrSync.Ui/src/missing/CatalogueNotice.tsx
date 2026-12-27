/**
 * One element before and after Whisparr is asked, so its live region is mounted before its words
 * change.
 */
import { useId } from "react";
import { Spinner } from "@cove-extensions/ui-shared";

import { WAITING_FOR_WHISPARR } from "../common/ui/copy";
import { DisabledControl } from "../common/ui/DisabledControl";
import { NOTICE_TITLE_CLASS, NoticeBox } from "../common/ui/NoticeBox";
import { OutcomeLine } from "../common/ui/OutcomeLine";
import type { OpenGap } from "./catalogueGapLogic";
import {
  ADD_ALL_SCENES_TO_WHISPARR,
  ADD_THEM_ALL,
  ADDING_SCENES_DOWNLOADS_NOTHING,
  ADDING_TO_WHISPARR,
  catalogueAddProgress,
  catalogueShortfall,
  LIST_CAN_BE_INCOMPLETE,
  LIST_IS_INCOMPLETE,
  WHISPARR_IS_ADDING_SCENES,
  whisparrDoesNotAddEveryScene,
} from "./missingCopy";

export function CatalogueNotice({
  gap,
  entityName,
  canChange,
  setupReason,
  inFlight,
  failure,
  onAdd,
}: Readonly<{
  gap: OpenGap;
  entityName: string;
  /** An account that cannot change Whisparr is offered no control. */
  canChange: boolean;
  setupReason: string | null;
  inFlight: boolean;
  failure: string | null;
  onAdd: () => void;
}>) {
  const titleId = useId();
  const adding = gap.cause === "adding";
  const offersAdd = !adding && canChange;
  const { title, body } = wordsFor(gap, entityName);

  return (
    <div className="mb-3">
      <NoticeBox
        titleId={titleId}
        text={
          <>
            <div role="status" aria-live="polite" className="space-y-1">
              <h2 id={titleId} className={`flex items-center gap-2 ${NOTICE_TITLE_CLASS}`}>
                {adding ? <Spinner className="h-4 w-4 text-accent" /> : null}
                {title}
              </h2>
              <p>{offersAdd ? `${body} ${ADD_THEM_ALL}` : body}</p>
            </div>
            {offersAdd ? <p>{ADDING_SCENES_DOWNLOADS_NOTHING}</p> : null}
            {offersAdd ? (
              <OutcomeLine
                outcome={failure === null ? null : { mark: "problem", sentence: failure }}
              />
            ) : null}
          </>
        }
      >
        {offersAdd ? (
          <DisabledControl
            name={inFlight ? ADDING_TO_WHISPARR : ADD_ALL_SCENES_TO_WHISPARR}
            busy={inFlight}
            reason={setupReason ?? (inFlight ? WAITING_FOR_WHISPARR : null)}
            className="min-h-10 shrink-0 justify-center"
            onClick={onAdd}
          />
        ) : null}
      </NoticeBox>
    </div>
  );
}

function wordsFor(
  { cause, listed, counted }: OpenGap,
  entityName: string,
): { title: string; body: string } {
  if (cause === "adding") {
    return {
      title: WHISPARR_IS_ADDING_SCENES,
      body: catalogueAddProgress(listed, counted, entityName),
    };
  }
  return counted === null
    ? { title: LIST_CAN_BE_INCOMPLETE, body: whisparrDoesNotAddEveryScene(entityName) }
    : { title: LIST_IS_INCOMPLETE, body: catalogueShortfall({ listed, counted }, entityName) };
}
