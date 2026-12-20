/**
 * The import webhook's data layer: the only place that reads the callback status, registers the
 * callback, or puts the address on the clipboard.
 *
 * The status is the one Cove last recorded, by a registration or a setup check.
 * Reading it asks Whisparr nothing.
 */
import { useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";

import {
  whisparrSyncGetCallbackStatusOptions,
  whisparrSyncGetCallbackStatusQueryKey,
  whisparrSyncGetSetupCheckQueryKey,
  whisparrSyncRegisterCallbackMutation,
  type CallbackView,
} from "../wire";
import { OWN_FEEDBACK } from "../common/lib/ownFeedback";

/** What was put on the clipboard: the webhook URL, or the webhook secret for the header. */
export type CopyTarget = "url" | "secret";

export type CopyResult =
  | { readonly status: "idle" }
  | { readonly status: "copied"; readonly target: CopyTarget }
  | { readonly status: "failed"; readonly target: CopyTarget };

export interface UseRegistration {
  /** Null while the read is in flight, and after one that failed. */
  readonly view: CallbackView | null;
  readonly readFailed: boolean;
  /** The address the field shows, as edited. It carries no secret. */
  readonly address: string;
  readonly editAddress: (next: string) => void;
  readonly registering: boolean;
  readonly registerFailed: boolean;
  /**
   * What Whisparr said when it declined the last registration, or null. Held by the press rather
   * than by the status read, which never carries one, so a later read cannot clear it.
   */
  readonly refusal: string | null;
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
      // An edit Whisparr took is stored, so the answer's address is authoritative again. One it
      // refused is not stored, and stays in the field to be corrected.
      if (answer.refusal === null) setTyped(null);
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

  const writeToClipboard = (text: string, target: CopyTarget) => {
    // The DOM types declare the clipboard as always present, but a Cove reached over plain http is
    // not a secure context, and there the browser does not expose the property at all.
    if (!("clipboard" in navigator)) {
      setCopyResult({ status: "failed", target });
      return;
    }
    navigator.clipboard
      .writeText(text)
      .then(() => {
        setCopyResult({ status: "copied", target });
      })
      .catch(() => {
        setCopyResult({ status: "failed", target });
      });
  };

  const copy = () => {
    writeToClipboard(address, "url");
  };

  const copySecret = () => {
    if (query.data !== undefined) writeToClipboard(query.data.secret, "secret");
  };

  // An outcome reported against an address that has since changed would describe another value.
  const editAddress = (next: string) => {
    setTyped(next);
    setCopyResult({ status: "idle" });
    registering.reset();
  };

  return {
    view: query.data ?? null,
    readFailed: query.isError,
    address,
    editAddress,
    registering: registering.isPending,
    registerFailed: registering.isError,
    refusal: registering.data?.refusal ?? null,
    register,
    copy,
    copySecret,
    copyResult,
  };
}
