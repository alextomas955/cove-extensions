import { type Dispatch } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";

import {
  whisparrSyncExcludeMissingScene,
  whisparrSyncGetMissingPageQueryKey,
  whisparrSyncMonitorMissingScene,
  whisparrSyncRemoveMissingSceneExclusion,
  whisparrSyncSearchMissingScene,
  whisparrSyncUnmonitorMissingScene,
  type MissingBulkVerb,
  type MissingPageView,
  type WhisparrEntityKind,
} from "../wire";
import { OWN_FEEDBACK } from "../common/lib/ownFeedback";
import { failedPressOf } from "../common/lib/pressLogic";
import { useRereadSetupOnRefusal } from "../common/lib/useSetup";
import type { CardPress } from "./missingCardLogic";
import {
  exclusionChangedBy,
  pageWithout,
  type MissingEvent,
  type PressedScene,
} from "./missingPressLogic";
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
 * what it finds. `exclude` and `removeExclusion` take the card off the list.
 */
export type PressCard = (verb: MissingBulkVerb, scene: PressedScene) => void;

export function useCardPresses(
  kind: WhisparrEntityKind,
  coveId: number,
  dispatch: Dispatch<MissingEvent>,
): PressCard {
  const queryClient = useQueryClient();
  const markPagesStale = useMarkPagesStale(kind, coveId);
  const rereadSetup = useRereadSetupOnRefusal();
  const cardIs = (scene: PressedScene, press: CardPress["press"]) =>
    dispatch({ type: "cardPress", scene, press });

  // One mutation for every card, so each press is kept by its scene and not by the mutation, which
  // holds the last one alone.
  const { mutate } = useMutation({
    mutationFn: async ({ verb, scene }: { verb: MissingBulkVerb; scene: PressedScene }) =>
      (
        await CARD_VERBS[verb]({
          path: { kind, coveId, providerSceneId: scene.providerSceneId },
          throwOnError: true,
        })
      ).data,
    meta: OWN_FEEDBACK,
    onMutate: ({ verb, scene }) => cardIs(scene, { kind: "inFlight", sent: verb }),
    onSuccess: (answer, { verb, scene }) => {
      const press: CardPress["press"] = { kind: "answered", sent: verb, answer };
      cardIs(scene, press);
      if (answer.searchIsWithWhisparr) dispatch({ type: "searchSent", at: Date.now() });
      const by = exclusionChangedBy(press);
      if (by === null) return;
      // The read that follows can take seconds, and until then the card would offer its old
      // actions.
      queryClient.setQueriesData<MissingPageView>(
        { queryKey: whisparrSyncGetMissingPageQueryKey({ path: { kind, coveId } }) },
        (page) => page && pageWithout(page, { ...scene, by }),
      );
    },
    onError: (error, { verb, scene }) => {
      void rereadSetup(error);
      cardIs(scene, failedPressOf(verb, error));
    },
    // After a failure too: the change can reach Whisparr and its answer not reach the browser.
    onSettled: markPagesStale,
  });

  return (verb, { providerSceneId, title }) => mutate({ verb, scene: { providerSceneId, title } });
}
