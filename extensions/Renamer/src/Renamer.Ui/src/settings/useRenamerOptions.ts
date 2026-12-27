/**
 * The unsaved edit is `draft`, null until the user changes something. `options` is the draft, or
 * else the saved document, so there is no second copy to keep in step.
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

export type SaveBarState =
  | { kind: "unsaved" }
  | { kind: "recovered" }
  | { kind: "blocked"; migration: "name" | "destination" }
  | { kind: "saved" }
  | { kind: "failed"; detail: string };

/** A blocked save is one that the server would refuse. */
export function canSave(state: SaveBarState): boolean {
  return state.kind !== "blocked" && state.kind !== "saved";
}

export interface UseRenamerOptions {
  options: RenamerOptions | null;
  loading: boolean;
  loadError: string | null;
  saving: boolean;
  /** Null when there is nothing to report, and the bar is then not drawn. */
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
 * In the order of what the user did last: the save that failed, an edit not sent, the save that
 * landed, and then a stored document that could not be read. A pending conversion replaces the two
 * states that would offer a Save.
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
    // The generated type marks every member optional, because a request may leave one out. The
    // server always writes all of them. A backend test covers that, and nothing here can check it.
    select: (view): OptionsView => view as OptionsView,
  });

  const [draft, setDraft] = useState<RenamerOptions | null>(null);

  const saving = useMutation({
    ...renamerSaveOptionsMutation(),
    // The save bar reports a failure, so Cove's own message would be a second one.
    meta: { suppressGlobalError: true },
    onSuccess: async (view, { body }) => {
      const queryKey = renamerGetOptionsQueryKey();
      // A read that began before the save would put the older document back.
      await queryClient.cancelQueries({ queryKey });
      queryClient.setQueryData(queryKey, view);
      // The fields stay editable during a save, so a later edit stays.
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

  // The stored settings could not be read, so these are the defaults. A save replaces them.
  const recoveredFromBadBlob = query.data?.unreadable ?? false;
  // The server refuses a save while either is true.
  const pendingNameMigration = query.data?.pendingNameMigration ?? false;
  const pendingDestinationMigration = query.data?.pendingDestinationMigration ?? false;

  const dirty = draft !== null && saved !== null && JSON.stringify(draft) !== JSON.stringify(saved);

  const onSave = () => {
    // The server would refuse too, and the user would read that as a save that failed.
    if (options === null || pendingNameMigration || pendingDestinationMigration) return;
    saving.mutate({ body: options });
  };

  const discard = () => {
    setDraft(null);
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
