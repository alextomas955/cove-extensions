/**
 * What an add names in Whisparr, as the two selects of the settings card take it. Whisparr's lists
 * are read here, and a choice goes into the page's one settings draft.
 */
import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { formatFileSize } from "@cove/runtime/components";

import { whisparrSyncGetAddChoicesOptions, type WhisparrSyncSettingsView } from "../wire";
import {
  offersRootFolders,
  profileFor,
  qualityProfileField,
  rootFolderField,
  rootFolderFor,
  type AddChoiceField,
  type AddChoicesState,
} from "./addChoicesLogic";
import { isAddressEdit } from "./connectLogic";
import type { UseSettingsDraft } from "./useSettingsDraft";

export interface AddChoiceControl {
  readonly field: AddChoiceField;
  readonly choose: (value: string) => void;
}

export interface UseAddChoices {
  readonly qualityProfile: AddChoiceControl;
  /** Null while Whisparr has one root folder, which leaves nothing to choose. */
  readonly rootFolder: AddChoiceControl | null;
}

export function useAddChoices(
  settings: WhisparrSyncSettingsView,
  { draft, editQualityProfile, editRootFolder }: UseSettingsDraft,
  checkAgainOffered: boolean,
): UseAddChoices {
  const query = useQuery(whisparrSyncGetAddChoicesOptions());
  // The lists of the last read that answered are not kept past one that failed: a choice Whisparr
  // may no longer have is not offered.
  const view = query.isError ? null : (query.data ?? null);
  const address = view?.address ?? null;

  const addressEdited = isAddressEdit(settings.connection.address, draft.address);
  // A save of a new address stores neither choice, so an edit of one is not shown beside it.
  const { qualityProfile, rootFolder } = addressEdited ? settings : draft;
  const state: AddChoicesState = {
    view,
    reading: query.isPending,
    addressEdited,
    checkAgainOffered,
  };

  // Drawn from the first frame where a setup check already found a second one, and never taken off
  // a page that is open.
  const offered = settings.severalRootFolders || offersRootFolders(settings.rootFolder, view);
  const [rootFolderShown, setRootFolderShown] = useState(offered);
  if (offered && !rootFolderShown) setRootFolderShown(true);

  return {
    qualityProfile: {
      field: qualityProfileField(qualityProfile, state),
      choose: (value) => {
        editQualityProfile(profileFor(value, settings.qualityProfile, view), address);
      },
    },
    rootFolder: rootFolderShown
      ? {
          field: rootFolderField(rootFolder, qualityProfile, state, formatFileSize),
          choose: (value) => {
            editRootFolder(rootFolderFor(value, settings.rootFolder, view), address);
          },
        }
      : null,
  };
}
