import type * as Wire from "../wire";

/**
 * The generated types mark every member optional, because a request may leave one out. A response
 * always has all of them, which a backend test holds the server to.
 */
type Complete<T> = T extends readonly (infer E)[]
  ? Complete<E>[]
  : T extends object
    ? { [K in keyof T]-?: Complete<T[K]> }
    : T;

export type RenamerOptions = Complete<Wire.RenamerOptions>;
export type OptionsView = Complete<Wire.OptionsView>;
export type MultiValueOptions = Complete<Wire.MultiValueOptions>;
export type Destination = Complete<Wire.Destination>;
export type PathDestinationRule = Complete<Wire.PathDestinationRule>;
export type ExcludeRule = Complete<Wire.ExcludeRule>;
export type FieldReplaceRule = Complete<Wire.FieldReplaceRule>;
export type KindOptions = Complete<Wire.KindOptions>;
export type CaseTransform = Wire.CaseTransform;
export type OverflowPolicy = Wire.OverflowPolicy;
export type SortOrder = Wire.SortOrder;

export const RENAMABLE_KINDS = [
  "video",
  "image",
  "audio",
  "text",
] as const satisfies readonly Wire.RenamerFileKind[];

export type RenamableKind = (typeof RENAMABLE_KINDS)[number];

/**
 * Built from a complete `Record`, so that a member added to the C# enum fails the build until it
 * has a label. The select shows them in this order.
 */
export function optionsFor<T extends string>(
  labels: Record<T, string>,
): readonly { value: T; label: string }[] {
  return (Object.keys(labels) as T[]).map((value) => ({ value, label: labels[value] }));
}

export const KIND_LABELS: Readonly<Record<RenamableKind, string>> = {
  video: "Videos",
  image: "Images",
  audio: "Audio",
  text: "Text documents",
};

/** The stored root that means the file's own library path. */
export const CONTAINING_ROOT = "";

/** The documentation names this text too. */
export const CONTAINING_ROOT_LABEL = "(the file's own library path)";

/** A file with this destination stays in its folder. */
export const NO_DESTINATION: Destination = { root: CONTAINING_ROOT, template: "" };

// Trimmed by index, because the regex `/+$` takes quadratic time on a path of many separators.
const sameFolderKey = (path: string) => {
  const forward = path.replaceAll("\\", "/");
  let end = forward.length;
  while (end > 0 && forward[end - 1] === "/") end -= 1;
  return forward.slice(0, end);
};

/**
 * Ignores the slash style and a trailing slash, because a converted root is normalized and Cove's
 * own paths are not. Case counts, because this page cannot know whether Cove's file system ignores
 * it.
 *
 * Undefined means that the rule is skipped.
 */
function chosenLibraryPath(root: string, libraryPaths: readonly string[]): string | undefined {
  const wanted = sameFolderKey(root);
  return libraryPaths.find((path) => sameFolderKey(path) === wanted);
}

/**
 * An empty list can mean not read yet, failed to read, or none configured, and the page says
 * something else for each.
 */
export interface LibraryPathsState {
  readonly paths: readonly string[];
  readonly loading: boolean;
  /** `paths` is then empty and means nothing. */
  readonly failed: boolean;
}

/** Kept apart, because only `no-library-paths` is something the user can repair in Cove. */
type DestinationNotice = "none" | "unreadable" | "no-library-paths";

interface DestinationPickerState {
  readonly chosen: string | undefined;
  /** The root is no longer one of Cove's library paths, so the rule is skipped. */
  readonly stale: boolean;
  readonly showPicker: boolean;
  readonly notice: DestinationNotice;
}

/**
 * Nothing is stale until the read has succeeded, because the list is empty before that. Marking
 * every rule as broken would make the user pick working destinations again, and that moves files.
 */
export function destinationPicker(
  root: string,
  library: LibraryPathsState,
): DestinationPickerState {
  const known = !library.loading && !library.failed;
  const chosen = chosenLibraryPath(root, library.paths);
  const stale = known && root !== CONTAINING_ROOT && chosen === undefined;

  let notice: DestinationNotice = "none";
  if (library.failed) notice = "unreadable";
  else if (known && library.paths.length === 0) notice = "no-library-paths";

  // Also for a stale root with nothing to pick, because this is where the user has to change it.
  return { chosen, stale, showPicker: library.paths.length > 0 || stale, notice };
}
