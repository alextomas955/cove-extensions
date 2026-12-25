import type { ImportBannerView, ImportRetryRequest } from "../wire";
import { IMPORT_REASONS, type ImportReason } from "./settingsCopy";

export interface ImportGroup extends ImportReason {
  readonly key: string;
  readonly files: readonly ListedImportFile[];
}

/** A listed file, as Try again names it. */
export interface ListedImportFile extends ImportRetryRequest {
  readonly reason: keyof typeof IMPORT_REASONS;
  readonly canRetry: boolean;
}

/** The listed files under the reason each was refused for. A reason with no file has no group. */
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

/**
 * Whether Cove counted a refused file that the answer does not name. The counts are of refusals
 * rather than of files, so they answer this and no number is drawn from them.
 */
export function hasUnlistedFiles(view: ImportBannerView | null): boolean {
  return (
    view !== null &&
    (view.recordsContained > 0 ||
      view.roots.some((line) => line.countSinceLastSuccess > line.newestPaths.length))
  );
}
