import { useQuery } from "@tanstack/react-query";

import { whisparrSyncGetAccessOptions } from "../../wire";
import { retryUnlessRefused } from "./wireErrors";

export interface Access {
  /**
   * Whether the account has the permission that the controls on Cove's ordinary pages need. True
   * until Cove has answered.
   */
  readonly canChange: boolean;
  /**
   * Whether the account has the permission that a change on the settings page needs. True until
   * Cove has answered.
   */
  readonly canConfigure: boolean;
  /**
   * Cove sends an account without its settings pages to the account's own page, so a sentence names
   * a Cove settings place without a link for it.
   */
  readonly canOpenSettings: boolean;
}

/** @param enabled false while the caller has nothing to state, so it sends no read */
export function useAccess(enabled = true): Access {
  const { data } = useQuery({
    ...whisparrSyncGetAccessOptions(),
    retry: retryUnlessRefused,
    enabled,
  });
  return {
    canChange: data?.canChangeWhisparr !== false,
    canConfigure: data?.canConfigure !== false,
    canOpenSettings: data?.canOpenSettings === true,
  };
}
