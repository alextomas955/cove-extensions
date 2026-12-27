import { useQuery } from "@tanstack/react-query";

import { whisparrSyncGetAccessOptions } from "../../wire";
import { retryUnlessRefused } from "./wireErrors";

export interface Access {
  /** False once Cove has answered that the account lacks the permission a change to Whisparr needs. */
  readonly canChange: boolean;
  /**
   * Whether Cove shows the account its settings pages. Cove sends any other account to its own
   * account page, so a sentence names a Cove settings place without a link for it.
   */
  readonly canOpenSettings: boolean;
}

/**
 * What the account may do.
 *
 * @param enabled false while the caller has nothing to state, so it sends no read
 */
export function useAccess(enabled = true): Access {
  const { data } = useQuery({
    ...whisparrSyncGetAccessOptions(),
    retry: retryUnlessRefused,
    enabled,
  });
  return {
    canChange: data?.canChangeWhisparr !== false,
    canOpenSettings: data?.canOpenSettings === true,
  };
}
