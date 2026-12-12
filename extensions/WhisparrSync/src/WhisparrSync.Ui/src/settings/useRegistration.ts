/**
 * The import webhook's data layer: the only place that reads the callback status, registers the
 * callback, or puts the address on the clipboard.
 *
 * The status is the one Cove last recorded, by a registration or a setup check.
 * Reading it asks Whisparr nothing.
 */
import { useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { errorText } from "@cove-extensions/ui-shared/extensionRequest";

import {
  whisparrSyncGetCallbackStatusOptions,
  whisparrSyncGetCallbackStatusQueryKey,
  whisparrSyncGetSetupCheckQueryKey,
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
  /** The address the field shows, as edited. It carries no secret. */
  readonly address: string;
  readonly editAddress: (next: string) => void;
  readonly registering: boolean;
  readonly registerError: string | null;
  readonly register: () => void;
  readonly copy: () => void;
  /** Puts the callback secret on the clipboard, for the header of a webhook added by hand. */
  readonly copySecret: () => void;
  readonly copyResult: CopyResult;
}

export function useRegistration(): UseRegistration {
  const queryClient = useQueryClient();
  const query = useQuery(whisparrSyncGetCallbackStatusOptions());

  // Null until the field is edited. Once it is, a later answer must not type over it.
  const [typed, setTyped] = useState<string | null>(null);
  const [copyResult, setCopyResult] = useState<CopyResult>({ status: "idle" });
  const address = typed ?? query.data?.registeredAddress ?? "";

  const registering = useMutation({
    ...whisparrSyncRegisterCallbackMutation(),
    meta: OWN_FEEDBACK,
    onSuccess: (answer) => {
      // The edit is stored, so the answer's address is authoritative again.
      setTyped(null);
      queryClient.setQueryData(whisparrSyncGetCallbackStatusQueryKey(), answer);
    },
    // The server drops its held setup reading once the registration has answered, whatever it
    // answered.
    onSettled: () => {
      void queryClient.invalidateQueries({ queryKey: whisparrSyncGetSetupCheckQueryKey() });
    },
  });

  const register = () => {
    registering.mutate({ body: { callbackAddress: address } });
  };

  const writeToClipboard = (text: string) => {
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
      .writeText(text)
      .then(() => {
        setCopyResult({ status: "copied" });
      })
      .catch(() => {
        setCopyResult({ status: "failed" });
      });
  };

  const copy = () => {
    writeToClipboard(address);
  };

  const copySecret = () => {
    if (query.data !== undefined) writeToClipboard(query.data.secret);
  };

  return {
    view: query.data ?? null,
    readFailed: query.isError,
    address,
    editAddress: setTyped,
    registering: registering.isPending,
    registerError: registering.error === null ? null : errorText(registering.error),
    register,
    copy,
    copySecret,
    copyResult,
  };
}
