import { createElement } from "react";

import { STORED_SETTINGS } from "../../common/lib/testAnswers";
import type { WhisparrSyncConnectionSettingsView, WhisparrSyncSettingsView } from "../../wire";
import { ConnectionControls } from "./ConnectionForms";
import type { TestPress } from "./connectionTest";
import { draftFor, type SettingsDraft } from "../settingsDraft";

export const STORED = STORED_SETTINGS.connection;

function settingsWith(connection: WhisparrSyncConnectionSettingsView): WhisparrSyncSettingsView {
  return { ...STORED_SETTINGS, connection };
}

export const NO_DRAFT = draftFor(STORED_SETTINGS);

export const SENT = { body: { address: null, apiKey: null } };

export function section(overrides: {
  stored?: WhisparrSyncConnectionSettingsView;
  draft?: SettingsDraft;
  testPress?: TestPress;
}) {
  return createElement(ConnectionControls, {
    settings: settingsWith(overrides.stored ?? STORED),
    form: {
      draft: overrides.draft ?? NO_DRAFT,
      testPress: overrides.testPress ?? { kind: "atRest" },
      savePress: { kind: "atRest" },
      edit: () => undefined,
      editAddress: () => undefined,
      editKey: () => undefined,
      clearStoredKey: () => undefined,
      discard: () => undefined,
      test: () => undefined,
      save: () => undefined,
      connect: () => undefined,
    },
    pauseIsHeld: false,
  });
}
