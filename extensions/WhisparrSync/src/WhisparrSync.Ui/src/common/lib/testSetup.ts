/**
 * Every surface that changes Whisparr reads the setup, so a test that mounts one scripts that
 * route.
 */
import type { QueryClient } from "@tanstack/react-query";

import {
  whisparrSyncGetAccessQueryKey,
  whisparrSyncGetSetupCheckQueryKey,
  type AccessView,
  type SetupCheckView,
} from "../../wire";
import {
  callbackView,
  DOWNLOADS_ON,
  FULL_ACCESS,
  HEALTHY,
  NOTHING_COUNTED,
  NOTHING_WAITS,
  qualityProfiles,
  SETUP_READY,
  STORED_SETTINGS,
} from "./testAnswers";
import { onRoute } from "./testHost";
import { createTestQueryClient } from "@cove-extensions/ui-shared/testQueryClient";

export function answerSetup(view: SetupCheckView = SETUP_READY): void {
  onRoute("GET", "setup", view);
}

/** As the server does, which holds the result for the reads that follow. */
export function answerCheckAgain(view: SetupCheckView): void {
  onRoute("POST", "setup/check", () => {
    answerSetup(view);
    return view;
  });
}

export function answerSetupReadAgain(view: SetupCheckView = SETUP_READY): void {
  onRoute("POST", "setup/read-again", view);
}

/** A connected Whisparr with nothing to report. A test scripts the read it is about after this. */
export function answerSettingsPage(): void {
  answerSetup();
  onRoute("GET", "settings", STORED_SETTINGS);
  onRoute("GET", "callback/status", callbackView());
  onRoute("GET", "whisparr-health", HEALTHY);
  onRoute("GET", "addressing/folder-mappings", { roots: [] });
  onRoute("GET", "adding/quality-profiles", qualityProfiles());
  onRoute("GET", "sync/preview", NOTHING_COUNTED);
  onRoute("GET", "downloads/pause", DOWNLOADS_ON);
  onRoute("POST", "/api/videos/match-results/bins", []);
  onRoute("GET", "access", FULL_ACCESS);
  onRoute("GET", "waiting/count", NOTHING_WAITS);
}

/**
 * Holds the setup reading and the access already, so a surface states the reason from its first
 * frame and sends neither read.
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
