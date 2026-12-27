import { useQuery } from "@tanstack/react-query";

import { whisparrSyncGetQualityProfilesOptions, type WhisparrSyncSettingsView } from "../wire";
import { isAddressEdit } from "./addressLogic";
import { profileFor, qualityProfileField, type QualityProfileField } from "./qualityProfileLogic";
import type { UseSettingsDraft } from "./useSettingsDraft";

export interface UseQualityProfile {
  readonly field: QualityProfileField;
  readonly choose: (value: string) => void;
}

export function useQualityProfile(
  settings: WhisparrSyncSettingsView,
  { draft, edit }: UseSettingsDraft,
  checkAgainOffered: boolean,
): UseQualityProfile {
  const query = useQuery(whisparrSyncGetQualityProfilesOptions());
  // After a failed read the earlier profiles are dropped, because Whisparr may no longer have them.
  const view = query.isError ? null : (query.data ?? null);

  const addressEdited = isAddressEdit(settings.connection.address, draft.address);
  // A save of a new address stores no profile, so an edit of it is not shown beside one.
  const { qualityProfile } = addressEdited ? settings : draft;

  return {
    field: qualityProfileField(qualityProfile, {
      view,
      reading: query.isPending,
      addressEdited,
      checkAgainOffered,
    }),
    choose: (value) => {
      edit({
        qualityProfile: profileFor(value, settings.qualityProfile, view),
        qualityProfileAddress: view?.address ?? null,
      });
    },
  };
}
