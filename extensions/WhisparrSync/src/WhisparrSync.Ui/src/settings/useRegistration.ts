/**
 * The import webhook's data layer: the only place that reads the callback status, registers the
 * callback, or puts the URL on the clipboard.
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
  type UnreachedAddress,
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
  /** The address typed to try, or null until the field is edited. */
  readonly address: string | null;
  readonly editAddress: (next: string) => void;
  /** Puts back the address Cove holds, and drops the answer to the last registration. */
  readonly discardAddress: () => void;
  /** The webhook URL to add by hand, as edited. It carries no secret. */
  readonly url: string;
  readonly editUrl: (next: string) => void;
  readonly registering: boolean;
  /** Whisparr is trying the addresses Cove found, rather than one typed in. */
  readonly connecting: boolean;
  readonly registerFailed: boolean;
  /**
   * What Whisparr said when it declined the last registration, or null. Held from the last answer
   * rather than by the status read, which never carries one, so a later read cannot clear it.
   */
  readonly refusal: string | null;
  /** The addresses the last registration tried and Whisparr could not reach, held the same way. */
  readonly unreached: readonly UnreachedAddress[];
  /**
   * The address the last registration was stored at, or null once the field holds another one or the
   * status no longer reads as registered.
   */
  readonly reached: string | null;
  /** Has Whisparr try the addresses Cove finds for itself. */
  readonly connect: () => void;
  /** Has Whisparr try `address` alone. */
  readonly tryAddress: (address: string) => void;
  readonly copy: () => void;
  /** Puts the callback secret on the clipboard, for the header of a webhook added by hand. */
  readonly copySecret: () => void;
  readonly copyResult: CopyResult;
}

function isStored(answered: CallbackView): boolean {
  return answered.refusal === null && answered.unreached.length === 0;
}

export function useRegistration(): UseRegistration {
  const queryClient = useQueryClient();
  const query = useQuery(whisparrSyncGetCallbackStatusOptions());

  // Null until a field is edited. Once it is, a later answer must not type over it.
  const [typedAddress, setTypedAddress] = useState<string | null>(null);
  const [typedUrl, setTypedUrl] = useState<string | null>(null);
  // Kept across the next request, so the addresses already tried stay listed while another runs.
  const [answer, setAnswer] = useState<CallbackView | null>(null);
  const [copyResult, setCopyResult] = useState<CopyResult>({ status: "idle" });
  const url = typedUrl ?? query.data?.registeredAddress ?? "";

  const registering = useMutation({
    ...whisparrSyncRegisterCallbackMutation(),
    meta: OWN_FEEDBACK,
    onSuccess: (answered) => {
      setAnswer(answered);
      // A registration that took is stored, so the answer's addresses are authoritative again.
      // One that did not is not stored, and what was typed stays to be corrected.
      if (isStored(answered)) {
        setTypedAddress(null);
        setTypedUrl(null);
      }
      queryClient.setQueryData(whisparrSyncGetCallbackStatusQueryKey(), answered);
    },
    // The server drops its held setup reading once the registration has answered, whatever it
    // answered.
    onSettled: () => {
      void queryClient.invalidateQueries({ queryKey: whisparrSyncGetSetupCheckQueryKey() });
    },
  });

  const reached =
    registering.isSuccess &&
    isStored(registering.data) &&
    typedAddress === null &&
    query.data?.status === "registered"
      ? query.data.coveAddress
      : null;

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

  return {
    view: query.data ?? null,
    readFailed: query.isError,
    address: typedAddress,
    editAddress: setTypedAddress,
    discardAddress: () => {
      setTypedAddress(null);
      setAnswer(null);
      // A reset while one runs would let a second one start beside it.
      if (registering.isError) registering.reset();
    },
    url,
    // An outcome reported against a URL that has since changed would describe another value.
    editUrl: (next) => {
      setTypedUrl(next);
      setCopyResult({ status: "idle" });
    },
    registering: registering.isPending,
    connecting: registering.isPending && registering.variables.body.callbackAddress === null,
    registerFailed: registering.isError,
    refusal: answer?.refusal ?? null,
    unreached: answer?.unreached ?? [],
    reached,
    connect: () => {
      registering.mutate({ body: { callbackAddress: null } });
    },
    tryAddress: (address) => {
      registering.mutate({ body: { callbackAddress: address } });
    },
    copy: () => {
      writeToClipboard(url, "url");
    },
    copySecret: () => {
      if (query.data !== undefined) writeToClipboard(query.data.secret, "secret");
    },
    copyResult,
  };
}
