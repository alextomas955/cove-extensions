/** One scene's data layer: the only place that reads what Whisparr holds for a video. */
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import {
  whisparrSyncAddScene,
  whisparrSyncExcludeScene,
  whisparrSyncGetSceneDetailOptions,
  whisparrSyncGetSceneDetailQueryKey,
  whisparrSyncMonitorScene,
  whisparrSyncRemoveSceneExclusion,
  whisparrSyncSearchScene,
  whisparrSyncUnmonitorScene,
  type SceneDetailView,
  type SceneRefusalKind,
} from "../wire";
import { announceCardsChanged } from "../common/lib/cardsChanged";
import { OWN_FEEDBACK } from "../common/lib/ownFeedback";
import type { AsyncRead } from "../common/ui/asyncRegionLogic";
import { searchIsWithWhisparrIn, sceneVerbRefusalIn, type SceneVerb } from "./sceneControlLogic";

export interface SceneDetail {
  readonly read: AsyncRead;
  /** Null before any read has answered. */
  readonly view: SceneDetailView | null;
  /** A verb is in flight, so no control on the tab is pressable. */
  readonly acting: boolean;
  /**
   * The last verb produced no answer at all. It holds no answer body: Whisparr can answer a
   * refused verb with a body carrying a full stack trace.
   */
  readonly actionFailed: boolean;
  readonly actionRefusal: SceneRefusalKind | null;
  /** The last search was read back off the instance under its own command id. */
  readonly searchIsWithWhisparr: boolean;
  /** Carries out one verb for this scene and then reads its facts back. */
  readonly act: (verb: SceneVerb) => void;
}

// No body on any of them: which scene a verb touches is a path segment.
const SCENE_VERBS = {
  add: whisparrSyncAddScene,
  monitor: whisparrSyncMonitorScene,
  unmonitor: whisparrSyncUnmonitorScene,
  search: whisparrSyncSearchScene,
  exclude: whisparrSyncExcludeScene,
  removeExclusion: whisparrSyncRemoveSceneExclusion,
} satisfies Record<SceneVerb, unknown>;

interface SceneAction {
  readonly coveId: number;
  readonly verb: SceneVerb;
}

export function useSceneDetail(coveId: number): SceneDetail {
  const queryClient = useQueryClient();

  const query = useQuery(whisparrSyncGetSceneDetailOptions({ path: { coveId } }));

  const mutation = useMutation({
    mutationFn: async ({ coveId: id, verb }: SceneAction) =>
      (await SCENE_VERBS[verb]({ path: { coveId: id }, throwOnError: true })).data,
    meta: OWN_FEEDBACK,
    onSuccess: (_answer, { coveId: id }) => {
      // Not awaited: the controls are released when the verb is answered, not when the read lands.
      void queryClient.invalidateQueries({
        queryKey: whisparrSyncGetSceneDetailQueryKey({ path: { coveId: id } }),
      });
      // The card badge on the list this page was reached from is cached for the browser's
      // lifetime, so without this it draws the state from before the verb once the reader
      // navigates back.
      announceCardsChanged("video", [id]);
    },
  });

  // The host keeps this tab across a navigation between two video pages, so a verb started on the
  // first can settle after the second has mounted. Its outcome is not this video's.
  const own = mutation.variables?.coveId === coveId;
  // Only the refusal member and the confirmation are read: Whisparr can answer a refused verb with
  // a body carrying a full stack trace.
  const answer = own && mutation.isSuccess ? mutation.data : null;

  return {
    read: {
      reading: query.isFetching,
      failed: query.isError,
      hasContent: query.data !== undefined,
    },
    view: query.data ?? null,
    acting: own && mutation.isPending,
    actionFailed: own && mutation.isError,
    actionRefusal: answer === null ? null : (sceneVerbRefusalIn(answer) ?? "none"),
    searchIsWithWhisparr: answer === null ? false : searchIsWithWhisparrIn(answer),
    act: (verb) => {
      mutation.mutate({ coveId, verb });
    },
  };
}
