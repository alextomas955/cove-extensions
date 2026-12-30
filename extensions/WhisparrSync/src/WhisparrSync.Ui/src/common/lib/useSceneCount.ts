import { useEffect, useState } from "react";

import { whisparrSyncCountScenes, type SceneCountView, type WhisparrEntityKind } from "../../wire";

export type SceneCount =
  | { readonly kind: "counting" | "notCounted" }
  | {
      readonly kind: "counted";
      readonly scenes: number;
      /** How many of the entities are not in the number. */
      readonly leftOut: number;
      readonly source: SceneCountView["source"];
    };

/**
 * Counted once, for the entities it is first given. A question over a selection has no query client,
 * so this holds the answer itself.
 */
export function useSceneCount(kind: WhisparrEntityKind, entityIds: readonly number[]): SceneCount {
  const [asked] = useState({ kind, entityIds });
  const [count, setCount] = useState<SceneCount>({ kind: "counting" });

  useEffect(() => {
    const left = new AbortController();
    const settle = (answer: SceneCount) => {
      if (!left.signal.aborted) setCount(answer);
    };
    whisparrSyncCountScenes({
      path: { kind: asked.kind },
      body: { entityIds: [...asked.entityIds] },
      signal: left.signal,
      throwOnError: true,
    }).then(
      ({ data: { scenes, notCounted, source } }) =>
        settle(
          scenes === null
            ? { kind: "notCounted" }
            : { kind: "counted", scenes, leftOut: notCounted, source },
        ),
      () => settle({ kind: "notCounted" }),
    );
    return () => left.abort();
  }, [asked]);

  return count;
}
