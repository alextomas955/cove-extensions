/** The import banner's data layer: the only place that reads the refusals outstanding. */
import { useCallback, useEffect, useRef, useState, useSyncExternalStore } from "react";
import { ApiError } from "@cove-extensions/ui-shared/extensionRequest";

import { whisparrSyncGetImportBanner } from "../wire";
import {
  createImportBannerStore,
  type ImportBannerState,
  type ImportBannerStore,
} from "./importBannerStore";

function messageFor(err: unknown): string {
  return err instanceof ApiError ? `${String(err.status)} ${err.body}` : String(err);
}

export function useImportBanner(): ImportBannerState {
  // A lazy useState initializer rather than useMemo, because React may discard a memo.
  const [store] = useState<ImportBannerStore>(() => createImportBannerStore());
  const state = useSyncExternalStore(store.subscribe, store.getSnapshot);

  const read = useCallback(() => {
    store.beginRead();
    whisparrSyncGetImportBanner({ throwOnError: true })
      .then(({ data: view }) => {
        store.loaded(view);
      })
      .catch((err: unknown) => {
        store.readFailed(messageFor(err));
      });
  }, [store]);

  const primed = useRef(false);
  useEffect(() => {
    if (primed.current) return;
    primed.current = true;
    read();
  }, [read]);

  return state;
}
