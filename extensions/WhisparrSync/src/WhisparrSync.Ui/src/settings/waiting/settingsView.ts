/** A list that opens in place of the settings, under an address of its own. */
import { useSyncExternalStore } from "react";
import { navigateToUrl } from "@cove/runtime/components";

import { followAddress } from "../../common/lib/followAddress";
import { SETTINGS_HREF } from "../../common/ui/copy";

const viewInAddress = () => new URLSearchParams(window.location.search).get("view");

/** Null shows the settings. */
export function useSettingsView(): string | null {
  return useSyncExternalStore(followAddress, viewInAddress);
}

export function closeSettingsView(): void {
  void navigateToUrl(SETTINGS_HREF);
}
