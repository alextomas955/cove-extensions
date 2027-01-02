/** The releases that Whisparr's indexers offer for one scene, and the download of one of them. */
import { useState } from "react";
import { queryOptions, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { isRefusal } from "@cove-extensions/ui-shared/extensionRequest";

import {
  whisparrSyncDownloadMissingSceneRelease,
  whisparrSyncDownloadSceneRelease,
  whisparrSyncFindMissingSceneReleases,
  whisparrSyncFindSceneReleases,
  whisparrSyncGetMissingSceneReleases,
  whisparrSyncGetSceneReleases,
  whisparrSyncRemoveMissingSceneExclusion,
  whisparrSyncRemoveSceneExclusion,
  type FoundReleasesView,
  type Refusal,
  type ReleaseDownloadRequest,
  type ReleaseDownloadResult,
  type ReleaseSearchStage,
  type ReleaseSending,
  type WhisparrEntityKind,
} from "../../wire";
import { OWN_FEEDBACK } from "./ownFeedback";
import { failedPressOf, pressOf, type Press } from "./press";
import { useRereadSetupOnRefusal } from "./useSetup";
import { retryUnlessRefused } from "./wireErrors";

/** What names the scene: its video, or its card on the Missing tab of a studio or a performer. */
export type ReleasesPlace =
  | { readonly on: "tab"; readonly coveId: number }
  | {
      readonly on: "card";
      readonly kind: WhisparrEntityKind;
      readonly coveId: number;
      readonly providerSceneId: string;
    };

/**
 * `open` searches only where there is no list. `add` has Cove add the scene to Whisparr first, which
 * only a card can need.
 */
export type ReleaseSearchAsk = "open" | "again" | "add" | "removeExclusion";

/** The refusal is null where a list was there already. */
export type ReleaseSearchPress = Press<ReleaseSearchAsk, Refusal | null>;

const UNDER_WAY_REREAD_MS = 2_000;

// The dialog reads more often, and both read into one cache.
const CONTROL_REREAD_MS = 5_000;

// A list that got too old is replaced within this time. The server looks for the scene in the library
// at each of these reads.
const LIST_REREAD_MS = 60_000;

function routesOf(place: ReleasesPlace) {
  if (place.on === "tab") {
    const path = { coveId: place.coveId };
    return {
      read: (signal: AbortSignal) =>
        whisparrSyncGetSceneReleases({ path, signal, throwOnError: true }),
      find: () => whisparrSyncFindSceneReleases({ path, throwOnError: true }),
      download: (body: ReleaseDownloadRequest) =>
        whisparrSyncDownloadSceneRelease({ path, body, throwOnError: true }),
      removeExclusion: () => whisparrSyncRemoveSceneExclusion({ path, throwOnError: true }),
    };
  }
  const { kind, coveId, providerSceneId } = place;
  const path = { kind, coveId, providerSceneId };
  return {
    read: (signal: AbortSignal) =>
      whisparrSyncGetMissingSceneReleases({ path, signal, throwOnError: true }),
    find: (add: boolean) =>
      whisparrSyncFindMissingSceneReleases({
        path,
        ...(add ? { query: { add } } : {}),
        throwOnError: true,
      }),
    download: (body: ReleaseDownloadRequest) =>
      whisparrSyncDownloadMissingSceneRelease({ path, body, throwOnError: true }),
    removeExclusion: () => whisparrSyncRemoveMissingSceneExclusion({ path, throwOnError: true }),
  };
}

const readOf = (place: ReleasesPlace) =>
  queryOptions<FoundReleasesView>({
    queryKey: ["whisparr-sync", "releases", place],
    queryFn: async ({ signal }) => (await routesOf(place).read(signal)).data,
    retry: retryUnlessRefused,
  });

const isUnderWay = (stage: ReleaseSearchStage | undefined): stage is "waiting" | "searching" =>
  stage === "waiting" || stage === "searching";

/**
 * For the control that opens the dialog. It reads nothing until the dialog was open once, so a page of
 * cards sends no reads.
 *
 * @returns null where no search is under way, or where the last read failed
 */
export function useReleaseSearchStage(place: ReleasesPlace): "waiting" | "searching" | null {
  const { data, isError } = useQuery({
    ...readOf(place),
    enabled: ({ state }) => isUnderWay(state.data?.stage),
    refetchInterval: CONTROL_REREAD_MS,
  });
  return !isError && isUnderWay(data?.stage) ? data.stage : null;
}

/** @param onSceneChanged called after Cove added the scene to Whisparr or removed its exclusion */
export function useReleases(
  place: ReleasesPlace,
  onSceneChanged: () => void,
): {
  readonly view: FoundReleasesView | undefined;
  readonly press: ReleaseSearchPress;
  readonly search: (ask: ReleaseSearchAsk) => void;
} {
  const rereadSetup = useRereadSetupOnRefusal();
  // Nothing is read on the interval before the search is answered, so no older list shows meanwhile.
  const [follows, setFollows] = useState(false);
  const {
    data: view,
    error,
    refetch,
  } = useQuery({
    ...readOf(place),
    enabled: follows,
    refetchOnWindowFocus: false,
    refetchInterval: ({ state: { data } }) =>
      isUnderWay(data?.stage) || data?.releases.some(({ sending }) => sending === "sending")
        ? UNDER_WAY_REREAD_MS
        : LIST_REREAD_MS,
  });
  const mutation = useMutation({
    mutationFn: async (ask: ReleaseSearchAsk): Promise<Refusal | null> => {
      const routes = routesOf(place);
      if (ask === "open") {
        const { data } = await refetch({ throwOnError: true });
        if (data?.stage === "found" || isUnderWay(data?.stage)) return null;
      }
      if (ask === "removeExclusion") {
        const { refusal } = (await routes.removeExclusion()).data;
        if (refusal.kind !== "none" && refusal.kind !== "sceneIsNotExcluded") return refusal;
      }
      const { refusal } = (await routes.find(ask === "add")).data;
      // Also ends a read that is on its way, which can still answer with the list before this search.
      if (refusal.kind === "none") await refetch({ throwOnError: true });
      return refusal;
    },
    meta: OWN_FEEDBACK,
    onMutate: () => setFollows(false),
    onSuccess: () => setFollows(true),
    onError: (error) => {
      void rereadSetup(error);
    },
    onSettled: (_answer, _error, ask) => {
      if (ask === "add" || ask === "removeExclusion") onSceneChanged();
    },
  });

  const press = pressOf(mutation);
  // The search would seem to run for as long as Cove does not answer. A list that is there stays.
  const lostSight = press.kind === "answered" && error !== null && isUnderWay(view?.stage);
  return {
    view,
    press: lostSight ? failedPressOf(press.sent, error) : press,
    search: mutation.mutate,
  };
}

/**
 * The download of one release. That it was sent, or that it can have been sent, is kept with the list, so
 * it still shows after the row was hidden or the dialog was closed. Why one was not sent goes with the row.
 *
 * @param onSent called where Whisparr can have given the release to its download client
 */
export function useReleaseDownload(
  place: ReleasesPlace,
  request: { readonly searchId: string | null; readonly releaseId: number },
  onSent: () => void,
): { readonly press: Press<void, ReleaseDownloadResult>; readonly download: () => void } {
  const queryClient = useQueryClient();
  const rereadSetup = useRereadSetupOnRefusal();
  const { queryKey } = readOf(place);
  const keep = (sending: ReleaseSending) =>
    queryClient.setQueryData(queryKey, (view) =>
      view?.searchId === request.searchId
        ? {
            ...view,
            releases: view.releases.map((release) =>
              release.id === request.releaseId ? { ...release, sending } : release,
            ),
          }
        : view,
    );

  const mutation = useMutation({
    mutationFn: async () => (await routesOf(place).download(request)).data,
    meta: OWN_FEEDBACK,
    onMutate: () => {
      keep("sending");
    },
    onSuccess: ({ outcome }) => {
      switch (outcome) {
        case "sent":
          keep("sent");
          onSent();
          return;
        case "notConfirmed":
          keep("notConfirmed");
          onSent();
          return;
        case "alreadySent":
          void queryClient.invalidateQueries({ queryKey });
          onSent();
          return;
        default:
          keep("notSent");
      }
    },
    onError: (error) => {
      void rereadSetup(error);
      // With no answer of Cove, Whisparr can have the release all the same.
      if (isRefusal(error)) {
        keep("notSent");
        return;
      }

      keep("notConfirmed");
      onSent();
    },
  });
  return { press: pressOf(mutation), download: () => mutation.mutate() };
}
