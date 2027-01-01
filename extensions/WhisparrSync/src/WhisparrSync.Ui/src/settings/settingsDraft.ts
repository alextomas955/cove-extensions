import type {
  DeletedFileBehavior,
  KeyWriteSignal,
  NewVideoBehavior,
  PerformersInWhisparr,
  QualityProfileChoice,
  UpgradeBehavior,
  WhisparrSyncConnectionSaveRequest,
  WhisparrSyncSettingsSaveRequest,
  WhisparrSyncSettingsView,
} from "../wire";
import { membersOf } from "../common/lib/membersOf";
import {
  CONNECT_NEEDS_AN_ADDRESS_FIRST,
  SAVE_NEEDS_A_KEY_FOR_THIS_ADDRESS,
  UNSAVED_FIELD_NAME,
  unsavedFieldsSentence,
} from "./settingsCopy";
import { isAddressEdit, webAddressRefusal } from "./address";

export interface SettingsDraft {
  readonly address: string;
  /** Blank leaves the stored key alone. */
  readonly apiKey: string;
  readonly keyCleared: boolean;
  /** Blank means the connection address. */
  readonly webAddress: string;
  /** Null for the default. */
  readonly qualityProfile: QualityProfileChoice | null;
  /** The Whisparr whose profiles it was chosen from, or null while it is no edit. */
  readonly qualityProfileAddress: string | null;
  readonly upgradeBehavior: UpgradeBehavior;
  readonly deletedFileBehavior: DeletedFileBehavior;
  readonly newVideoBehavior: NewVideoBehavior;
  readonly performersInWhisparr: PerformersInWhisparr;
}

export type PlainSettings = Omit<SettingsDraft, "address" | "apiKey" | "keyCleared">;

export type UnsavedField = keyof typeof UNSAVED_FIELD_NAME;

export function draftFor(view: WhisparrSyncSettingsView): SettingsDraft {
  return {
    address: view.connection.address,
    apiKey: "",
    keyCleared: false,
    webAddress: view.webAddress,
    qualityProfile: view.qualityProfile,
    qualityProfileAddress: null,
    upgradeBehavior: view.upgradeBehavior,
    deletedFileBehavior: view.deletedFileBehavior,
    newVideoBehavior: view.newVideoBehavior,
    performersInWhisparr: view.performersInWhisparr,
  };
}

export function isFirstRun({ connection }: WhisparrSyncSettingsView): boolean {
  return connection.address === "" || !connection.keyIsSet;
}

/**
 * An address that differs only by the letter case of its scheme or host, or by a trailing
 * separator, is not unsaved. The quality profile is not while the address is, because the server
 * clears it with the address it was chosen under.
 */
export function unsavedFields(
  view: WhisparrSyncSettingsView,
  draft: SettingsDraft,
): readonly UnsavedField[] {
  const address = isAddressEdit(view.connection.address, draft.address);
  const differs: Record<UnsavedField, boolean> = {
    address,
    apiKey: draft.keyCleared || draft.apiKey !== "",
    webAddress: isAddressEdit(view.webAddress, draft.webAddress),
    qualityProfile: !address && draft.qualityProfile?.id !== view.qualityProfile?.id,
    upgradeBehavior: draft.upgradeBehavior !== view.upgradeBehavior,
    deletedFileBehavior: draft.deletedFileBehavior !== view.deletedFileBehavior,
    newVideoBehavior: draft.newVideoBehavior !== view.newVideoBehavior,
    performersInWhisparr: draft.performersInWhisparr !== view.performersInWhisparr,
  };
  return membersOf(UNSAVED_FIELD_NAME).filter((field) => differs[field]);
}

export function unsavedSummary(fields: readonly UnsavedField[]): string {
  if (fields.length === 0) {
    return "";
  }
  return unsavedFieldsSentence(fields.map((field) => UNSAVED_FIELD_NAME[field]));
}

/**
 * The server keeps a stored key only for the address it was entered for, so a changed address saved
 * with a blank key would remove the key without a word.
 */
export function saveUnavailability(
  view: WhisparrSyncSettingsView,
  draft: SettingsDraft,
): string | null {
  const unsaved = unsavedFields(view, draft);
  if (unsaved.includes("address") && keyWriteFor(draft) === "keep") {
    return draft.address.trim() === ""
      ? CONNECT_NEEDS_AN_ADDRESS_FIRST
      : SAVE_NEEDS_A_KEY_FOR_THIS_ADDRESS;
  }
  return unsaved.includes("webAddress") ? webAddressRefusal(draft.webAddress) : null;
}

/**
 * The connection is sent only when its address or its key is unsaved. A default quality profile is
 * sent as an id below one, which clears what is stored.
 */
export function writeRequestFor(
  view: WhisparrSyncSettingsView,
  draft: SettingsDraft,
): WhisparrSyncSettingsSaveRequest {
  const unsaved = unsavedFields(view, draft);
  const keyWrite = keyWriteFor(draft);
  const connection: WhisparrSyncConnectionSaveRequest | null =
    unsaved.includes("address") || unsaved.includes("apiKey")
      ? {
          address: draft.address,
          keyWrite,
          apiKey: keyWrite === "replace" ? draft.apiKey : null,
        }
      : null;
  const choosesProfile = unsaved.includes("qualityProfile");

  return {
    connection,
    upgradeBehavior: unsaved.includes("upgradeBehavior") ? draft.upgradeBehavior : null,
    deletedFileBehavior: unsaved.includes("deletedFileBehavior") ? draft.deletedFileBehavior : null,
    webAddress: unsaved.includes("webAddress") ? draft.webAddress : null,
    qualityProfile: choosesProfile ? (draft.qualityProfile ?? { id: 0, name: "" }) : null,
    qualityProfileAddress: choosesProfile ? draft.qualityProfileAddress : null,
    newVideoBehavior: unsaved.includes("newVideoBehavior") ? draft.newVideoBehavior : null,
    performersInWhisparr: unsaved.includes("performersInWhisparr")
      ? draft.performersInWhisparr
      : null,
  };
}

function keyWriteFor(draft: SettingsDraft): KeyWriteSignal {
  if (draft.keyCleared) {
    return "clear";
  }
  return draft.apiKey === "" ? "keep" : "replace";
}

/**
 * The browser never gets the stored key, so asking about the stored connection is the only test
 * that can run without a typed one. It is also the only test that updates the recorded version.
 */
export function testsStoredConnection(
  view: WhisparrSyncSettingsView,
  draft: SettingsDraft,
): boolean {
  const unsaved = unsavedFields(view, draft);
  return !unsaved.includes("address") && !unsaved.includes("apiKey");
}
