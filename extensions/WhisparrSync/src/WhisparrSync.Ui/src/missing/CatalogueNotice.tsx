/**
 * The notice above a list that holds only some of the entity's scenes: what is absent, the control
 * that asks Whisparr for it, and how far Whisparr has got once it was asked.
 *
 * One element across both, so its live region is mounted before the words in it change.
 */
import { useId } from "react";
import { Spinner } from "@cove-extensions/ui-shared";

import {
  ADD_ALL_SCENES_TO_WHISPARR,
  ADD_THEM_ALL,
  ADDING_SCENES_DOWNLOADS_NOTHING,
  ADDING_TO_WHISPARR,
  catalogueAddProgress,
  catalogueShortfall,
  LIST_CAN_BE_INCOMPLETE,
  LIST_EVERY_SCENE_DID_NOT_TAKE,
  LIST_IS_INCOMPLETE,
  WAITING_FOR_WHISPARR,
  WHISPARR_DOES_NOT_ADD_EVERY_SCENE,
  WHISPARR_IS_ADDING_SCENES,
} from "../common/ui/copy";
import { DisabledControl } from "../common/ui/DisabledControl";
import { OutcomeLine } from "../common/ui/OutcomeLine";
import type { CatalogueGap } from "./missingIngestLogic";
import { fillNames } from "./missingStatesLogic";
import type { TrackState } from "./useMissing";

export function CatalogueNotice({
  gap,
  provider,
  entityName,
  canChange,
  setupReason,
  coveLinks,
  track,
  onAdd,
}: Readonly<{
  gap: CatalogueGap;
  provider: string;
  entityName: string;
  /** False for an account that cannot change Whisparr, which is offered no control. */
  canChange: boolean;
  /** Why nothing can be sent while a setup check fails, or null once every check passed. */
  setupReason: string | null;
  /** False for an account Cove shows no settings page to. */
  coveLinks: boolean;
  track: TrackState;
  onAdd: () => void;
}>) {
  const titleId = useId();
  const adding = gap.cause === "adding";
  const offersAdd = !adding && canChange;
  const inFlight = track.kind === "inFlight";
  const { title, body } = wordsFor(gap);

  return (
    <section
      aria-labelledby={titleId}
      className="mb-3 flex flex-col gap-3 rounded-lg border border-accent/50 bg-accent/10 p-4 sm:flex-row sm:items-center sm:justify-between"
    >
      <div className="min-w-0 space-y-1 text-sm text-secondary">
        <div role="status" aria-live="polite" className="space-y-1">
          <h2
            id={titleId}
            className="flex items-center gap-2 text-sm font-semibold text-foreground"
          >
            {adding ? <Spinner className="h-4 w-4 text-accent" /> : null}
            {title}
          </h2>
          <p>{fillNames(offersAdd ? `${body} ${ADD_THEM_ALL}` : body, provider, entityName)}</p>
        </div>
        {offersAdd ? <p>{ADDING_SCENES_DOWNLOADS_NOTHING}</p> : null}
        {offersAdd ? (
          <OutcomeLine
            kind="error"
            sentence={track.kind === "refused" ? LIST_EVERY_SCENE_DID_NOT_TAKE : null}
            coveLinks={coveLinks}
          />
        ) : null}
      </div>
      {offersAdd ? (
        <DisabledControl
          name={inFlight ? ADDING_TO_WHISPARR : ADD_ALL_SCENES_TO_WHISPARR}
          busy={inFlight}
          reason={setupReason ?? (inFlight ? WAITING_FOR_WHISPARR : null)}
          className="min-h-10 shrink-0 justify-center"
          onClick={onAdd}
        />
      ) : null}
    </section>
  );
}

function wordsFor({ cause, listed, counted }: CatalogueGap): { title: string; body: string } {
  if (cause === "adding") {
    return { title: WHISPARR_IS_ADDING_SCENES, body: catalogueAddProgress(listed, counted) };
  }
  return counted === null
    ? { title: LIST_CAN_BE_INCOMPLETE, body: WHISPARR_DOES_NOT_ADD_EVERY_SCENE }
    : { title: LIST_IS_INCOMPLETE, body: catalogueShortfall(listed, counted) };
}
