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
import type { CardPress, StoppableVerb } from "./missingCardLogic";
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

/** Goes on with a press that Cove stopped because the library may already have the scene. */
export type PressCardAnyway = (verb: StoppableVerb, scene: PressedScene) => void;

type SentPress =
  | { readonly verb: MissingBulkVerb; readonly scene: PressedScene; readonly anyway: false }
  | { readonly verb: StoppableVerb; readonly scene: PressedScene; readonly anyway: true };

export function useCardPresses(
  kind: WhisparrEntityKind,
  coveId: number,
  dispatch: Dispatch<MissingEvent>,
): { pressCard: PressCard; pressCardAnyway: PressCardAnyway } {
  const queryClient = useQueryClient();
  const markPagesStale = useMarkPagesStale(kind, coveId);
  const rereadSetup = useRereadSetupOnRefusal();
  const cardIs = (scene: PressedScene, press: CardPress["press"]) =>
    dispatch({ type: "cardPress", scene, press });

  // One mutation for every card, so each press is kept by its scene and not by the mutation, which
  // holds the last one alone.
  const { mutate } = useMutation({
    mutationFn: async (sent: SentPress) => {
      const path = { kind, coveId, providerSceneId: sent.scene.providerSceneId };
      const { data } = sent.anyway
        ? await CARD_VERBS[sent.verb]({ path, query: { anyway: true }, throwOnError: true })
        : await CARD_VERBS[sent.verb]({ path, throwOnError: true });
      return data;
    },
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

  return {
    pressCard: (verb, { providerSceneId, title }) =>
      mutate({ verb, scene: { providerSceneId, title }, anyway: false }),
    pressCardAnyway: (verb, { providerSceneId, title }) =>
      mutate({ verb, scene: { providerSceneId, title }, anyway: true }),
  };
}
