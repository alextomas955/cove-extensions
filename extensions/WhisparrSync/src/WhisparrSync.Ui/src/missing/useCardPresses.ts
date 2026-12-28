import { type Dispatch } from "react";
import { useMutation } from "@tanstack/react-query";

import {
  whisparrSyncExcludeMissingScene,
  whisparrSyncMonitorMissingScene,
  whisparrSyncRemoveMissingSceneExclusion,
  whisparrSyncSearchMissingScene,
  whisparrSyncUnmonitorMissingScene,
  type MissingBulkVerb,
  type WhisparrEntityKind,
} from "../wire";
import { OWN_FEEDBACK } from "../common/lib/ownFeedback";
import { failedPressOf } from "../common/lib/pressLogic";
import { useRereadSetupOnRefusal } from "../common/lib/useSetup";
import type { CardPress } from "./missingCardLogic";
import type { MissingEvent } from "./missingPressLogic";
import { useMarkPagesStale } from "./useMissingPage";

const CARD_VERBS = {
  monitor: whisparrSyncMonitorMissingScene,
  unmonitor: whisparrSyncUnmonitorMissingScene,
  search: whisparrSyncSearchMissingScene,
  exclude: whisparrSyncExcludeMissingScene,
  removeExclusion: whisparrSyncRemoveMissingSceneExclusion,
} satisfies Record<MissingBulkVerb, unknown>;

/**
 * `monitor` marks the scene wanted in Whisparr and downloads nothing by itself. `search` downloads
 * what it finds.
 */
export type PressCard = (verb: MissingBulkVerb, providerSceneId: string) => void;

export function useCardPresses(
  kind: WhisparrEntityKind,
  coveId: number,
  dispatch: Dispatch<MissingEvent>,
): PressCard {
  const markPagesStale = useMarkPagesStale(kind, coveId);
  const rereadSetup = useRereadSetupOnRefusal();
  const cardIs = (providerSceneId: string, press: CardPress["press"]) =>
    dispatch({ type: "cardPress", providerSceneId, press });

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
    onMutate: ({ verb, providerSceneId }) =>
      cardIs(providerSceneId, { kind: "inFlight", sent: verb }),
    onSuccess: (answer, { verb, providerSceneId }) =>
      cardIs(providerSceneId, { kind: "answered", sent: verb, answer }),
    onError: (error, { verb, providerSceneId }) => {
      void rereadSetup(error);
      cardIs(providerSceneId, failedPressOf(verb, error));
    },
    // After a failure too: the change can reach Whisparr and its answer not reach the browser.
    onSettled: markPagesStale,
  });

  return (verb, providerSceneId) => mutate({ verb, providerSceneId });
}
