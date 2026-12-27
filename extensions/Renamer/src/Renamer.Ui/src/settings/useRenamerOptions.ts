/**
 * The options load and save data layer for the settings page.
 *
 * Both ends of the persistence go through the extension's own `/options` route, so the defaults, the
 * stored spelling, an unreadable blob and the one-time conversions are decided once, on the server
 * that also reads those settings when a rename runs. Every fact about the stored document is read
 * from the response rather than tracked beside it.
 *
 * The unsaved edit is one piece of local state: `draft`, null until the user changes something.
 * `options` is the draft when there is one and the saved document otherwise, so there is no second
 * copy to seed, no effect to sync it, and nothing to go stale if the query refetches.
 *
 * A save answers with the document as the server stored it, and that answer replaces the cached one.
 *
 * What the page says about saving is one derived value, {@link SaveBarState}, so no two parts of
 * the screen can disagree about which state the page is in or decide eligibility for themselves.
 */
import { useCallback, useEffect, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { SAVED_REPORT_MS } from "@cove-extensions/ui-shared";
import { errorText } from "@cove-extensions/ui-shared/extensionRequest";

import type { OptionsView, RenamerOptions, MultiValueOptions } from "./options";
import {
  renamerGetOptionsOptions,
  renamerGetOptionsQueryKey,
  renamerSaveOptionsMutation,
} from "../wire";

export type SetOption = <K extends keyof RenamerOptions>(key: K, value: RenamerOptions[K]) => void;

/**
 * What the page has to say about saving, as one value. The states a bar could otherwise be in at
 * once - an edit reported as saved, a recovery reported as an ordinary unsaved change, a Save
 * offered where the server refuses one - are not expressible here.
 */
export type SaveBarState =
  | { kind: "unsaved" }
  | { kind: "recovered" }
  | { kind: "blocked"; migration: "name" | "destination" }
  | { kind: "saved" }
  | { kind: "failed"; detail: string };

/**
 * Whether Save acts in `state`. A blocked save is one the endpoint refuses, and a reported save has
 * nothing left to send; every other state has a document the server would take.
 */
export function canSave(state: SaveBarState): boolean {
  return state.kind !== "blocked" && state.kind !== "saved";
}

export interface UseRenamerOptions {
  options: RenamerOptions | null;
  loading: boolean;
  loadError: string | null;
  saving: boolean;
  /** Null when the page has nothing to report about saving, which is also when the bar is absent. */
  saveBar: SaveBarState | null;
  recoveredFromBadBlob: boolean;
  pendingNameMigration: boolean;
  pendingDestinationMigration: boolean;
  dirty: boolean;
  load: () => Promise<void>;
  onSave: () => void;
  discard: () => void;
  set: SetOption;
  setMulti: (group: "performers" | "tags", patch: Partial<MultiValueOptions>) => void;
}

/**
 * The one state the bar is in, chosen in the order of what the user did last: the attempt they just
 * made, then an edit they have not sent, then the save that cleared one, then a stored document the
 * server could not read. An outstanding conversion replaces the two states that would offer a Save
 * the endpoint refuses, so the bar carries the refusal rather than a dead button.
 */
function buildSaveBar(state: {
  saveError: string | null;
  dirty: boolean;
  justSaved: boolean;
  recovered: boolean;
  pendingNameMigration: boolean;
  pendingDestinationMigration: boolean;
}): SaveBarState | null {
  const blocked: SaveBarState | null = state.pendingNameMigration
    ? { kind: "blocked", migration: "name" }
    : state.pendingDestinationMigration
      ? { kind: "blocked", migration: "destination" }
      : null;

  if (state.saveError !== null) return { kind: "failed", detail: state.saveError };
  if (state.dirty) return blocked ?? { kind: "unsaved" };
  if (state.justSaved) return { kind: "saved" };
  if (state.recovered) return blocked ?? { kind: "recovered" };
  return null;
}

export function useRenamerOptions(): UseRenamerOptions {
  const queryClient = useQueryClient();
  const query = useQuery({
    ...renamerGetOptionsOptions(),
    // The one assertion in this bundle, and it cannot be made a check. The schema marks every
    // settings member optional because a request may omit one, which a backend test covers; a
    // response never does, because the server fills them before it writes, which another backend
    // test covers. Those two facts cannot be told apart in one schema, and no runtime check here
    // can stand in for the second: a member the server stopped filling is an absent key, not an
    // undefined value, so nothing in the parsed response distinguishes it from a member that was
    // never declared. Verifying it would need the schema itself at runtime. The guarantee is held
    // on the server, where it is testable; this states where the panel relies on it.
    select: (view): OptionsView => view as OptionsView,
  });

  const [draft, setDraft] = useState<RenamerOptions | null>(null);

  const saving = useMutation({
    ...renamerSaveOptionsMutation(),
    // The save bar reports a failure, so the host's own message would be a second one.
    meta: { suppressGlobalError: true },
    onSuccess: async (view, { body }) => {
      const queryKey = renamerGetOptionsQueryKey();
      // A read that began before the write would put the older document back when it lands.
      await queryClient.cancelQueries({ queryKey });
      queryClient.setQueryData(queryKey, view);
      // No form input is disabled while a save runs, so an edit made since then is newer than what
      // was written and stays.
      setDraft((d) => (JSON.stringify(d) === JSON.stringify(body) ? null : d));
    },
  });

  const { isSuccess: justSaved, reset: dropSaveReport } = saving;
  useEffect(() => {
    if (!justSaved) return;
    const timer = setTimeout(dropSaveReport, SAVED_REPORT_MS);
    return () => {
      clearTimeout(timer);
    };
  }, [justSaved, dropSaveReport]);

  const saved = query.data?.options ?? null;
  const options = draft ?? saved;

  // The stored blob could not be read and the server answered with defaults. Non-blocking: the panel
  // renders so a Save rewrites a clean blob over the bad data.
  const recoveredFromBadBlob = query.data?.unreadable ?? false;
  // The stored blob still holds a shape the one-time conversion has not resolved. The server refuses
  // a save while either is true; the panel disables Save rather than letting the user meet a 409.
  const pendingNameMigration = query.data?.pendingNameMigration ?? false;
  const pendingDestinationMigration = query.data?.pendingDestinationMigration ?? false;

  const dirty = draft !== null && saved !== null && JSON.stringify(draft) !== JSON.stringify(saved);

  const onSave = () => {
    // Enforced here, not only on the Save button, because this is the single call site of the
    // write. The endpoint refuses too, and a 409 the panel could have avoided reads to the user as
    // a save that failed.
    if (options === null || pendingNameMigration || pendingDestinationMigration) return;
    saving.mutate({ body: options });
  };

  const discard = () => {
    setDraft(null);
    // The bar goes with the edit it was reporting on. Leaving it behind strands a sentence about
    // changes that are no longer on screen.
    dropSaveReport();
  };

  const set = useCallback(
    <K extends keyof RenamerOptions>(key: K, value: RenamerOptions[K]) => {
      setDraft((d) => {
        const base = d ?? saved;
        return base === null ? null : { ...base, [key]: value };
      });
    },
    [saved],
  );

  const setMulti = useCallback(
    (group: "performers" | "tags", patch: Partial<MultiValueOptions>) => {
      setDraft((d) => {
        const base = d ?? saved;
        return base === null ? null : { ...base, [group]: { ...base[group], ...patch } };
      });
    },
    [saved],
  );

  return {
    options,
    loading: query.isPending,
    loadError: query.error === null ? null : errorText(query.error),
    saving: saving.isPending,
    saveBar: buildSaveBar({
      saveError: saving.error === null ? null : errorText(saving.error),
      dirty,
      justSaved,
      recovered: recoveredFromBadBlob,
      pendingNameMigration,
      pendingDestinationMigration,
    }),
    recoveredFromBadBlob,
    pendingNameMigration,
    pendingDestinationMigration,
    dirty,
    load: async () => {
      await query.refetch();
    },
    onSave,
    discard,
    set,
    setMulti,
  };
}
