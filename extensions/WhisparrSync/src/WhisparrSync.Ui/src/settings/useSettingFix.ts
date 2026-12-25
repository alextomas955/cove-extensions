/** Sends the change to the one Whisparr setting a failed setup check is about. */
import { useState } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";

import {
  whisparrSyncChangeSetupSettingMutation,
  whisparrSyncGetSetupCheckQueryKey,
  type SetupCheckView,
  type SetupSetting,
} from "../wire";
import { OWN_FEEDBACK } from "../common/lib/ownFeedback";
import { useRereadSetupOnRefusal } from "../common/lib/useSetupReadiness";
import type { FixAnswer } from "./settingFixLogic";

export interface UseSettingFix {
  /** The setting whose change is still on its way, or null. */
  readonly fixing: SetupSetting | null;
  /**
   * What came of the last change. Null once a later setup reading replaced the one after it, except
   * for a refusal: its steps are read while going to Whisparr and back, which reads the setup again.
   */
  readonly answered: FixAnswer | null;
  readonly fix: (setting: SetupSetting) => void;
  /** Drops what came of the last change. */
  readonly forget: () => void;
}

/**
 * @param checkedAt when the setup reading on screen was taken
 * @param address the Whisparr it is about
 */
export function useSettingFix(checkedAt: string | undefined, address: string): UseSettingFix {
  const queryClient = useQueryClient();
  const rereadSetup = useRereadSetupOnRefusal();
  const [after, setAfter] = useState<{ checkedAt: string | undefined; address: string }>();
  const { mutate, isPending, variables, data, error, reset } = useMutation({
    ...whisparrSyncChangeSetupSettingMutation(),
    meta: OWN_FEEDBACK,
    onError: rereadSetup,
    // Read again whatever came back, because Whisparr can take a change whose answer is lost. Awaited,
    // so the button stays busy until the card shows what holds now.
    onSettled: async () => {
      const queryKey = whisparrSyncGetSetupCheckQueryKey();
      await queryClient.invalidateQueries({ queryKey });
      setAfter({
        checkedAt: queryClient.getQueryData<SetupCheckView>(queryKey)?.checkedAtUtc,
        address,
      });
    },
  });
  const outcome = data?.outcome ?? null;
  const stands =
    after?.address === address && (after.checkedAt === checkedAt || outcome === "refused");
  return {
    fixing: isPending ? variables.body.setting : null,
    answered:
      isPending || variables === undefined || !stands
        ? null
        : { setting: variables.body.setting, outcome, error },
    fix: (setting) => {
      if (!isPending) mutate({ body: { setting } });
    },
    forget: reset,
  };
}
