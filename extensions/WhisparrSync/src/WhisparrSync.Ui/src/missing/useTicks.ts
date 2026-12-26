/** Which scenes of the page are ticked. */
import { useEffect, useMemo } from "react";
import { useMultiSelect } from "@cove/runtime/components";

import type { MissingPageView } from "../wire";

export type Ticks = ReturnType<typeof useTicks>;

/**
 * @param nothingToSay whether no run is under way or has something to say. The ticks are dropped
 *   once a run that changed every ticked scene is over and not when it starts, because the cards it
 *   covers show that it works through them. A search, a run that left a scene unchanged and one
 *   whose end is not known keep the ticks, because the selection bar states their result
 */
export function useTicks(page: MissingPageView | null, nothingToSay: boolean) {
  const onPage = useMemo(() => (page?.cards ?? []).map((card) => card.providerSceneId), [page]);
  const items = useMemo(() => onPage.map((id) => ({ id })), [onPage]);

  // At the hook's preserve-on-items-change default of false, so the selection clears when the
  // page under it changes and a tick always means a scene on screen.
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
