import { useQuery } from "@tanstack/react-query";

import { whisparrSyncGetAccessOptions, type AccessView } from "../../wire";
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
   * Whether the account may change a video in Cove. False until Cove has answered.
   */
  readonly canEditVideos: boolean;
  /**
   * Cove sends an account without its settings pages to the account's own page, so a sentence names
   * a Cove settings place without a link for it.
   */
  readonly canOpenSettings: boolean;
  /** Whether the account can resume the downloads. False until Cove has answered. */
  readonly canResume: boolean;
}

/** The button is on the settings page, and Cove asks for another permission when it is pressed. */
export function canResumeDownloads({ canOpenSettings, canConfigure }: AccessView): boolean {
  return canOpenSettings && canConfigure;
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
    canEditVideos: data?.canEditVideos === true,
    canOpenSettings: data?.canOpenSettings === true,
    canResume: data !== undefined && canResumeDownloads(data),
  };
}
