/**
 * The server answers this, because a failed lookup here reads the same for a deleted entity, one
 * the user may not read, and a lost request. A failed read reports no rule as orphaned.
 */
import { useQuery } from "@tanstack/react-query";

import { renamerGetOrphanedRulesOptions } from "../wire";

interface OrphanedRules {
  studios: ReadonlySet<number>;
  tags: ReadonlySet<number>;
}

const NONE: OrphanedRules = { studios: new Set(), tags: new Set() };

export function useOrphanedRules(): OrphanedRules {
  // Built in `select`, so that the sets stay the same objects until the response changes.
  const query = useQuery({
    ...renamerGetOrphanedRulesOptions(),
    select: (view): OrphanedRules => ({
      studios: new Set(view.studios),
      tags: new Set(view.tags),
    }),
  });

  return query.data ?? NONE;
}
