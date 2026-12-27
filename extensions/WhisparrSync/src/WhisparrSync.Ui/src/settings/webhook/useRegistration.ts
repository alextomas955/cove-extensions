/** The status is the one Cove last recorded. Reading it asks Whisparr nothing. */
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

  const [typedAddress, setTypedAddress] = useState<string | null>(null);
  // It belongs to the address registered while it was typed.
  const [typedUrl, setTypedUrl] = useState<string | null>(null);
  // Kept across the next request, so the addresses already tried stay listed while another runs.
  const [answer, setAnswer] = useState<CallbackView | null>(null);

  const registering = useMutation({
    ...whisparrSyncRegisterCallbackMutation(),
    meta: OWN_FEEDBACK,
    onSuccess: (answered) => {
      setAnswer(answered);
      if (isStored(answered)) setTypedAddress(null);
      if (answered.registeredAddress !== query.data?.registeredAddress) setTypedUrl(null);
      queryClient.setQueryData(whisparrSyncGetCallbackStatusQueryKey(), answered);
    },
    // The server drops its held setup reading once a registration has answered, whatever it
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
    view: query.data ?? null,
    readFailed: query.isError,
    /** Null until the field is edited. */
    address: typedAddress,
    editAddress: setTypedAddress,
    /** Null until the field is edited. */
    typedUrl,
    editUrl: setTypedUrl,
    discardAddress: () => {
      setTypedAddress(null);
      setAnswer(null);
      // A reset while one runs would let a second one start beside it.
      if (registering.isError) registering.reset();
    },
    press: pressOf(registering),
    /**
     * The status read never carries what Whisparr declined or could not reach, so a later read does
     * not clear this.
     */
    answer,
    /** Null once the field holds another address or the status no longer reads as registered. */
    reached,
    connect: () => {
      registering.mutate({ body: { callbackAddress: null } });
    },
    tryAddress: (address: string) => {
      registering.mutate({ body: { callbackAddress: address } });
    },
  };
}
