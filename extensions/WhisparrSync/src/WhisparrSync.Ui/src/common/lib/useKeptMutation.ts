import { useCallback, useState, useSyncExternalStore } from "react";
import {
  useMutation,
  useQueryClient,
  type MutationKey,
  type UseMutationOptions,
} from "@tanstack/react-query";

import { pressOf, type LastMutation, type Press } from "./press";

/**
 * A change that the page still shows after the user left it and came back while the change ran.
 *
 * The one that ran is followed to its end, also after the cache has dropped it. A change that ended
 * while the user was away does not come back.
 *
 * @param options with a key that names what is changed, because the page finds the change by it
 */
export function useKeptMutation<TAnswer, TSent = void>(
  options: UseMutationOptions<TAnswer, Error, TSent> & { readonly mutationKey: MutationKey },
): {
  readonly press: Press<TSent, TAnswer>;
  /** 0 before a press. */
  readonly submittedAt: number;
  readonly mutate: (sent: TSent) => void;
} {
  const changes = useQueryClient().getMutationCache();
  const [earlier] = useState(() =>
    changes.find<TAnswer, Error, TSent>({ mutationKey: options.mutationKey, status: "pending" }),
  );
  const earlierState = useSyncExternalStore(
    useCallback((onChange) => changes.subscribe(onChange), [changes]),
    () => earlier?.state,
  );
  const mutation = useMutation(options);
  const last = mutation.status === "idle" && earlierState !== undefined ? earlierState : mutation;
  return {
    press: pressOf(last as LastMutation<TSent, TAnswer>),
    submittedAt: last.submittedAt,
    mutate: (sent) => mutation.mutate(sent),
  };
}
