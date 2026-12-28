import { useEffect, useMemo } from "react";
import { useMultiSelect } from "@cove/runtime/components";

import type { MissingPageView } from "../wire";
import type { MissingView } from "./missingUrlLogic";

export type Ticks = ReturnType<typeof useTicks>;

/**
 * @param nothingToSay whether no run is under way or has something to say. The ticks are dropped
 * once a run that changed every ticked scene is over. Any other run keeps them, because the
 * selection bar states its result
 */
export function useTicks(page: MissingPageView | null, view: MissingView, nothingToSay: boolean) {
  const onPage = useMemo(() => (page?.cards ?? []).map((card) => card.providerSceneId), [page]);
  const items = useMemo(() => onPage.map((id) => ({ id })), [onPage]);

  // A card can leave the list while others are ticked, and those stay ticked.
  const {
    selectedIds: ticked,
    toggle,
    selectIds,
    selectNone,
  } = useMultiSelect(items, { preserveOnItemsChange: true, resetKey: JSON.stringify(view) });
  const selectedIds = useMemo(
    () => new Set(onPage.filter((id) => ticked.has(id))),
    [onPage, ticked],
  );

  useEffect(() => {
    if (nothingToSay) selectNone();
  }, [nothingToSay, selectNone]);

  return {
    selectedIds,
    toggle,
    selectNone,
    selectShown: () => selectIds(onPage),
    invert: () => selectIds(onPage.filter((id) => !selectedIds.has(id))),
  };
}
