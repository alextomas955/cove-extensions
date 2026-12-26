/** The controls of a stored connection, over the draft and the test answer a test gives them. */
import { createElement } from "react";

import { STORED_SETTINGS } from "../common/lib/testAnswers";
import type { WhisparrSyncConnectionSettingsView, WhisparrSyncSettingsView } from "../wire";
import { ConnectionControls } from "./ConnectionForms";
import type { TestPress } from "./connectLogic";
import { draftFor, type SettingsDraft } from "./settingsDraftLogic";
import type { UseSettingsDraft } from "./useSettingsDraft";

export const STORED = STORED_SETTINGS.connection;

function settingsWith(
  connection: WhisparrSyncConnectionSettingsView,
): WhisparrSyncSettingsView {
  return { ...STORED_SETTINGS, connection };
}

export const NO_DRAFT = draftFor(STORED_SETTINGS);

// What a test of the stored connection sends.
export const SENT = { body: { address: null, apiKey: null } };

export function section(overrides: {
  stored?: WhisparrSyncConnectionSettingsView;
  draft?: SettingsDraft;
  testPress?: TestPress;
  edit?: UseSettingsDraft["edit"];
}) {
  return createElement(ConnectionControls, {
    settings: settingsWith(overrides.stored ?? STORED),
    form: {
      draft: overrides.draft ?? NO_DRAFT,
      testPress: overrides.testPress ?? { kind: "atRest" },
      savePress: { kind: "atRest" },
      edit: overrides.edit ?? (() => undefined),
      editAddress: () => undefined,
      editKey: () => undefined,
      clearStoredKey: () => undefined,
      discard: () => undefined,
      test: () => undefined,
      save: () => undefined,
      connect: () => undefined,
    },
  });
}
