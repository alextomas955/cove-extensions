import type { QualityProfileChoice, QualityProfilesView } from "../wire";
import { INSTANCE_OFFERS_NO_QUALITY_PROFILE } from "../common/ui/copy";
import {
  DEFAULT_CHOICE,
  defaultChoice,
  goneFromWhisparr,
  NO_CHOICE,
  QUALITY_PROFILE_IS_GONE,
  qualityProfilesNotRead,
  SAVE_THE_ADDRESS_FIRST,
} from "./settingsCopy";

/** Stands for the default, which stores no choice. */
const DEFAULT_VALUE = "";

interface QualityProfileOption {
  readonly value: string;
  readonly label: string;
  /** It can stay chosen, and cannot be chosen again. */
  readonly disabled?: boolean;
}

export interface QualityProfileField {
  readonly value: string;
  readonly options: readonly QualityProfileOption[];
  readonly disabled: boolean;
  readonly problem: string | null;
  readonly note: string | null;
}

export interface QualityProfileState {
  /** Null while the first read runs and after a read that failed. */
  readonly view: QualityProfilesView | null;
  readonly reading: boolean;
  /**
   * The Whisparr address is edited and not saved, so the profiles are those of another Whisparr.
   */
  readonly addressEdited: boolean;
  /** A sentence sends the user to that control. */
  readonly checkAgainOffered: boolean;
}

export function qualityProfileField(
  chosen: QualityProfileChoice | null,
  { view, reading, addressEdited, checkAgainOffered }: QualityProfileState,
): QualityProfileField {
  const profiles = view?.qualityProfiles ?? null;
  if (profiles === null) {
    const notRead = reading ? null : qualityProfilesNotRead(checkAgainOffered);
    return only(chosen?.name ?? DEFAULT_CHOICE, addressEdited ? SAVE_THE_ADDRESS_FIRST : notRead);
  }
  if (profiles.length === 0) {
    return only(
      NO_CHOICE,
      addressEdited ? SAVE_THE_ADDRESS_FIRST : INSTANCE_OFFERS_NO_QUALITY_PROFILE,
    );
  }

  const defaultId = view?.defaultQualityProfileId ?? null;
  const options: QualityProfileOption[] = [...profiles]
    .sort((one, other) => one.name.localeCompare(other.name))
    .map(({ id, name }) =>
      id === defaultId
        ? { value: DEFAULT_VALUE, label: defaultChoice(name) }
        : { value: String(id), label: name },
    );
  const gone = chosen !== null && !profiles.some(({ id }) => id === chosen.id);
  if (gone) {
    options.unshift({
      value: String(chosen.id),
      label: goneFromWhisparr(chosen.name),
      disabled: true,
    });
  }
  return {
    value: chosen === null || chosen.id === defaultId ? DEFAULT_VALUE : String(chosen.id),
    options,
    disabled: addressEdited,
    problem: gone && !addressEdited ? QUALITY_PROFILE_IS_GONE : null,
    note: addressEdited ? SAVE_THE_ADDRESS_FIRST : null,
  };
}

/**
 * @returns null for the default. A stored choice that is the default stays stored where the user
 * comes back to it
 */
export function profileFor(
  value: string,
  stored: QualityProfileChoice | null,
  view: QualityProfilesView | null,
): QualityProfileChoice | null {
  if (value === DEFAULT_VALUE) return stored?.id === view?.defaultQualityProfileId ? stored : null;
  const offered = view?.qualityProfiles?.find(({ id }) => String(id) === value);
  return offered === undefined ? null : { id: offered.id, name: offered.name };
}

function only(label: string, note: string | null): QualityProfileField {
  return {
    value: DEFAULT_VALUE,
    options: [{ value: DEFAULT_VALUE, label }],
    disabled: true,
    problem: null,
    note,
  };
}
