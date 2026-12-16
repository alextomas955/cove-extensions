/**
 * The settings page's data layer: the only place that reads the settings, writes them, or asks for
 * a connection test.
 *
 * The unsaved edit is local state: `edit`, null until the user changes something. The form shows
 * the edit when there is one and the stored settings otherwise, so a read that lands after someone
 * started typing never types over them.
 */
import { useState } from "react";
import { useMutation, useQuery, useQueryClient, type Query } from "@tanstack/react-query";
import { errorText } from "@cove-extensions/ui-shared/extensionRequest";

import {
  whisparrSyncGetSettingsOptions,
  whisparrSyncGetSettingsQueryKey,
  whisparrSyncGetSetupCheckQueryKey,
  whisparrSyncSaveSettingsMutation,
  whisparrSyncTestConnectionMutation,
  type UpgradeBehavior,
  type WhisparrSyncSettingsView,
} from "../wire";
import { OWN_FEEDBACK } from "../common/lib/ownFeedback";
import { afterAddressEdit, NO_TRANSIENT_TEST, type TransientTest } from "./connectLogic";
import {
  shownDraft,
  testsStoredConnection,
  writeRequestFor,
  type SettingsDraft,
} from "./settingsDraftLogic";

// Every operation id carries the extension's own prefix, so a query key naming one is this
// extension's and not the host's.
const OPERATION_PREFIX = "whisparrSync";
const SETTINGS_OPERATION = whisparrSyncGetSettingsQueryKey()[0]._id;

// Every answer this extension holds was read under the stored connection, the entity pages' as
// well as this page's sections. The host's query cache keeps those between visits, so a page
// reached after a change would draw the previous instance's state. An answer no mounted view reads
// is only marked stale, so this sends no request for it. The settings answer is left alone: the
// caller puts the stored one in place itself.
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

export type SaveState =
  | { readonly status: "idle" }
  | { readonly status: "saving" }
  | { readonly status: "saved" }
  | { readonly status: "failed"; readonly message: string };

export interface UseSettingsDraft {
  /** Null before the first read answers, so "nothing has answered yet" is not "nothing is stored". */
  readonly settings: WhisparrSyncSettingsView | null;
  /** The last completed read failed, and no read is in flight. */
  readonly readFailed: boolean;
  readonly draft: SettingsDraft;
  readonly test: TransientTest;
  readonly save: SaveState;
  readonly editAddress: (next: string) => void;
  readonly editKey: (next: string) => void;
  /** Marks the stored key for removal by the next save, or takes that mark back. */
  readonly clearStoredKey: (cleared: boolean) => void;
  readonly editWebAddress: (next: string) => void;
  readonly editBehavior: (next: UpgradeBehavior) => void;
  readonly editLinkAfterScan: (next: boolean) => void;
  /** Returns every member of the draft to what is stored. */
  readonly discard: () => void;
  /** Tests the address and key the form holds. A test started while another is in flight supersedes it. */
  readonly runTest: () => void;
  /** Saves what is unsaved. */
  readonly saveDraft: () => void;
}

export function useSettingsDraft(): UseSettingsDraft {
  const queryClient = useQueryClient();
  const query = useQuery(whisparrSyncGetSettingsOptions());
  const settings = query.data ?? null;

  const [edit, setEdit] = useState<SettingsDraft | null>(null);
  const [test, setTest] = useState<TransientTest>(NO_TRANSIENT_TEST);
  const draft = shownDraft(edit, settings);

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
    onSuccess: (view, { body }) => {
      // What was entered is now what is stored, so the answer is the authority again.
      queryClient.setQueryData(whisparrSyncGetSettingsQueryKey(), view);
      setEdit(null);
      // A save that did not write the connection leaves every other section reading what it read.
      if (body.connection !== null) readAgainUnderTheConnection();
    },
    onSettled: checkSetupAgain,
  });

  const testing = useMutation({
    ...whisparrSyncTestConnectionMutation(),
    meta: OWN_FEEDBACK,
    onSettled: checkSetupAgain,
  });

  // An edit and a report of the last save cannot stand together: the bar would say the settings
  // were saved while holding something that is not. A save in flight keeps its own report.
  const change = (next: SettingsDraft) => {
    setEdit(next);
    if (!saving.isPending) saving.reset();
  };

  // What the address field shows, which is empty until the settings read answers.
  const addressInField = draft.address ?? "";

  const editAddress = (next: string) => {
    change({ ...draft, address: next });
    setTest((held) => afterAddressEdit(held, addressInField, next));
  };

  // Typing a key takes back a pending removal. The two requests contradict each other, so the later
  // one wins.
  const editKey = (next: string) => {
    change({ ...draft, apiKey: next, keyCleared: false });
  };

  const clearStoredKey = (cleared: boolean) => {
    change({ ...draft, keyCleared: cleared, apiKey: "" });
  };

  const editWebAddress = (next: string) => {
    change({ ...draft, webAddress: next });
  };

  const editBehavior = (next: UpgradeBehavior) => {
    change({ ...draft, upgradeBehavior: next });
  };

  const editLinkAfterScan = (next: boolean) => {
    change({ ...draft, linkAfterScan: next });
  };

  const discard = () => {
    if (settings === null) return;
    setEdit(null);
    setTest((held) => afterAddressEdit(held, addressInField, settings.connection.address));
    if (!saving.isPending) saving.reset();
  };

  const runTest = () => {
    const asksAboutStored = testsStoredConnection(settings, draft);
    // Captured now rather than when the answer lands, so the result names the address that was in
    // the field when the test ran.
    const address = addressInField;
    setTest({ phase: "running", address });

    // Sending both as null asks about the stored connection. A pair is sent only when the form holds
    // one, because the browser never has the stored key.
    const asked = asksAboutStored
      ? { address: null, apiKey: null }
      : { address, apiKey: draft.apiKey };

    // Callbacks passed to `mutate` run for the latest call only, so a superseded test reports
    // nothing.
    testing.mutate(
      { body: asked },
      {
        onSuccess: (result) => {
          setTest({ phase: "answered", address, result });
          // Only a test against the stored address records a version.
          if (asksAboutStored) {
            void queryClient.invalidateQueries({ queryKey: whisparrSyncGetSettingsQueryKey() });
            readAgainUnderTheConnection();
          }
        },
        onError: (err) => {
          setTest({ phase: "failed", address, message: errorText(err) });
        },
      },
    );
  };

  const saveDraft = () => {
    saving.mutate({ body: writeRequestFor(settings, draft) });
  };

  // A read in flight is not yet a failure, whatever the one before it came to.
  const readFailed = query.isError && !query.isFetching;

  return {
    settings,
    readFailed,
    draft,
    test,
    save: saveStateOf(saving),
    editAddress,
    editKey,
    clearStoredKey,
    editWebAddress,
    editBehavior,
    editLinkAfterScan,
    discard,
    runTest,
    saveDraft,
  };
}

function saveStateOf(saving: {
  isPending: boolean;
  isSuccess: boolean;
  error: unknown;
}): SaveState {
  if (saving.isPending) return { status: "saving" };
  if (saving.isSuccess) return { status: "saved" };
  if (saving.error !== null) return { status: "failed", message: errorText(saving.error) };
  return { status: "idle" };
}
