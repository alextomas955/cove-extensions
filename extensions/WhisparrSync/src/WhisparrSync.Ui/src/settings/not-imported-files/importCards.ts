import type {
  ImportBannerView,
  ImportRefusalCause,
  ImportRetryOutcome,
  ImportRetryRequest,
} from "../../wire";
import type { SetupState } from "../../common/lib/setupState";
import {
  IMPORT_CARDS,
  IMPORT_CONNECT_WHISPARR,
  IMPORT_COPY_API_KEY,
  IMPORT_UPDATE_WHISPARR,
  IMPORT_TRIED_AGAIN_HELD,
  IMPORT_TRIED_AGAIN_REFUSED,
  fileNameIn,
  IMPORT_IMPORTED,
  IMPORT_NOT_TRIED,
} from "./importCopy";

type CardKey = keyof typeof IMPORT_CARDS;

const CARD_OF: Record<ImportRefusalCause, CardKey> = {
  whisparrRootFoldersNotRead: "whisparr",
  notFoundUnderAnyRoot: "libraryPaths",
  ambiguousCandidates: "libraryPaths",
  noLibraryFolders: "libraryPaths",
  outsideWhisparrRootFolders: "rootFolders",
  noWhisparrRootFolders: "rootFolders",
  ambiguousIdentity: "mergeVideos",
  heldByAnotherVideo: "mergeVideos",
  heldWithoutScene: "sceneId",
  unreadable: "tryAgain",
};

export interface ImportFile extends ImportRetryRequest {
  readonly card: CardKey;
  readonly canRetry: boolean;
}

export function filesOf(view: ImportBannerView): readonly ImportFile[] {
  return view.roots.flatMap(({ root, newestPaths }) =>
    newestPaths.map(({ path, cause, canRetry, hasSceneId }): ImportFile => {
      // Try again reads the scene from what Whisparr sent, so an ID added to a video changes nothing where
      // Whisparr sent none.
      const needsSceneId = cause === "heldWithoutScene";
      const canTry = canRetry && (hasSceneId || !needsSceneId);
      return {
        root,
        path,
        card: needsSceneId && !canTry ? "cleanThenScan" : CARD_OF[cause],
        canRetry: canTry,
      };
    }),
  );
}

/** The counts are of refusals rather than of files, so no number is drawn from them. */
export function listsNotAllFiles(view: ImportBannerView): boolean {
  return (
    view.recordsContained > 0 ||
    view.roots.some((line) => line.countSinceLastSuccess > line.newestPaths.length)
  );
}

/** What came of Try again. */
export type RetryAnswer =
  | { readonly kind: "imported" }
  /** The file was no longer listed when Cove got the press, or can no longer be tried. */
  | { readonly kind: "notTried" }
  | { readonly kind: "failed"; readonly sentence: string };

export function answerOf(outcome: ImportRetryOutcome): RetryAnswer {
  switch (outcome) {
    case "inLibrary":
      return { kind: "imported" };
    case "refused":
      return { kind: "failed", sentence: IMPORT_TRIED_AGAIN_REFUSED };
    case "held":
      return { kind: "failed", sentence: IMPORT_TRIED_AGAIN_HELD };
    case "notRetryable":
      return { kind: "notTried" };
  }
}

type FileState =
  | { readonly kind: "listed"; readonly problem: string | null }
  | { readonly kind: "imported" }
  | { readonly kind: "notTried" };

export interface ImportFileRow extends ImportFile {
  readonly state: FileState;
}

/** A file that left the list keeps its row only where an answer explains that. */
export function rowsOf(
  shown: readonly ImportFile[],
  listed: ReadonlySet<string>,
  answers: ReadonlyMap<string, RetryAnswer>,
): readonly ImportFileRow[] {
  return shown.flatMap((file): ImportFileRow[] => {
    const answer = answers.get(file.path);
    if (listed.has(file.path)) {
      const problem = answer?.kind === "failed" ? answer.sentence : null;
      return [{ ...file, state: { kind: "listed", problem } }];
    }
    return answer === undefined || answer.kind === "failed" ? [] : [{ ...file, state: answer }];
  });
}

export function announcedOf({ path, state }: ImportFileRow): string {
  switch (state.kind) {
    case "imported":
      return `${IMPORT_IMPORTED} ${fileNameIn(path)}`;
    case "notTried":
      return `${fileNameIn(path)}. ${IMPORT_NOT_TRIED}`;
    case "listed":
      return state.problem === null ? "" : `${fileNameIn(path)}. ${state.problem}`;
  }
}

/**
 * The heading in place of "Check that Whisparr is running". Null where a try can reach Whisparr, and
 * where the setup is not known.
 */
export function noWhisparrHeading(setup: SetupState): string | null {
  if (setup.kind !== "failed") return null;
  switch (setup.reason) {
    case "notConfigured":
      return IMPORT_CONNECT_WHISPARR;
    case "versionTooOld":
      return IMPORT_UPDATE_WHISPARR;
    case "keyRejected":
      return IMPORT_COPY_API_KEY;
    default:
      return null;
  }
}

interface ImportCard {
  readonly key: string;
  readonly heading: string;
  /** Names a place as `PlaceSentence` reads one. */
  readonly nextStep: string;
  /** In the order the user does them. Each names a place as `nextStep` does. */
  readonly steps?: readonly string[];
  readonly rows: readonly ImportFileRow[];
}

export function importCards(
  rows: readonly ImportFileRow[],
  noWhisparr: string | null,
): readonly ImportCard[] {
  const { whisparr } = IMPORT_CARDS;
  const heading = noWhisparr ?? whisparr.heading;
  return Object.entries({ ...IMPORT_CARDS, whisparr: { ...whisparr, heading } })
    .map(([key, card]) => ({ key, ...card, rows: rows.filter((row) => row.card === key) }))
    .filter((card) => card.rows.length > 0);
}
