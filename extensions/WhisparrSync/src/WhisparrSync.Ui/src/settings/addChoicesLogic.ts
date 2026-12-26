/**
 * Pure rules for the two choices of what an add names in Whisparr: the quality profile and the root
 * folder. Each gives what its select offers and what is said under it.
 *
 * Relative imports only, so this module runs with no environment.
 */
import type { AddChoicesView, QualityProfileChoice, RootFolderChoice } from "../wire";
import { INSTANCE_OFFERS_NO_QUALITY_PROFILE } from "../common/ui/copy";
import {
  DEFAULT_CHOICE,
  defaultChoice,
  goneFromWhisparr,
  NO_CHOICE,
  QUALITY_PROFILE_IS_GONE,
  qualityProfilesNotRead,
  ROOT_FOLDERS_ARE_IN_WHISPARR,
  rootFolderCannotBeUsed,
  rootFolderIsGone,
  rootFoldersNotRead,
  rootFolderUnavailable,
  rootFolderWithFreeSpace,
  SAVE_THE_ADDRESS_FIRST,
} from "./settingsCopy";

/** The option that stands for the default, which stores no choice. */
const DEFAULT_VALUE = "";

interface AddChoiceOption {
  readonly value: string;
  readonly label: string;
  /** It can stay chosen, and cannot be chosen again. */
  readonly disabled?: boolean;
}

/** What one of the two selects shows. */
export interface AddChoiceField {
  readonly value: string;
  readonly options: readonly AddChoiceOption[];
  readonly disabled: boolean;
  /** What is wrong with the choice, or null. */
  readonly problem: string | null;
  /** What else is said under the select, or null. */
  readonly note: string | null;
}

/** What the page knows while it draws either select. */
export interface AddChoicesState {
  /** Whisparr's two lists, null while the first read of them runs or after a read that failed. */
  readonly view: AddChoicesView | null;
  readonly reading: boolean;
  /** The Whisparr address is changed and not saved, so the lists are those of another Whisparr. */
  readonly addressEdited: boolean;
  /** Whether the page has a Check again control, which some sentences send the reader to. */
  readonly checkAgainOffered: boolean;
}

/** The select of the quality profile. */
export function qualityProfileField(
  chosen: QualityProfileChoice | null,
  state: AddChoicesState,
): AddChoiceField {
  const profiles = state.view?.qualityProfiles ?? null;
  const defaultId = state.view?.defaultQualityProfileId ?? null;
  const gone = profileIsGone(chosen, state.view);
  return fieldOf(
    {
      chosen: chosen === null ? null : { value: String(chosen.id), name: chosen.name },
      defaultValue: defaultId === null ? null : String(defaultId),
      offered:
        profiles === null
          ? null
          : [...profiles]
              .sort((one, other) => one.name.localeCompare(other.name))
              .map(({ id, name }) => ({ value: String(id), name, label: (named) => named })),
      gone,
      problem: gone ? QUALITY_PROFILE_IS_GONE : null,
      note: null,
      noneNote: INSTANCE_OFFERS_NO_QUALITY_PROFILE,
      notReadNote: qualityProfilesNotRead(state.checkAgainOffered),
    },
    state,
  );
}

/**
 * The select of the root folder.
 *
 * @param chosenProfile the quality profile chosen beside it. Cove adds nothing at all while that
 *   one is gone, which changes what the root folder can be said to do.
 * @param sizeOf how Cove writes a number of bytes
 */
export function rootFolderField(
  chosen: string | null,
  chosenProfile: QualityProfileChoice | null,
  state: AddChoicesState,
  sizeOf: (bytes: number) => string,
): AddChoiceField {
  const folders = state.view?.rootFolders ?? null;
  const defaultFolder = state.view?.defaultRootFolder ?? null;
  const gone = rootFolderIsGoneFrom(chosen, state.view);
  const nothingIsAdded = profileIsGone(chosenProfile, state.view);
  const used = folders?.find(({ path }) => path === (chosen ?? defaultFolder));
  let problem = null;
  if (gone) problem = rootFolderIsGone(nothingIsAdded);
  else if (used?.accessible === false) problem = rootFolderCannotBeUsed(nothingIsAdded);
  return fieldOf(
    {
      chosen: chosen === null ? null : { value: chosen, name: chosen },
      defaultValue: defaultFolder,
      offered:
        folders === null
          ? null
          : [...folders]
              .sort((one, other) => one.path.localeCompare(other.path))
              .map((folder) => ({
                value: folder.path,
                name: folder.path,
                disabled: !folder.accessible,
                label: (named) => rootFolderLabel(named, folder, sizeOf),
              })),
      gone,
      problem,
      note: ROOT_FOLDERS_ARE_IN_WHISPARR,
      noneNote: ROOT_FOLDERS_ARE_IN_WHISPARR,
      notReadNote: rootFoldersNotRead(state.checkAgainOffered),
    },
    state,
  );
}

