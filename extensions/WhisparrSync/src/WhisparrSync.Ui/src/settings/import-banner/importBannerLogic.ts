import type { ImportBannerView, ImportRetryRequest, ImportRetryResult } from "../../wire";
import type { Press } from "../../common/lib/pressLogic";
import type { Outcome } from "../../common/ui/OutcomeLine";
import { hasFailed, requestFailure } from "../changeFailureLogic";
import {
  IMPORT_REASONS,
  IMPORT_TRIED_AGAIN_HELD,
  IMPORT_TRIED_AGAIN_REFUSED,
  importedFile,
  importNoLongerListed,
  type ImportReason,
} from "./importCopy";

export interface ImportGroup extends ImportReason {
  readonly key: string;
  readonly files: readonly ListedImportFile[];
}

export interface ListedImportFile extends ImportRetryRequest {
  readonly reason: keyof typeof IMPORT_REASONS;
  readonly canRetry: boolean;
}

export function importGroups(view: ImportBannerView | null): readonly ImportGroup[] {
  const files = (view?.roots ?? []).flatMap(({ root, newestPaths }) =>
    newestPaths.map(({ path, cause, canRetry, hasSceneId }): ListedImportFile => {
      // Only a file that can be tried again has the delivery that says whether Whisparr sent an ID.
      const reason = cause === "heldWithoutScene" && canRetry && !hasSceneId ? "noSceneId" : cause;
      return { root, path, reason, canRetry: canRetry && reason !== "noSceneId" };
    }),
  );
  return Object.entries(IMPORT_REASONS)
    .map(([key, reason]) => ({
      key,
      ...reason,
      files: files.filter((file) => file.reason === key),
    }))
    .filter((group) => group.files.length > 0);
}

/** The counts are of refusals rather than of files, so no number is drawn from them. */
export function hasUnlistedFiles(view: ImportBannerView | null): boolean {
  return (
    view !== null &&
    (view.recordsContained > 0 ||
      view.roots.some((line) => line.countSinceLastSuccess > line.newestPaths.length))
  );
}

interface RetryOutcome extends Outcome {
  /** Null where the card says it, because the file has no row. */
  readonly path: string | null;
}

/**
 * @param shown the list on screen
 * @returns null also where the file's own row says it all
 */
export function retryOutcome(
  press: Press<{ readonly body: ImportRetryRequest }, ImportRetryResult>,
  shown: ImportBannerView | null,
): RetryOutcome | null {
  if (hasFailed(press)) {
    return { path: press.sent.body.path, mark: "problem", sentence: requestFailure(press) };
  }
  if (press.kind !== "answered") return null;
  const { path } = press.sent.body;
  switch (press.answer.outcome) {
    case "inLibrary":
      return { path: null, mark: "done", sentence: importedFile(path) };
    case "refused":
      return { path, mark: "problem", sentence: IMPORT_TRIED_AGAIN_REFUSED };
    case "held":
      return { path, mark: "problem", sentence: IMPORT_TRIED_AGAIN_HELD };
    case "notRetryable": {
      // A file still listed says in its own row why it cannot be tried again. The list on screen is
      // asked too, because the file can be listed again after the answer.
      const listed = [press.answer.banner, shown].some((banner) =>
        banner?.roots.some(({ newestPaths }) => newestPaths.some((file) => file.path === path)),
      );
      return listed ? null : { path: null, mark: "problem", sentence: importNoLongerListed(path) };
    }
  }
}
