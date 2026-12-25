import type { ImportBannerRootLine, ImportBannerView, ImportRefusalCause } from "../wire";
import {
  IMPORT_CAUSE_AMBIGUOUS,
  IMPORT_CAUSE_AMBIGUOUS_IDENTITY,
  IMPORT_CAUSE_HELD_BY_ANOTHER_VIDEO,
  IMPORT_CAUSE_HELD_WITHOUT_SCENE,
  IMPORT_CAUSE_IMPORT_UNAVAILABLE,
  IMPORT_CAUSE_NO_LIBRARY_FOLDERS,
  IMPORT_CAUSE_NO_ROOT_FOLDERS,
  IMPORT_CAUSE_NOT_FOUND,
  IMPORT_CAUSE_NOT_PLACED,
  IMPORT_CAUSE_OUTSIDE_ROOT_FOLDERS,
  IMPORT_CAUSE_UNREADABLE,
  IMPORT_REFUSALS_WITH_NO_ROOT_HEADING,
  importRefusalsUnderRootHeading,
  importsPassedOverSentence,
} from "./settingsCopy";
import { describeInstant } from "./relativeTimeLogic";

/**
 * The key a refusal is counted under when no Whisparr root folder is at fault for it.
 *
 * Transcribed by hand from the server's own constant. No real root normalises to it.
 */
export const NO_REPORTED_ROOT = "";

// Total by type, so a cause added to the wire enum fails the build instead of compiling silently.
export const CAUSE_SENTENCES: Record<ImportRefusalCause, string> = {
  notFoundUnderAnyRoot: IMPORT_CAUSE_NOT_FOUND,
  ambiguousCandidates: IMPORT_CAUSE_AMBIGUOUS,
  unreadable: IMPORT_CAUSE_UNREADABLE,
  notPlacedInLibrary: IMPORT_CAUSE_NOT_PLACED,
  outsideWhisparrRootFolders: IMPORT_CAUSE_OUTSIDE_ROOT_FOLDERS,
  noWhisparrRootFolders: IMPORT_CAUSE_NO_ROOT_FOLDERS,
  noLibraryFolders: IMPORT_CAUSE_NO_LIBRARY_FOLDERS,
  importUnavailable: IMPORT_CAUSE_IMPORT_UNAVAILABLE,
  ambiguousIdentity: IMPORT_CAUSE_AMBIGUOUS_IDENTITY,
  heldWithoutScene: IMPORT_CAUSE_HELD_WITHOUT_SCENE,
  heldByAnotherVideo: IMPORT_CAUSE_HELD_BY_ANOTHER_VIDEO,
};

/** The lines to render: named roots sorted by root, then the line with no reported root. */
export function bannerLines(view: ImportBannerView | null): readonly ImportBannerRootLine[] {
  if (view === null) {
    return [];
  }
  const named = view.roots.filter((line) => line.root !== NO_REPORTED_ROOT);
  return [
    ...[...named].sort((left, right) => left.root.localeCompare(right.root)),
    ...view.roots.filter((line) => line.root === NO_REPORTED_ROOT),
  ];
}

/**
 * The line for the files the catch-up passed over, or null when it passed over none.
 *
 * Only a dismiss clears the count, so the instant is what tells a current problem from an old one.
 */
export function passedOverLine(view: ImportBannerView | null, nowMs: number): string | null {
  if (view === null || view.recordsContained <= 0) {
    return null;
  }
  const when =
    view.lastContainedAtUtc === null ? null : describeInstant(view.lastContainedAtUtc, nowMs);
  return importsPassedOverSentence(view.recordsContained, when);
}

/**
 * Whether the banner has anything to say.
 *
 * Both halves are checked: a pass can move past a record with no root refusal recorded.
 */
export function hasAnythingToSay(view: ImportBannerView | null): boolean {
  return bannerLines(view).length > 0 || (view?.recordsContained ?? 0) > 0;
}

/** The heading of one root's group. The count is drawn beside it, not in it. */
export function headingFor(line: ImportBannerRootLine): string {
  return line.root === NO_REPORTED_ROOT
    ? IMPORT_REFUSALS_WITH_NO_ROOT_HEADING
    : importRefusalsUnderRootHeading(line.root);
}
