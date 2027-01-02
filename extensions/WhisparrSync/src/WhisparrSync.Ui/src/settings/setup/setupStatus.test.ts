import { expect, test } from "vitest";

import type {
  SetupCheckItem,
  SetupCheckKind,
  SetupCheckState,
  SetupFailureReason,
} from "../../wire";
import { setupStateOf } from "../../common/lib/setupState";
import { SETUP_READY, setupFailing } from "../../common/lib/testAnswers";
import {
  connectionBlockReason,
  needsAStatedPath,
  sentenceFor,
  setupBlockReason,
  setupSteps,
} from "./setupStatus";

function check(
  kind: SetupCheckKind,
  state: SetupCheckState,
  reason: SetupFailureReason | null = null,
): SetupCheckItem {
  return { kind, state, subject: null, reason, agreement: null };
}

const RENAMING_ON = check("renaming", "failed", "renameFoldersOn");
const MONITOR_OFF = check("monitorNewItems", "warning", "monitorNewItemsOff");

test.each([
  {
    reading: "no reading, while no connection is stored",
    items: [],
    expected: { connect: "current", webhook: "upcoming", checks: "upcoming" },
  },
  {
    reading: "a connection that fails, with every later check not run",
    items: [
      check("connection", "failed", "keyRejected"),
      check("rootFolders", "notRun"),
      check("callback", "notRun"),
    ],
    expected: { connect: "current", webhook: "upcoming", checks: "upcoming" },
  },
  {
    reading: "a missing webhook beside a failed setting, which waits for the webhook",
    items: [
      check("connection", "passed"),
      RENAMING_ON,
      check("callback", "failed", "notRegistered"),
    ],
    expected: { connect: "done", webhook: "current", checks: "upcoming" },
  },
  {
    reading: "a registered webhook and a failed setting",
    items: [check("connection", "passed"), RENAMING_ON, check("callback", "passed"), MONITOR_OFF],
    expected: { connect: "done", webhook: "done", checks: "current" },
  },
  {
    reading: "every check passed or warns",
    items: [check("connection", "passed"), check("callback", "passed"), MONITOR_OFF],
    expected: { connect: "done", webhook: "done", checks: "done" },
  },
])("$reading puts each step where the reading leaves it", ({ items, expected }) => {
  const { outstanding: _, currentFailed: __, ...steps } = setupSteps(items);
  expect(steps).toEqual(expected);
});

test("the checks step lists what fails, then what warns, and neither the connection nor the webhook", () => {
  const { outstanding } = setupSteps([
    check("connection", "passed"),
    MONITOR_OFF,
    check("metadataSource", "passed"),
    RENAMING_ON,
    check("sceneFolders", "notRun"),
    check("callback", "failed", "notRegistered"),
  ]);

  expect(outstanding).toEqual([RENAMING_ON, MONITOR_OFF]);
});

test.each([
  { reading: "no reading, while no connection is stored", items: [], failed: false },
  {
    reading: "a connection that fails",
    items: [check("connection", "failed", "unreachable"), check("callback", "notRun")],
    failed: true,
  },
  {
    reading: "a webhook not registered, which is the next thing to do",
    items: [check("connection", "passed"), check("callback", "failed", "notRegistered")],
    failed: false,
  },
  {
    reading: "a webhook registration Cove could not read",
    items: [check("connection", "passed"), check("callback", "failed", "registrationUnreadable")],
    failed: true,
  },
  {
    reading: "a Whisparr with no root folder yet, which is the next thing to do",
    items: [
      check("connection", "passed"),
      check("callback", "passed"),
      check("rootFolders", "failed", "noRootFolders"),
    ],
    failed: false,
  },
  {
    reading: "a root folder no library path holds",
    items: [
      check("connection", "passed"),
      check("callback", "passed"),
      check("rootFolders", "failed", "rootNotInCoveLibrary"),
    ],
    failed: true,
  },
  {
    reading: "a later check that has not run",
    items: [
      check("connection", "passed"),
      check("callback", "passed"),
      check("renaming", "notRun"),
    ],
    failed: false,
  },
])("the current step is marked failed for $reading: $failed", ({ items, failed }) =>
  expect(setupSteps(items).currentFailed).toBe(failed),
);

test.each([
  { agreement: "nothingResolved", asked: true },
  { agreement: "moreThanOneResolved", asked: true },
  { agreement: "probeCouldNotBeRead", asked: false },
] as const)(
  "a root folder refused with $agreement asks for a path: $asked",
  ({ agreement, asked }) =>
    expect(
      needsAStatedPath([{ ...check("rootFolders", "failed", "rootNotInCoveLibrary"), agreement }]),
    ).toBe(asked),
);

test("a connection that fails names the stored address, as the connection test does", () =>
  expect(
    sentenceFor(check("connection", "failed", "unreachable"), "http://whisparr:6969", "stashDb"),
  ).toContain("http://whisparr:6969"));

test.each([
  ["stashDb" as const, "add StashDB with its API key", "https://stashdb.org/graphql."],
  ["thePornDb" as const, "add ThePornDB with its API key", "https://theporndb.net/graphql."],
  [
    null,
    "add a metadata server",
    "https://stashdb.org/graphql for StashDB, or https://theporndb.net/graphql for ThePornDB.",
  ],
])("a missing metadata server is the one of the source %s", (source, add, endpoint) =>
  expect(sentenceFor(check("metadataServer", "warning", "noMetadataServer"), "", source)).toBe(
    `Imports wait until you ${add} in Settings → Data Sources & Data → Metadata Servers. The endpoint is ${endpoint}`,
  ),
);

// Registering is how the webhook check comes to pass, so its own failure does not stop it.
test.each([
  { reading: "every check passed", setup: SETUP_READY, error: null, change: null, connect: null },
  {
    reading: "the webhook check failed",
    setup: setupFailing({ kind: "callback", reason: "notRegistered" }),
    error: null,
    change: "Unavailable until the Import webhook check passes.",
    connect: null,
  },
  {
    reading: "the connection check failed",
    setup: setupFailing({ kind: "connection", reason: "notConfigured" }),
    error: null,
    change: "Unavailable until the Whisparr connection check passes.",
    connect: "Unavailable until the Whisparr connection check passes.",
  },
  {
    reading: "no reading answered yet",
    setup: undefined,
    error: null,
    change: "Checking the Whisparr Sync setup",
    connect: "Checking the Whisparr Sync setup",
  },
  {
    reading: "a read failed after a ready answer",
    setup: SETUP_READY,
    error: new Error("no answer"),
    change: "Cove could not check the Whisparr Sync setup. Select Check again.",
    connect: "Cove could not check the Whisparr Sync setup. Select Check again.",
  },
])(
  "a control on the settings page states why it is unavailable: $reading",
  ({ setup, error, change, connect }) => {
    const state = setupStateOf(setup, error);

    expect(setupBlockReason(state)).toBe(change);
    expect(connectionBlockReason(state)).toBe(connect);
  },
);
