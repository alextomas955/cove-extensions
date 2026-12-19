/** Import banner answers for tests. */
import type { ImportBannerRootLine, ImportBannerView } from "../../wire";

/** A root's line, with `paths` of its newest paths, each one no root folder holds and none retryable. */
export function lineFor(root: string, count: number, paths: number): ImportBannerRootLine {
  return {
    root,
    countSinceLastSuccess: count,
    newestPaths: Array.from({ length: paths }, (_, index) => ({
      path: `${root}/${String(index)}.mp4`,
      cause: "notFoundUnderAnyRoot" as const,
      canRetry: false,
    })),
  };
}

/** An answer that carries these root lines and has contained nothing. */
export function viewOf(...roots: ImportBannerRootLine[]): ImportBannerView {
  return { roots, recordsContained: 0, lastContainedAtUtc: null };
}