/**
 * The quality profile that choosing `value` in its select asks for, or null for the default. A
 * stored choice that is the default stays stored where a reader comes back to it.
 */
export function profileFor(
  value: string,
  stored: QualityProfileChoice | null,
  view: AddChoicesView | null,
): QualityProfileChoice | null {
  if (value === DEFAULT_VALUE) return stored?.id === view?.defaultQualityProfileId ? stored : null;
  return view?.qualityProfiles?.find(({ id }) => String(id) === value) ?? null;
}

/** The root folder that choosing `value` asks for. @see profileFor */
export function rootFolderFor(
  value: string,
  stored: string | null,
  view: AddChoicesView | null,
): string | null {
  if (value === DEFAULT_VALUE) return stored === view?.defaultRootFolder ? stored : null;
  return value;
}

/**
 * Whether there is a root folder to choose: Whisparr has more than one, or no longer has the chosen
 * one. With none at all the setup check says what to do.
 */
export function offersRootFolders(chosen: string | null, view: AddChoicesView | null): boolean {
  return (view?.rootFolders?.length ?? 0) > 1 || rootFolderIsGoneFrom(chosen, view);
}

function rootFolderLabel(
  named: string,
  { accessible, freeSpace }: RootFolderChoice,
  sizeOf: (bytes: number) => string,
): string {
  if (!accessible) return rootFolderUnavailable(named);
  return freeSpace === null ? named : rootFolderWithFreeSpace(named, sizeOf(freeSpace));
}

function profileIsGone(chosen: QualityProfileChoice | null, view: AddChoicesView | null): boolean {
  const held = view?.qualityProfiles ?? [];
  return chosen !== null && held.length > 0 && !held.some(({ id }) => id === chosen.id);
}

function rootFolderIsGoneFrom(chosen: string | null, view: AddChoicesView | null): boolean {
  const held = view?.rootFolders ?? [];
  return chosen !== null && held.length > 0 && !held.some(({ path }) => path === chosen);
}

interface Offered {
  readonly value: string;
  readonly name: string;
  readonly disabled?: boolean;
  /** Its option's text, given its name with the mark of the default where it is that. */
  readonly label: (named: string) => string;
}

function fieldOf(
  {
    chosen,
    defaultValue,
    offered,
    gone,
    problem,
    note,
    noneNote,
    notReadNote,
  }: Readonly<{
    chosen: { readonly value: string; readonly name: string } | null;
    /** The value of the default among those offered. */
    defaultValue: string | null;
    /** In the order they are listed, or null where they are not known. */
    offered: readonly Offered[] | null;
    gone: boolean;
    problem: string | null;
    note: string | null;
    noneNote: string;
    notReadNote: string;
  }>,
  { reading, addressEdited }: AddChoicesState,
): AddChoiceField {
  if (offered === null) {
    let said = notReadNote;
    if (addressEdited) said = SAVE_THE_ADDRESS_FIRST;
    return {
      ...only(chosen?.name ?? DEFAULT_CHOICE),
      problem: null,
      note: reading && !addressEdited ? note : said,
    };
  }
  if (offered.length === 0) {
    return {
      ...only(NO_CHOICE),
      problem: null,
      note: addressEdited ? SAVE_THE_ADDRESS_FIRST : noneNote,
    };
  }

  const options: AddChoiceOption[] = offered.map(({ value, name, disabled, label }) =>
    value === defaultValue
      ? { value: DEFAULT_VALUE, label: label(defaultChoice(name)), disabled }
      : { value, label: label(name), disabled },
  );
  if (gone && chosen !== null) {
    options.unshift({ value: chosen.value, label: goneFromWhisparr(chosen.name), disabled: true });
  }
  return {
    value: chosen === null || chosen.value === defaultValue ? DEFAULT_VALUE : chosen.value,
    options,
    disabled: addressEdited,
    problem: addressEdited ? null : problem,
    note: addressEdited ? SAVE_THE_ADDRESS_FIRST : note,
  };
}

// A select that is off and shows one thing.
function only(label: string): Pick<AddChoiceField, "value" | "options" | "disabled"> {
  return { value: DEFAULT_VALUE, options: [{ value: DEFAULT_VALUE, label }], disabled: true };
}
