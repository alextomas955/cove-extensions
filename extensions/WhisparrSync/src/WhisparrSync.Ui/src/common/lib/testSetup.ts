/**
 * The setup reading a surface mounts over. Every surface that changes Whisparr reads the setup, so
 * a test that mounts one scripts the `setup` route, ready unless it says otherwise.
 */
import type { QueryClient } from "@tanstack/react-query";

import {
  whisparrSyncGetAccessQueryKey,
  whisparrSyncGetSetupCheckQueryKey,
  type AccessView,
  type SetupCheckView,
} from "../../wire";
import {
  bannerOf,
  callbackView,
  FULL_ACCESS,
  HEALTHY,
  NOTHING_COUNTED,
  qualityProfiles,
  SETUP_READY,
  STORED_SETTINGS,
} from "./testAnswers";
import { onRoute } from "./testHost";
import { createTestQueryClient } from "@cove-extensions/ui-shared/testQueryClient";

/** Answers the setup read with `view`. */
export function answerSetup(view: SetupCheckView = SETUP_READY): void {
  onRoute("GET", "setup", view);
}

/** Answers the request to read the setup again with `view`. */
export function answerSetupReadAgain(view: SetupCheckView = SETUP_READY): void {
  onRoute("POST", "setup/read-again", view);
}

/**
 * Answers every read of the settings page: a connected Whisparr with nothing to report. A test
 * scripts the one that it is about after this.
 */
export function answerSettingsPage(): void {
  answerSetup();
  onRoute("GET", "settings", STORED_SETTINGS);
  onRoute("GET", "callback/status", callbackView());
  onRoute("GET", "whisparr-health", HEALTHY);
  onRoute("GET", "addressing/folder-mappings", { roots: [] });
  onRoute("GET", "adding/quality-profiles", qualityProfiles());
  onRoute("GET", "import/banner", bannerOf());
  onRoute("GET", "sync/preview", NOTHING_COUNTED);
}

/**
 * A test client already holding `view` as the setup reading and `access` as what the account may
 * do, so a surface mounted over it states the reason from its first frame and sends neither read.
 */
export function createSetupQueryClient(
  view: SetupCheckView = SETUP_READY,
  access: AccessView = FULL_ACCESS,
): QueryClient {
  const client = createTestQueryClient();
  client.setQueryData(whisparrSyncGetSetupCheckQueryKey(), view);
  client.setQueryData(whisparrSyncGetAccessQueryKey(), access);
  return client;
}
