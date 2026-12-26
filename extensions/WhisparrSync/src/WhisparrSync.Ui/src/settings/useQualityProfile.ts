/**
 * The quality profile an add names in Whisparr, as the select of the settings card takes it.
 * Whisparr's profiles are read here, and a choice goes into the page's one settings draft.
 */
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
  // The profiles of the last read that answered are not kept past one that failed: a profile
  // Whisparr may no longer have is not offered.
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
