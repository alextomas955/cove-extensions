/**
 * The import webhook's data layer: the only place that reads the callback status, registers the
 * callback, or puts the address on the clipboard.
 *
 * The status comes from what the last registration attempt recorded, not from asking Whisparr, so
 * opening the page cannot turn an outbound failure into an apparent absence.
 */
import { useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { ApiError } from "@cove-extensions/ui-shared/extensionRequest";

import {
  whisparrSyncGetCallbackStatusOptions,
  whisparrSyncGetCallbackStatusQueryKey,
  whisparrSyncRegisterCallbackMutation,
  type CallbackView,
} from "../wire";
import { OWN_FEEDBACK } from "../common/lib/ownFeedback";

export type CopyResult =
  { readonly status: "idle" } | { readonly status: "copied" } | { readonly status: "failed" };

export interface UseRegistration {
  /** Null while the read is in flight, and after one that failed. */
  readonly view: CallbackView | null;
  readonly readFailed: boolean;
  /** The address the field shows: the form carrying the secret, as edited. */
  readonly address: string;
  readonly editAddress: (next: string) => void;
  readonly registering: boolean;
  readonly registerError: string | null;
  readonly register: () => void;
  readonly copy: () => void;
  readonly copyResult: CopyResult;
}

function messageFor(err: unknown): string {
  return err instanceof ApiError ? `${String(err.status)} ${err.body}` : String(err);
}

export function useRegistration(): UseRegistration {
  const queryClient = useQueryClient();
  const query = useQuery(whisparrSyncGetCallbackStatusOptions());
  // Null until the field is edited. Once it is, a later answer must not type over it.
  const [typed, setTyped] = useState<string | null>(null);
  const [copyResult, setCopyResult] = useState<CopyResult>({ status: "idle" });
  const address = typed ?? query.data?.copyableAddress ?? "";

  const registering = useMutation({
    ...whisparrSyncRegisterCallbackMutation(),
    meta: OWN_FEEDBACK,
    onSuccess: (answer) => {
      // The edit is stored, so the answer's address is authoritative again.
      setTyped(null);
      queryClient.setQueryData(whisparrSyncGetCallbackStatusQueryKey(), answer);
    },
  });

  const register = () => {
    registering.mutate({ body: { callbackAddress: address } });
  };

  const copy = () => {
    // The DOM types declare the clipboard as always present, but a Cove reached over plain http is
    // not a secure context and has none, so the property access itself can throw. Only that access
    // sits in the try; the write states its own rejection path.
    let clipboard;
    try {
      clipboard = navigator.clipboard;
    } catch {
      setCopyResult({ status: "failed" });
      return;
    }
    clipboard
      .writeText(address)
      .then(() => {
        setCopyResult({ status: "copied" });
      })
      .catch(() => {
        setCopyResult({ status: "failed" });
      });
  };

  return {
    view: query.data ?? null,
    readFailed: query.isError,
    address,
    editAddress: setTyped,
    registering: registering.isPending,
    registerError: registering.error === null ? null : messageFor(registering.error),
    register,
    copy,
    copyResult,
  };
}
