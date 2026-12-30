/**
 * `edits` holds only the members the user changed, over the stored settings, so a later read never
 * types over the user.
 */
import { useEffect, useState } from "react";
import { useMutation, useQueryClient, type Query } from "@tanstack/react-query";
import { SAVED_REPORT_MS } from "@cove-extensions/ui-shared";

import {
  whisparrSyncGetDownloadsPauseQueryKey,
  whisparrSyncGetQualityProfilesQueryKey,
  whisparrSyncGetSettingsQueryKey,
  whisparrSyncGetSetupCheckQueryKey,
  whisparrSyncSaveSettingsMutation,
  whisparrSyncTestConnectionMutation,
  type WhisparrSyncSettingsView,
} from "../wire";
import { OWN_FEEDBACK } from "../common/lib/ownFeedback";
import { pressOf } from "../common/lib/press";
import { isAddressEdit } from "./address";
import {
  draftFor,
  testsStoredConnection,
  writeRequestFor,
  type PlainSettings,
  type SettingsDraft,
} from "./settingsDraft";

// Every operation id carries this prefix, so it tells this extension's queries from Cove's.
const OPERATION_PREFIX = "whisparrSync";
const SETTINGS_OPERATION = whisparrSyncGetSettingsQueryKey()[0]._id;

// Every answer was read under the stored connection, and Cove's query cache keeps them between
// visits. The settings answer is left alone, because the caller puts the stored one in place.
function readUnderTheConnection(query: Query): boolean {
  const head: unknown = query.queryKey[0];
  return (
    typeof head === "object" &&
    head !== null &&
    "_id" in head &&
    typeof head._id === "string" &&
    head._id.startsWith(OPERATION_PREFIX) &&
    head._id !== SETTINGS_OPERATION
  );
}

// Asks about the stored connection. The browser never has the stored key, so it cannot send the pair.
const THE_STORED = { body: { address: null, apiKey: null } };

export type UseSettingsDraft = ReturnType<typeof useSettingsDraft>;

export function useSettingsDraft(settings: WhisparrSyncSettingsView) {
  const queryClient = useQueryClient();

  const [edits, setEdits] = useState<Partial<SettingsDraft>>({});
  const draft: SettingsDraft = { ...draftFor(settings), ...edits };

  const readAgainUnderTheConnection = () => {
    void queryClient.invalidateQueries({ predicate: readUnderTheConnection });
  };

  // The server drops its held setup reading once either route has answered, whatever it answered.
  const checkSetupAgain = () => {
    void queryClient.invalidateQueries({ queryKey: whisparrSyncGetSetupCheckQueryKey() });
  };

  const saving = useMutation({
    ...whisparrSyncSaveSettingsMutation(),
    meta: OWN_FEEDBACK,
    onMutate: () => edits,
    onSuccess: ({ settings: stored, qualityProfileRefused }, { body }, sent) => {
      // The answer says what is stored. The fields stay open during a save, so a member changed
      // since then is still unsaved.
      queryClient.setQueryData(whisparrSyncGetSettingsQueryKey(), stored);
      setEdits((held) => changedSince(sent, held));
      // A refused profile means that another page changed the connection.
      const moved = body.connection !== null || qualityProfileRefused;
      if (moved) {
        // The held setup reading, Whisparr's profiles and the state of its downloads describe the
        // connection before this one, so they are dropped rather than shown until the next ones
        // answer.
        void queryClient.resetQueries({ queryKey: whisparrSyncGetSetupCheckQueryKey() });
        void queryClient.resetQueries({ queryKey: whisparrSyncGetQualityProfilesQueryKey() });
        void queryClient.resetQueries({ queryKey: whisparrSyncGetDownloadsPauseQueryKey() });
      }
      // The links to Whisparr's pages in the answers of other pages are made from the web address.
      if (moved || body.webAddress !== null) readAgainUnderTheConnection();
    },
    onSettled: checkSetupAgain,
  });

  // A save that left the quality profile out keeps its report, because the user has to act on it.
  const savedWhole = saving.isSuccess && !saving.data.qualityProfileRefused;
  const { reset: dropSaveReport } = saving;
  useEffect(() => {
    if (!savedWhole) return;
    const timer = setTimeout(dropSaveReport, SAVED_REPORT_MS);
    return () => clearTimeout(timer);
  }, [savedWhole, dropSaveReport]);

  const testing = useMutation({
    ...whisparrSyncTestConnectionMutation(),
    meta: OWN_FEEDBACK,
    onSuccess: (_, { body }) => {
      if (body.address !== null) return;
      // Only a test of the stored connection records a version.
      void queryClient.invalidateQueries({ queryKey: whisparrSyncGetSettingsQueryKey() });
      readAgainUnderTheConnection();
    },
    onSettled: checkSetupAgain,
  });

  // The bar cannot say that the settings were saved while it holds something unsaved.
  const change = (next: Partial<SettingsDraft>) => {
    setEdits((held) => ({ ...held, ...next }));
    if (!saving.isPending) saving.reset();
  };

  const typedPair = () => ({ body: { address: draft.address, apiKey: draft.apiKey } });

  return {
    draft,
    /** An edit of the address or the key drops it, in flight or answered. */
    testPress: pressOf(testing),
    savePress: pressOf(saving),
    edit: (next: Partial<PlainSettings>) => change(next),
    editAddress: (next: string) => {
      change({ address: next });
      if (isAddressEdit(draft.address, next)) testing.reset();
    },
    // Typing a key takes back a pending removal.
    editKey: (next: string) => {
      change({ apiKey: next, keyCleared: false });
      testing.reset();
    },
    clearStoredKey: (cleared: boolean) => {
      change({ keyCleared: cleared, apiKey: "" });
      testing.reset();
    },
    discard: () => {
      setEdits({});
      if (!testsStoredConnection(settings, draft)) testing.reset();
      if (!saving.isPending) saving.reset();
    },
    /** A test started while another is in flight supersedes it. */
    test: () => testing.mutate(testsStoredConnection(settings, draft) ? THE_STORED : typedPair()),
    save: () => saving.mutate({ body: writeRequestFor(settings, draft) }),
    /**
     * Saves the pair once Whisparr answers a test of it.
     *
     * @param onStored runs once the pair is stored
     */
    connect: (onStored: () => void) => {
      saving.reset();
      testing.mutate(typedPair(), {
        onSuccess: ({ kind }) => {
          if (kind !== "connected") return;
          saving.mutate(
            { body: writeRequestFor(settings, draft) },
            {
              // The pair's own test records no version, so the stored connection is asked once.
              onSuccess: () => {
                testing.mutate(THE_STORED);
                onStored();
              },
            },
          );
        },
      });
    },
  };
}

/** A changed quality profile keeps the address it was chosen from, which the save also sent. */
function changedSince(
  sent: Partial<SettingsDraft>,
  held: Partial<SettingsDraft>,
): Partial<SettingsDraft> {
  const before: Readonly<Record<string, unknown>> = sent;
  const changed: Partial<SettingsDraft> = Object.fromEntries(
    Object.entries(held).filter(([member, value]) => before[member] !== value),
  );
  return "qualityProfile" in changed
    ? { ...changed, qualityProfileAddress: held.qualityProfileAddress }
    : changed;
}
