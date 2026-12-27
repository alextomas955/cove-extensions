/** The setup card over the reading its host answers, with a registered webhook. */
import type { ReactNode } from "react";

import {
  callbackView,
  SETUP_READY,
  STORED_SETTINGS,
  WHISPARR_VERSION,
} from "../../common/lib/testAnswers";
import { whisparrBase } from "../addressLogic";
import { setupSteps } from "./setupStatusLogic";
import { SetupStatusCard } from "./SetupStatusCard";
import { useSetupCheck } from "./useSetupCheck";
import type {
  CallbackView,
  SetupCheckItem,
  SetupCheckKind,
  SetupCheckView,
  WhisparrSyncSettingsView,
} from "../../wire";

const SETTINGS: WhisparrSyncSettingsView = {
  ...STORED_SETTINGS,
  webAddress: "http://localhost:6969/",
  connection: {
    ...STORED_SETTINGS.connection,
    recordedVersion: WHISPARR_VERSION,
    lastReachableAtUtc: "2026-12-01T08:50:00Z",
  },
};

export const REGISTERED = callbackView({
  coveAddress: "http://cove:5073",
  lastEventSecretPosition: "outOfBand",
  lastImportAtUtc: "2026-12-01T08:58:00Z",
});

export function Status({
  webhookForm = null,
  registration = { view: REGISTERED, readFailed: false },
  onGoToSync = null,
}: Readonly<{
  webhookForm?: ReactNode;
  registration?: { view: CallbackView | null; readFailed: boolean };
  onGoToSync?: (() => void) | null;
}>) {
  const setup = useSetupCheck();
  return (
    <>
      {/* The reading on screen, so a test can wait for a later one to be drawn. */}
      <time>{setup.view?.checkedAtUtc}</time>
      <SetupStatusCard
        setup={setup}
        steps={setupSteps(setup.view?.items ?? [])}
        settings={SETTINGS}
        whisparrBase={whisparrBase(SETTINGS)}
        now={Date.parse("2026-12-01T09:00:00Z")}
        registration={registration}
        connectionControls={<button type="button">Test connection</button>}
        testStatesTheFailure={false}
        webhookForm={webhookForm}
        folderPrompts={null}
        onGoToSync={onGoToSync}
      />
    </>
  );
}

export function reading(...items: SetupCheckItem[]): SetupCheckView {
  return { ...SETUP_READY, ready: false, items };
}

export function check(
  kind: SetupCheckKind,
  state: SetupCheckItem["state"],
  reason: SetupCheckItem["reason"] = null,
  subject: string | null = null,
): SetupCheckItem {
  return { kind, state, subject, reason, agreement: null };
}

export const UNREACHABLE = reading(
  check("connection", "failed", "unreachable"),
  check("metadataSource", "notRun"),
  check("callback", "notRun"),
);

export const RENAMING_ON = reading(
  check("connection", "passed"),
  check("callback", "passed"),
  check("renaming", "failed", "renameFoldersOn"),
);
