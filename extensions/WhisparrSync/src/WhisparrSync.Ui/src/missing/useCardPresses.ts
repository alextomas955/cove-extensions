import { useEffect, type Dispatch } from "react";
import { useMutation, useQueryClient, type Mutation } from "@tanstack/react-query";

import {
  whisparrSyncExcludeMissingScene,
  whisparrSyncGetMissingPageQueryKey,
  whisparrSyncMonitorMissingScene,
  whisparrSyncRemoveMissingSceneDownload,
  whisparrSyncRemoveMissingSceneExclusion,
  whisparrSyncSearchMissingScene,
  whisparrSyncUnmonitorMissingScene,
  type DownloadRemovalResult,
  type MissingBulkVerb,
  type MissingPageView,
  type WhisparrEntityKind,
} from "../wire";
import { OWN_FEEDBACK } from "../common/lib/ownFeedback";
import { failedPressOf, pressOf, type LastMutation } from "../common/lib/press";
import { useRereadSetupOnRefusal } from "../common/lib/useSetup";
import type { CardPress, StoppableVerb } from "./cardContent";
import { pageWithout, sceneThatLeft, type MissingEvent, type PressedScene } from "./missingPresses";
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

/** Unmonitors the scene and has Whisparr delete the downloads of it that still run. */
export type RemoveDownloads = (scene: PressedScene) => void;

type SentPress =
  | { readonly verb: MissingBulkVerb; readonly scene: PressedScene; readonly anyway: false }
  | { readonly verb: StoppableVerb; readonly scene: PressedScene; readonly anyway: true };

// A caller passes its whole card, and a press outlasts the page that the card is on.
const pressedScene = ({ providerSceneId, title, sceneUrl }: PressedScene): PressedScene => ({
  providerSceneId,
  title,
  sceneUrl,
});

const removalKey = (kind: WhisparrEntityKind, coveId: number) => [
  "whisparr-sync",
  "remove-download",
  kind,
  coveId,
];

type Removal = Mutation<DownloadRemovalResult, Error, PressedScene>;

/**
 * The server waits for Whisparr's queue, and Cove takes the tab away when another one is opened.
 * This tells the tab that comes back of the removals that still run, and of their end.
 */
function useRemovalsUnderWay(
  kind: WhisparrEntityKind,
  coveId: number,
  dispatch: Dispatch<MissingEvent>,
): void {
  const changes = useQueryClient().getMutationCache();
  useEffect(() => {
    const running = changes.findAll({
      mutationKey: removalKey(kind, coveId),
      status: "pending",
    }) as Removal[];
    const tell = ({ state }: Removal) => {
      const press = pressOf({ ...state, variables: "removeDownload" } as LastMutation<
        "removeDownload",
        DownloadRemovalResult
      >);
      if (state.variables !== undefined && press.kind !== "atRest") {
        dispatch({ type: "cardPress", scene: state.variables, press });
      }
    };
    running.forEach(tell);
    return changes.subscribe(() => {
      for (const ended of running.filter(({ state }) => state.status !== "pending")) {
        running.splice(running.indexOf(ended), 1);
        tell(ended);
      }
    });
  }, [changes, kind, coveId, dispatch]);
}

export function useCardPresses(
  kind: WhisparrEntityKind,
  coveId: number,
  dispatch: Dispatch<MissingEvent>,
): {
  pressCard: PressCard;
  pressCardAnyway: PressCardAnyway;
  removeDownloads: RemoveDownloads;
} {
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
      if (verb === "search" && answer.refusal.kind === "none") {
        dispatch({ type: "searchSent", at: Date.now() });
      }
      const left = sceneThatLeft(scene, press);
      if (left === null) return;
      // Until the read that follows is answered, the card would offer its old actions.
      queryClient.setQueriesData<MissingPageView>(
        { queryKey: whisparrSyncGetMissingPageQueryKey({ path: { kind, coveId } }) },
        (page) => page && pageWithout(page, left),
      );
    },
    onError: (error, { verb, scene }) => {
      void rereadSetup(error);
      cardIs(scene, failedPressOf(verb, error));
    },
    // After a failure too: the change can reach Whisparr and its answer not reach the browser.
    onSettled: markPagesStale,
  });

  useRemovalsUnderWay(kind, coveId, dispatch);
  const { mutate: remove } = useMutation({
    mutationKey: removalKey(kind, coveId),
    mutationFn: async ({ providerSceneId }: PressedScene) =>
      (
        await whisparrSyncRemoveMissingSceneDownload({
          path: { kind, coveId, providerSceneId },
          throwOnError: true,
        })
      ).data,
    meta: OWN_FEEDBACK,
    onMutate: (scene) => cardIs(scene, { kind: "inFlight", sent: "removeDownload" }),
    onSuccess: (answer, scene) =>
      cardIs(scene, { kind: "answered", sent: "removeDownload", answer }),
    onError: (error, scene) => {
      void rereadSetup(error);
      cardIs(scene, failedPressOf("removeDownload" as const, error));
    },
    onSettled: markPagesStale,
  });

  return {
    removeDownloads: (scene) => remove(pressedScene(scene)),
    pressCard: (verb, scene) => mutate({ verb, scene: pressedScene(scene), anyway: false }),
    pressCardAnyway: (verb, scene) => mutate({ verb, scene: pressedScene(scene), anyway: true }),
  };
}
