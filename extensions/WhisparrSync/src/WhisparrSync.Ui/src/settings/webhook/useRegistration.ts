/**
 * The import webhook's data layer: the only place that reads the callback status or registers the
 * callback.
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
} from "../../wire";
import { OWN_FEEDBACK } from "../../common/lib/ownFeedback";
import { pressOf } from "../../common/lib/pressLogic";

export type UseRegistration = ReturnType<typeof useRegistration>;

function isStored(answered: CallbackView): boolean {
  return answered.refusal === null && answered.unreached.length === 0;
}

export function useRegistration() {
  const queryClient = useQueryClient();
  const query = useQuery(whisparrSyncGetCallbackStatusOptions());

  // Null until the field is edited. Once it is, a later answer must not type over it.
  const [typedAddress, setTypedAddress] = useState<string | null>(null);
  // The same for the URL to add by hand. It is about the address registered while it was typed.
  const [typedUrl, setTypedUrl] = useState<string | null>(null);
  // Kept across the next request, so the addresses already tried stay listed while another runs.
  const [answer, setAnswer] = useState<CallbackView | null>(null);

  const registering = useMutation({
    ...whisparrSyncRegisterCallbackMutation(),
    meta: OWN_FEEDBACK,
    onSuccess: (answered) => {
      setAnswer(answered);
      // A registration that took is stored, so the answer's address is authoritative again.
      // One that did not is not stored, and what was typed stays to be corrected.
      if (isStored(answered)) setTypedAddress(null);
      if (answered.registeredAddress !== query.data?.registeredAddress) setTypedUrl(null);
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

  return {
    /** Null while the read is in flight, and after one that failed. */
    view: query.data ?? null,
    readFailed: query.isError,
    /** The address typed to try, or null until the field is edited. */
    address: typedAddress,
    editAddress: setTypedAddress,
    /** The webhook URL typed over the one to add by hand, or null until it is edited. */
    typedUrl,
    editUrl: setTypedUrl,
    /** Puts back the address Cove holds, and drops the answer to the last registration. */
    discardAddress: () => {
      setTypedAddress(null);
      setAnswer(null);
      // A reset while one runs would let a second one start beside it.
      if (registering.isError) registering.reset();
    },
    /** The last registration asked for. */
    press: pressOf(registering),
    /**
     * The last answer to a registration, or null. The status read never carries what Whisparr
     * declined or could not reach, so a later read does not clear it.
     */
    answer,
    /**
     * The address the last registration was stored at, or null once the field holds another one or
     * the status no longer reads as registered.
     */
    reached,
    /** Has Whisparr try the addresses Cove finds for itself. */
    connect: () => {
      registering.mutate({ body: { callbackAddress: null } });
    },
    /** Has Whisparr try `address` alone. */
    tryAddress: (address: string) => {
      registering.mutate({ body: { callbackAddress: address } });
    },
  };
}
