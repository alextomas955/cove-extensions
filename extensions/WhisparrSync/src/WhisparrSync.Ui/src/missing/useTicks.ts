import { useEffect, useMemo } from "react";
import { useMultiSelect } from "@cove/runtime/components";

import type { MissingPageView } from "../wire";

export type Ticks = ReturnType<typeof useTicks>;

/**
 * @param nothingToSay whether no run is under way or has something to say. The ticks are dropped
 * once a run that changed every ticked scene is over. Any other run keeps them, because the
 * selection bar states its result
 */
export function useTicks(page: MissingPageView | null, nothingToSay: boolean) {
  const onPage = useMemo(() => (page?.cards ?? []).map((card) => card.providerSceneId), [page]);
  const items = useMemo(() => onPage.map((id) => ({ id })), [onPage]);

  // The hook's preserve-on-items-change stays false, so a tick always means a scene on screen.
  const { selectedIds, toggle, selectIds, selectNone } = useMultiSelect(items);

  useEffect(() => {
    if (nothingToSay) selectNone();
  }, [nothingToSay, selectNone]);

  return {
    selectedIds,
    toggle,
    selectNone,
    selectShown: () => {
      selectIds(onPage);
    },
    invert: () => {
      selectIds(onPage.filter((id) => !selectedIds.has(id)));
    },
  };
}
