/** The verbs of one scene's card. */
import { type Dispatch } from "react";
import { useMutation } from "@tanstack/react-query";

import {
  whisparrSyncMonitorMissingScene,
  whisparrSyncSearchMissingScene,
  whisparrSyncUnmonitorMissingScene,
  type MissingBulkVerb,
  type WhisparrEntityKind,
} from "../wire";
import { OWN_FEEDBACK } from "../common/lib/ownFeedback";
import { pressOf } from "../common/lib/pressLogic";
import { useRereadSetupOnRefusal } from "../common/lib/useSetup";
import type { CardPress } from "./missingCardLogic";
import type { MissingEvent } from "./missingPressLogic";
import { useMarkPagesStale } from "./useMissingPage";

const CARD_VERBS = {
  monitor: whisparrSyncMonitorMissingScene,
  unmonitor: whisparrSyncUnmonitorMissingScene,
  search: whisparrSyncSearchMissingScene,
} satisfies Record<MissingBulkVerb, unknown>;

/**
 * Presses one card's verb. `monitor` marks the scene wanted in Whisparr and downloads nothing by
 * itself. `search` asks Whisparr to look for it, which downloads what it finds.
 */
export type PressCard = (verb: MissingBulkVerb, providerSceneId: string) => void;

export function useCardPresses(
  kind: WhisparrEntityKind,
  coveId: number,
  dispatch: Dispatch<MissingEvent>,
): PressCard {
  const markPagesStale = useMarkPagesStale(kind, coveId);
  const rereadSetup = useRereadSetupOnRefusal();
  const cardIs = (providerSceneId: string, press: CardPress["press"]) => {
    dispatch({ type: "cardPress", providerSceneId, press });
  };

  // One mutation for every card, so each press is kept by its scene and not by the mutation, which
  // holds the last one alone.
  const { mutate } = useMutation({
    mutationFn: async ({
      verb,
      providerSceneId,
    }: {
      verb: MissingBulkVerb;
      providerSceneId: string;
    }) =>
      (
        await CARD_VERBS[verb]({
          path: { kind, coveId, providerSceneId },
          throwOnError: true,
        })
      ).data,
    meta: OWN_FEEDBACK,
    onMutate: ({ verb, providerSceneId }) => {
      cardIs(providerSceneId, { kind: "inFlight", sent: verb });
    },
    onSuccess: (answer, { verb, providerSceneId }) => {
      cardIs(providerSceneId, { kind: "answered", sent: verb, answer });
      // A search that found no entry means the list is out of date, and the server has dropped its
      // held copy.
      if (answer.refusal === "none" || answer.refusal === "whisparrHasNoEntryForScene") {
        markPagesStale();
      }
    },
    onError: (error, { verb, providerSceneId }) => {
      rereadSetup(error);
      cardIs(providerSceneId, pressOf({ status: "error", variables: verb, error }));
    },
  });

  return (verb, providerSceneId) => {
    mutate({ verb, providerSceneId });
  };
}
