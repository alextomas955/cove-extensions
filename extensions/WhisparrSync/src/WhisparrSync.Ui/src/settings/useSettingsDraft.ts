/**
 * The settings page's data layer: the only place that writes the settings or asks for a connection
 * test.
 *
 * The unsaved edit is local state: `edit` holds only the members the user changed. The form shows
 * those over the stored settings, so a later read never types over the user, and a member the user
 * left alone follows what is stored.
 */
import { useState } from "react";
import { useMutation, useQueryClient, type Query } from "@tanstack/react-query";

import {
  whisparrSyncGetAddChoicesQueryKey,
  whisparrSyncGetSettingsQueryKey,
  whisparrSyncGetSetupCheckQueryKey,
  whisparrSyncSaveSettingsMutation,
  whisparrSyncTestConnectionMutation,
  type ConnectionTestView,
  type PerformersInWhisparr,
  type QualityProfileChoice,
  type UpgradeBehavior,
  type WhisparrSyncSettingsSaveRequest,
  type WhisparrSyncSettingsSaveResult,
  type WhisparrSyncSettingsView,
} from "../wire";
import { OWN_FEEDBACK } from "../common/lib/ownFeedback";
import { afterAddressEdit, NO_TRANSIENT_TEST, type TransientTest } from "./connectLogic";
import {
  draftFor,
  refusedChoicesSummary,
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
  /** Saved without some of what was sent, which `notSaved` says. */
  | { readonly status: "partlySaved"; readonly notSaved: string }
  | { readonly status: "failed" };

export interface UseSettingsDraft {
  readonly draft: SettingsDraft;
  readonly test: TransientTest;
  readonly save: SaveState;
  readonly editAddress: (next: string) => void;
  readonly editKey: (next: string) => void;
  /** Marks the stored key for removal by the next save, or takes that mark back. */
  readonly clearStoredKey: (cleared: boolean) => void;
  readonly editWebAddress: (next: string) => void;
  /** Null chooses the default. `address` is the Whisparr whose lists the choice was made from. */
  readonly editQualityProfile: (next: QualityProfileChoice | null, address: string | null) => void;
  /** @see editQualityProfile */
  readonly editRootFolder: (next: string | null, address: string | null) => void;
  readonly editBehavior: (next: UpgradeBehavior) => void;
  readonly editLinkAfterScan: (next: boolean) => void;
  readonly editPerformers: (next: PerformersInWhisparr) => void;
  /** Returns every member of the draft to what is stored. */
  readonly discard: () => void;
  /** Tests the address and key the form holds. A test started while another is in flight supersedes it. */
  readonly runTest: () => void;
  /** Saves what is unsaved. */
  readonly saveDraft: () => void;
  /**
   * Tests the address and key the form holds, and saves them once Whisparr answers.
   *
   * @param onStored runs once the pair is stored
   */
  readonly connect: (onStored: () => void) => void;
}

/** @param settings what is stored, as the last read answered it */
export function useSettingsDraft(settings: WhisparrSyncSettingsView): UseSettingsDraft {
  const queryClient = useQueryClient();

  const [edit, setEdit] = useState<Partial<SettingsDraft>>({});
  const [test, setTest] = useState<TransientTest>(NO_TRANSIENT_TEST);
  const draft: SettingsDraft = { ...draftFor(settings), ...edit };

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
    onMutate: () => edit,
    onSuccess: ({ settings: stored, addChoicesRefused }, { body }, sent) => {
      // The answer is the authority on what is stored, also where it left a choice out. The fields
      // stay open during a save, so a member changed since then is still unsaved.
      queryClient.setQueryData(whisparrSyncGetSettingsQueryKey(), stored);
      setEdit((held) => changedSince(sent, held));
      // Every other section goes on reading what it read while the connection is the same. Refused
      // choices mean that another page changed it.
      if (body.connection === null && !addChoicesRefused) return;
      // The held setup reading and Whisparr's two lists describe the connection before this one, so
      // they are dropped rather than shown until the next ones answer.
      void queryClient.resetQueries({ queryKey: whisparrSyncGetSetupCheckQueryKey() });
      void queryClient.resetQueries({ queryKey: whisparrSyncGetAddChoicesQueryKey() });
      readAgainUnderTheConnection();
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
  const change = (next: Partial<SettingsDraft>) => {
    setEdit((held) => ({ ...held, ...next }));
    if (!saving.isPending) saving.reset();
  };

  const editAddress = (next: string) => {
    change({ address: next });
    setTest((held) => afterAddressEdit(held, draft.address, next));
  };

  // Typing a key takes back a pending removal. The two requests contradict each other, so the later
  // one wins. A test result describes the key it was sent, so either one retires it.
  const editKey = (next: string) => {
    change({ apiKey: next, keyCleared: false });
    setTest(NO_TRANSIENT_TEST);
  };

  const clearStoredKey = (cleared: boolean) => {
    change({ keyCleared: cleared, apiKey: "" });
    setTest(NO_TRANSIENT_TEST);
  };

  const editWebAddress = (next: string) => {
    change({ webAddress: next });
  };

  // The first address is kept, so a choice made from an older list is never sent under a newer one.
  const changeAddChoice = (
    next: Pick<Partial<SettingsDraft>, "qualityProfile" | "rootFolder">,
    address: string | null,
  ) => {
    change({ ...next, addChoicesAddress: edit.addChoicesAddress ?? address });
  };

  const editQualityProfile = (next: QualityProfileChoice | null, address: string | null) => {
    changeAddChoice({ qualityProfile: next }, address);
  };

  const editRootFolder = (next: string | null, address: string | null) => {
    changeAddChoice({ rootFolder: next }, address);
  };

  const editBehavior = (next: UpgradeBehavior) => {
    change({ upgradeBehavior: next });
  };

  const editLinkAfterScan = (next: boolean) => {
    change({ linkAfterScan: next });
  };

  const editPerformers = (next: PerformersInWhisparr) => {
    change({ performersInWhisparr: next });
  };

  const discard = () => {
    setEdit({});
    if (!testsStoredConnection(settings, draft)) setTest(NO_TRANSIENT_TEST);
    if (!saving.isPending) saving.reset();
  };

  // Sending both as null asks about the stored connection. A pair is sent only when the form holds
  // one, because the browser never has the stored key.
  const ask = (
    body: { address: string | null; apiKey: string | null },
    address: string,
    onAnswer: (result: ConnectionTestView) => void,
  ) => {
    // An edit that retires this running test retires its answer too.
    const running: TransientTest = { phase: "running", address };
    const show = (next: TransientTest) => {
      setTest((held) => (held === running ? next : held));
    };
    setTest(running);

    // Callbacks passed to `mutate` run for the latest call only, so a superseded test reports
    // nothing.
    testing.mutate(
      { body },
      {
        onSuccess: (result) => {
          show({ phase: "answered", result });
          onAnswer(result);
        },
        onError: () => {
          show({ phase: "failed" });
        },
      },
    );
  };

  const askAboutThePair = (onAnswer: (result: ConnectionTestView) => void) => {
    ask({ address: draft.address, apiKey: draft.apiKey }, draft.address, onAnswer);
  };

  const askAboutTheStored = (address: string) => {
    ask({ address: null, apiKey: null }, address, () => {
      // Only a test against the stored address records a version.
      void queryClient.invalidateQueries({ queryKey: whisparrSyncGetSettingsQueryKey() });
      readAgainUnderTheConnection();
    });
  };

  const runTest = () => {
    if (testsStoredConnection(settings, draft)) askAboutTheStored(draft.address);
    else askAboutThePair(() => undefined);
  };

  const connect = (onStored: () => void) => {
    askAboutThePair((result) => {
      if (result.kind !== "connected") return;
      saving.mutate(
        { body: writeRequestFor(settings, draft) },
        {
          // The pair's own test records no version, so the stored connection is asked once.
          onSuccess: ({ settings: stored }) => {
            askAboutTheStored(stored.connection.address);
            onStored();
          },
        },
      );
    });
  };

  const saveDraft = () => {
    saving.mutate({ body: writeRequestFor(settings, draft) });
  };

  return {
    draft,
    test,
    save: saveStateOf(saving),
    editAddress,
    editKey,
    clearStoredKey,
    editWebAddress,
    editQualityProfile,
    editRootFolder,
    editBehavior,
    editLinkAfterScan,
    editPerformers,
    discard,
    runTest,
    saveDraft,
    connect,
  };
}

/**
 * The members of `held` whose value is not the one in `sent`. A quality profile or a root folder
 * among them keeps the address it was chosen from, which the save also sent.
 */
function changedSince(
  sent: Partial<SettingsDraft>,
  held: Partial<SettingsDraft>,
): Partial<SettingsDraft> {
  const changed: Partial<SettingsDraft> = Object.fromEntries(
    Object.entries(held).filter(([member, value]) => sent[member as keyof SettingsDraft] !== value),
  );
  return "qualityProfile" in changed || "rootFolder" in changed
    ? { ...changed, addChoicesAddress: held.addChoicesAddress }
    : changed;
}

function saveStateOf(saving: {
  isPending: boolean;
  data: WhisparrSyncSettingsSaveResult | undefined;
  variables: { body: WhisparrSyncSettingsSaveRequest } | undefined;
  error: unknown;
}): SaveState {
  if (saving.isPending) return { status: "saving" };
  if (saving.data !== undefined && saving.variables !== undefined) {
    return saving.data.addChoicesRefused
      ? { status: "partlySaved", notSaved: refusedChoicesSummary(saving.variables.body) }
      : { status: "saved" };
  }
  if (saving.error !== null) return { status: "failed" };
  return { status: "idle" };
}
