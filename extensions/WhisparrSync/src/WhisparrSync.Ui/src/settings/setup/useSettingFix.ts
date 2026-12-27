/** Sends the change to the one Whisparr setting a failed setup check is about. */
import { useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";

import {
  whisparrSyncChangeSetupSettingMutation,
  whisparrSyncGetSetupCheckOptions,
  whisparrSyncGetSetupCheckQueryKey,
  type SetupCheckState,
  type SetupCheckView,
  type SetupSetting,
} from "../../wire";
import { OWN_FEEDBACK } from "../../common/lib/ownFeedback";
import { pressOf } from "../../common/lib/pressLogic";
import { useRereadSetupOnRefusal } from "../../common/lib/useSetup";
import { retryUnlessRefused } from "../../common/lib/wireErrors";
import { checkStateOf, type FixPress } from "./settingFixLogic";

export interface UseSettingFix {
  /**
   * The last change. At rest once another Whisparr is connected, or once the check it was made for
   * is not as the setup reading after the change found it. A later reading that finds it the same
   * leaves the answer: the setup is read again while Whisparr does not answer, and when the person
   * comes back from Whisparr's own page.
   */
  readonly press: FixPress;
  readonly fix: (setting: SetupSetting) => void;
  /** Drops what came of the last change. */
  readonly forget: () => void;
}

/** @param address the Whisparr the setup reading is about */
export function useSettingFix(address: string): UseSettingFix {
  const queryClient = useQueryClient();
  const rereadSetup = useRereadSetupOnRefusal();
  // The reading the card shows, which useSetup asks for. A read after the change can take its retry
  // from here, so it is the one useSetup sets.
  const { data: setup } = useQuery({
    ...whisparrSyncGetSetupCheckOptions(),
    retry: retryUnlessRefused,
    enabled: false,
  });
  // The check of the last change, as the reading after it found it.
  const [found, setFound] = useState<{
    address: string;
    setting: SetupSetting;
    state: SetupCheckState | undefined;
  } | null>(null);
  // Dropped rather than compared at each render, so a check that changes back does not bring the
  // answer back.
  if (
    found !== null &&
    (found.address !== address || found.state !== checkStateOf(found.setting, setup?.items ?? []))
  ) {
    setFound(null);
  }
  const change = useMutation({
    ...whisparrSyncChangeSetupSettingMutation(),
    meta: OWN_FEEDBACK,
    onError: (error) => {
      void rereadSetup(error);
    },
    // Read again whatever came back, because Whisparr can take a change whose answer is lost. Awaited,
    // so the button stays busy until the card shows what holds now.
    onSettled: async (_data, _error, { body: { setting } }) => {
      const queryKey = whisparrSyncGetSetupCheckQueryKey();
      await queryClient.invalidateQueries({ queryKey });
      const items = queryClient.getQueryData<SetupCheckView>(queryKey)?.items ?? [];
      setFound({ address, setting, state: checkStateOf(setting, items) });
    },
  });
  return {
    press: change.isPending || found !== null ? pressOf(change) : { kind: "atRest" },
    fix: (setting) => {
      if (!change.isPending) change.mutate({ body: { setting } });
    },
    forget: change.reset,
  };
}
