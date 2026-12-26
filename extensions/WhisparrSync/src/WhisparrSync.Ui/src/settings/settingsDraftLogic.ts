/**
 * Pure rules for the page's one settings draft: which of its fields differ from what is stored, the
 * sentence that names them, and the body one save sends.
 *
 * Relative imports only, so this module runs with no environment. The wire types arrive as
 * `import type`, which erases at runtime.
 */
import type {
  KeyWriteSignal,
  PerformersInWhisparr,
  QualityProfileChoice,
  UpgradeBehavior,
  WhisparrSyncConnectionSaveRequest,
  WhisparrSyncSettingsSaveRequest,
  WhisparrSyncSettingsView,
} from "../wire";
import {
  addChoicesNotSaved,
  CONNECT_NEEDS_AN_ADDRESS_FIRST,
  FIELD_NAME_ADDRESS,
  FIELD_NAME_API_KEY,
  FIELD_NAME_LINK_AFTER_SCAN,
  FIELD_NAME_PERFORMERS,
  FIELD_NAME_QUALITY_PROFILE,
  FIELD_NAME_ROOT_FOLDER,
  FIELD_NAME_UPGRADE_BEHAVIOR,
  FIELD_NAME_WEB_ADDRESS,
  SAVE_NEEDS_A_KEY_FOR_THIS_ADDRESS,
  unsavedFieldsSentence,
} from "./settingsCopy";
import { isAddressEdit } from "./connectLogic";
import { webAddressRefusal } from "./setupStatusLogic";

/** Everything the page's plain settings controls hold, and everything one save writes. */
export interface SettingsDraft {
  readonly address: string;
  /** The key typed this session. Blank leaves the stored key alone. */
  readonly apiKey: string;
  /** The stored key is to be removed by the next save. */
  readonly keyCleared: boolean;
  /** Where a browser opens Whisparr. Blank means the address above. */
  readonly webAddress: string;
  /** What an add asks for, or null for the default. */
  readonly qualityProfile: QualityProfileChoice | null;
  /** Where Whisparr puts what Cove has no files of, or null for the default. */
  readonly rootFolder: string | null;
  /** The Whisparr whose lists either choice was made from, or null while neither is an edit. */
  readonly addChoicesAddress: string | null;
  readonly upgradeBehavior: UpgradeBehavior;
  readonly linkAfterScan: boolean;
  readonly performersInWhisparr: PerformersInWhisparr;
}

/** A draft member that differs from what is stored. */
export type UnsavedField =
  | "address"
  | "apiKey"
  | "webAddress"
  | "qualityProfile"
  | "rootFolder"
  | "upgradeBehavior"
  | "linkAfterScan"
  | "performersInWhisparr";

/** In the order the save bar names them. */
const FIELD_ORDER: readonly UnsavedField[] = [
  "address",
  "apiKey",
  "webAddress",
  "qualityProfile",
  "rootFolder",
  "upgradeBehavior",
  "linkAfterScan",
  "performersInWhisparr",
];

const FIELD_NAMES: Record<UnsavedField, string> = {
  address: FIELD_NAME_ADDRESS,
  apiKey: FIELD_NAME_API_KEY,
  webAddress: FIELD_NAME_WEB_ADDRESS,
  qualityProfile: FIELD_NAME_QUALITY_PROFILE,
  rootFolder: FIELD_NAME_ROOT_FOLDER,
  upgradeBehavior: FIELD_NAME_UPGRADE_BEHAVIOR,
  linkAfterScan: FIELD_NAME_LINK_AFTER_SCAN,
  performersInWhisparr: FIELD_NAME_PERFORMERS,
};

/** The draft the stored values seed. */
export function draftFor(view: WhisparrSyncSettingsView): SettingsDraft {
  return {
    address: view.connection.address,
    apiKey: "",
    keyCleared: false,
    webAddress: view.webAddress,
    qualityProfile: view.qualityProfile,
    rootFolder: view.rootFolder,
    addChoicesAddress: null,
    upgradeBehavior: view.upgradeBehavior,
    linkAfterScan: view.linkAfterScan,
    performersInWhisparr: view.performersInWhisparr,
  };
}

