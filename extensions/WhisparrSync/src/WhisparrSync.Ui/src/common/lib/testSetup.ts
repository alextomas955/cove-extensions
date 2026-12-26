/**
 * Setup readings for tests. Every surface that changes Whisparr reads the setup, so a test that
 * mounts one scripts the `setup` route, ready unless it says otherwise.
 */
import type { QueryClient } from "@tanstack/react-query";

import {
  whisparrSyncGetAccessQueryKey,
  whisparrSyncGetSetupCheckQueryKey,
  type AccessView,
  type SetupCheckItem,
  type SetupCheckKind,
  type SetupCheckView,
} from "../../wire";
import { onRoute } from "./testHost";
import { createTestQueryClient } from "./testQueryClient";

// In the order the server runs them.
const KINDS: readonly SetupCheckKind[] = [
  "connection",
  "metadataSource",
  "metadataServer",
  "rootFolders",
  "renaming",
  "hardLinks",
  "libraryWritable",
  "callback",
  "monitorNewItems",
];

function passed(kind: SetupCheckKind): SetupCheckItem {
  return { kind, state: "passed", subject: null, reason: null, agreement: null };
}

export const SETUP_READY: SetupCheckView = {
  ready: true,
  checkedAtUtc: "2026-12-01T09:00:00Z",
  items: KINDS.map(passed),
  renaming: {
    renamerActive: false,
    renameMoviesTurnedOff: false,
    renameScenesTurnedOff: false,
    renameFoldersTurnedOff: false,
    acknowledged: false,
  },
  maxSelected: 1000,
  maxSearched: 100,
};

/**
 * A reading in which only `failing` fails, and every check after the connection still ran.
 *
 * @param failing the one failed item, carrying its kind and reason
 */
export function setupFailing(failing: Omit<SetupCheckItem, "state">): SetupCheckView {
  return {
    ...SETUP_READY,
    ready: false,
    items: KINDS.map((kind) =>
      kind === failing.kind ? { ...failing, state: "failed" } : passed(kind),
    ),
  };
}

/** A ready reading that states `renaming` about Whisparr's own file naming. */
export function setupRenaming(renaming: Partial<SetupCheckView["renaming"]>): SetupCheckView {
  return { ...SETUP_READY, renaming: { ...SETUP_READY.renaming, ...renaming } };
}

/** Answers the setup read with `view`. */
export function answerSetup(view: SetupCheckView = SETUP_READY): void {
  onRoute("GET", "setup", view);
}

/** Answers the request to read the setup again with `view`. */
export function answerSetupReadAgain(view: SetupCheckView = SETUP_READY): void {
  onRoute("POST", "setup/read-again", view);
}

const FULL_ACCESS: AccessView = { canChangeWhisparr: true, canOpenSettings: true };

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
