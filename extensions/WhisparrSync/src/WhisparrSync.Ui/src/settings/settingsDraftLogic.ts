/**
 * Pure rules for the page's one settings draft: which of its fields differ from what is stored, the
 * sentence that names them, and the body one save sends.
 *
 * Relative imports only, so this module runs with no environment. The wire types arrive as
 * `import type`, which erases at runtime.
 */
import type {
  KeyWriteSignal,
  UpgradeBehavior,
  WhisparrSyncConnectionSaveRequest,
  WhisparrSyncSettingsSaveRequest,
  WhisparrSyncSettingsView,
} from "../wire";
import {
  FIELD_NAME_ADDRESS,
  FIELD_NAME_API_KEY,
  FIELD_NAME_LINK_AFTER_SCAN,
  FIELD_NAME_UPGRADE_BEHAVIOR,
  FIELD_NAME_WEB_ADDRESS,
  unsavedFieldsSentence,
} from "./settingsCopy";
import { isAddressEdit } from "./connectLogic";

/** Everything the page's plain settings controls hold, and everything one save writes. */
export interface SettingsDraft {
  /** Null until the settings read answers, so an edit made before it cannot blank the stored one. */
  readonly address: string | null;
  /** The key typed this session. Blank leaves the stored key alone. */
  readonly apiKey: string;
  /** The stored key is to be removed by the next save. */
  readonly keyCleared: boolean;
  /**
   * Where a browser opens Whisparr. Blank means the address above, and null that the settings read
   * has not answered.
   */
  readonly webAddress: string | null;
  /** Null until the settings read answers, which is not a choice anyone made. */
  readonly upgradeBehavior: UpgradeBehavior | null;
  /** Null until the settings read answers, for the same reason. */
  readonly linkAfterScan: boolean | null;
}

/** A draft member that differs from what is stored. */
export type UnsavedField =
  "address" | "apiKey" | "webAddress" | "upgradeBehavior" | "linkAfterScan";

/** In the order the page draws the controls that hold them. */
const FIELD_ORDER: readonly UnsavedField[] = [
  "address",
  "apiKey",
  "webAddress",
  "upgradeBehavior",
  "linkAfterScan",
];

const FIELD_NAMES: Record<UnsavedField, string> = {
  address: FIELD_NAME_ADDRESS,
  apiKey: FIELD_NAME_API_KEY,
  webAddress: FIELD_NAME_WEB_ADDRESS,
  upgradeBehavior: FIELD_NAME_UPGRADE_BEHAVIOR,
  linkAfterScan: FIELD_NAME_LINK_AFTER_SCAN,
};

/** The draft the stored values seed. */
export function draftFor(view: WhisparrSyncSettingsView): SettingsDraft {
  return {
    address: view.connection.address,
    apiKey: "",
    keyCleared: false,
    webAddress: view.webAddress,
    upgradeBehavior: view.upgradeBehavior,
    linkAfterScan: view.linkAfterScan,
  };
}

/** What the form holds before anything has arrived to seed it. */
const EMPTY_DRAFT: SettingsDraft = {
  address: null,
  apiKey: "",
  keyCleared: false,
  webAddress: null,
  upgradeBehavior: null,
  linkAfterScan: null,
};

/**
 * The draft the form shows: the edit when there is one, else what is stored, else an empty form.
 *
 * An edit made before the stored values arrived still takes every stored value it does not hold
 * itself. Null there means not read yet, not chosen. The behaviour and linking controls stay disabled
 * while it is null, and the two address fields are drawn empty.
 */
export function shownDraft(
  edit: SettingsDraft | null,
  view: WhisparrSyncSettingsView | null,
): SettingsDraft {
  if (edit === null) {
    return view === null ? EMPTY_DRAFT : draftFor(view);
  }
  if (view === null) {
    return edit;
  }
  return {
    ...edit,
    address: edit.address ?? view.connection.address,
    webAddress: edit.webAddress ?? view.webAddress,
    upgradeBehavior: edit.upgradeBehavior ?? view.upgradeBehavior,
    linkAfterScan: edit.linkAfterScan ?? view.linkAfterScan,
  };
}

/**
 * The members a save would write, or none at all while no settings have arrived. An address that
 * differs from the stored one only by case or a trailing separator is not one of them, as the
 * server's own same-address rule is not moved by either. The web address follows the same rule.
 */
export function unsavedFields(
  view: WhisparrSyncSettingsView | null,
  draft: SettingsDraft,
): readonly UnsavedField[] {
  if (view === null) {
    return [];
  }
  const differs: Record<UnsavedField, boolean> = {
    address: draft.address !== null && isAddressEdit(view.connection.address, draft.address),
    apiKey: draft.keyCleared || draft.apiKey !== "",
    webAddress: draft.webAddress !== null && isAddressEdit(view.webAddress, draft.webAddress),
    upgradeBehavior:
      draft.upgradeBehavior !== null && draft.upgradeBehavior !== view.upgradeBehavior,
    linkAfterScan: draft.linkAfterScan !== null && draft.linkAfterScan !== view.linkAfterScan,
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

/**
 * The body one save sends, built from the unsaved members alone.
 *
 * The connection is sent only when its address or its key is unsaved, so a save of some other field
 * leaves the stored connection alone. A blank key field is a request to keep the stored key, and
 * the key never travels on either of the other two signals.
 */
export function writeRequestFor(
  view: WhisparrSyncSettingsView | null,
  draft: SettingsDraft,
): WhisparrSyncSettingsSaveRequest {
  const unsaved = unsavedFields(view, draft);
  const keyWrite = keyWriteFor(draft);
  const connection: WhisparrSyncConnectionSaveRequest | null =
    unsaved.includes("address") || unsaved.includes("apiKey")
      ? {
          address: draft.address ?? "",
          keyWrite,
          apiKey: keyWrite === "replace" ? draft.apiKey : null,
        }
      : null;

  return {
    connection,
    upgradeBehavior: unsaved.includes("upgradeBehavior") ? draft.upgradeBehavior : null,
    webAddress: unsaved.includes("webAddress") ? draft.webAddress : null,
    linkAfterScan: unsaved.includes("linkAfterScan") ? draft.linkAfterScan : null,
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
  view: WhisparrSyncSettingsView | null,
  draft: SettingsDraft,
): boolean {
  if (view?.connection.keyIsSet !== true) {
    return false;
  }
  const unsaved = unsavedFields(view, draft);
  return !unsaved.includes("address") && !unsaved.includes("apiKey");
}