/**
 * Whether no connection is stored yet. Nothing on the page but the connection can act until one is.
 */
export function isFirstRun({ connection }: WhisparrSyncSettingsView): boolean {
  return connection.address === "" || !connection.keyIsSet;
}

/**
 * The members a save would write. An address that differs from the stored one only by the letter
 * case of its scheme or host, or by a trailing separator, is not one of them. The web address
 * follows the same rule.
 *
 * Neither the quality profile nor the root folder is one while the address is, because the server
 * clears both with the address they were chosen under.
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
    rootFolder: !address && draft.rootFolder !== view.rootFolder,
    upgradeBehavior: draft.upgradeBehavior !== view.upgradeBehavior,
    linkAfterScan: draft.linkAfterScan !== view.linkAfterScan,
    performersInWhisparr: draft.performersInWhisparr !== view.performersInWhisparr,
  };
  return FIELD_ORDER.filter((field) => differs[field]);
}

/** What the save bar says while `fields` are unsaved, and nothing at all while none are. */
export function unsavedSummary(fields: readonly UnsavedField[]): string {
  if (fields.length === 0) {
    return "";
  }
  return unsavedFieldsSentence(fields.map((field) => FIELD_NAMES[field]));
}

/** What a save says it left out, where the server did not take the choices in `body`. */
export function refusedChoicesSummary({
  qualityProfile,
  rootFolder,
}: WhisparrSyncSettingsSaveRequest): string {
  return addChoicesNotSaved([
    ...(qualityProfile == null ? [] : ["quality profile"]),
    ...(rootFolder == null ? [] : ["root folder"]),
  ]);
}

/**
 * Why the draft cannot be saved as it stands, or null where it can.
 *
 * The server keeps a stored key only for the address it was entered for. A changed address saved
 * with a blank key field would remove the key without a word.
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
 * The body one save sends, built from the unsaved members alone.
 *
 * The connection is sent only when its address or its key is unsaved, so a save of some other field
 * leaves the stored connection alone. A blank key field is a request to keep the stored key, and
 * the key never travels on either of the other two signals. The default quality profile is sent as an
 * id below one and the default root folder as a blank, which clear what is stored.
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
  const choosesRootFolder = unsaved.includes("rootFolder");

  return {
    connection,
    upgradeBehavior: unsaved.includes("upgradeBehavior") ? draft.upgradeBehavior : null,
    webAddress: unsaved.includes("webAddress") ? draft.webAddress : null,
    qualityProfile: choosesProfile ? (draft.qualityProfile ?? { id: 0, name: "" }) : null,
    rootFolder: choosesRootFolder ? (draft.rootFolder ?? "") : null,
    addChoicesAddress: choosesProfile || choosesRootFolder ? draft.addChoicesAddress : null,
    linkAfterScan: unsaved.includes("linkAfterScan") ? draft.linkAfterScan : null,
    performersInWhisparr: unsaved.includes("performersInWhisparr")
      ? draft.performersInWhisparr
      : null,
  };
}

/** The whole mapping: a marked-for-removal stored key clears, a blank field keeps, a typed key replaces. */
function keyWriteFor(draft: SettingsDraft): KeyWriteSignal {
  if (draft.keyCleared) {
    return "clear";
  }
  return draft.apiKey === "" ? "keep" : "replace";
}

/**
 * Whether pressing Test asks about the stored connection rather than about a typed pair.
 *
 * The key is write-only, so a page that has just saved one holds no copy to send back. Asking about
 * the stored connection is the only way a test can run in that state, and it is the only test whose
 * answer may update the recorded version. An unsaved replacement behaviour is not part of the
 * connection and does not change what a test asks about.
 */
export function testsStoredConnection(
  view: WhisparrSyncSettingsView,
  draft: SettingsDraft,
): boolean {
  const unsaved = unsavedFields(view, draft);
  return !unsaved.includes("address") && !unsaved.includes("apiKey");
}
