// @vitest-environment jsdom
import { afterEach, beforeEach, expect, test, vi } from "vitest";
import { act, render, screen, waitFor, within } from "@testing-library/react";
import userEvent, { type UserEvent } from "@testing-library/user-event";
import { createTestQueryClient, withQueryClient } from "@cove-extensions/ui-shared/testQueryClient";

import { callsTo, errorAnswer, neverAnswers, onRoute } from "../../common/lib/testHost";
import {
  DOWNLOADS_ON,
  DOWNLOADS_PAUSED,
  NOTHING_WRITTEN,
  savedAs,
  setupFailing,
  STORED_SETTINGS,
} from "../../common/lib/testAnswers";
import { answerSettingsPage, answerSetup } from "../../common/lib/testSetup";
import type { DownloadsPauseOutcome, DownloadsPauseView, SetupFailureReason } from "../../wire";
import { WhisparrSyncPage } from "../WhisparrSyncPage";

beforeEach(() => {
  answerSettingsPage();
  onRoute("PUT", "settings", savedAs(STORED_SETTINGS));
});

afterEach(() => {
  vi.useRealTimers();
});

const NOT_READ: DownloadsPauseView = {
  ...DOWNLOADS_PAUSED,
  state: "notRead",
  readsNewReleases: null,
  searchesAutomatically: null,
  hasProwlarrIndexer: null,
  notReadBecause: "didNotReachWhisparr",
};

const NOT_COMPLETE: DownloadsPauseView = {
  ...DOWNLOADS_PAUSED,
  state: "partlyPaused",
  searchesAutomatically: true,
};

async function openPage(
  view: DownloadsPauseView,
  client = createTestQueryClient(),
): Promise<UserEvent> {
  onRoute("GET", "downloads/pause", view);
  render(withQueryClient(<WhisparrSyncPage />, client));
  await within(await screen.findByRole("region", { name: "Pause downloads" })).findByRole(
    "heading",
    { level: 4 },
  );
  return userEvent.setup();
}

const card = () => within(screen.getByRole("region", { name: "Pause downloads" }));
const status = () => card().getAllByRole("status")[0].textContent;
const message = () => card().getAllByRole("status")[1].textContent;
const buttons = () =>
  card()
    .queryAllByRole("button")
    .map((button) => button.textContent);

async function answerQuestion(user: UserEvent, name: string) {
  await user.click(within(screen.getByRole("dialog", { name })).getByRole("button", { name }));
}

const PROWLARR_LINE =
  'Prowlarr turns automatic search on again about every 6 hours. To stop that, set Sync Level to "Add and Remove Only" in Prowlarr\'s Settings → Apps.';

test.each<[string, DownloadsPauseView, string, string[]]>([
  [
    "both ways on",
    DOWNLOADS_ON,
    "Downloads are onWhisparr looks for new releases and searches automatically.",
    ["Pause downloads"],
  ],
  [
    "no automatic search",
    { ...DOWNLOADS_ON, searchesAutomatically: false },
    "Downloads are onAutomatic search is off in Whisparr's Settings → Indexers (opens in a new tab).",
    ["Pause downloads"],
  ],
  [
    "no new releases",
    { ...DOWNLOADS_ON, readsNewReleases: false },
    "Downloads are onLooking for new releases is off in Whisparr's Settings → Indexers (opens in a new tab).",
    ["Pause downloads"],
  ],
  [
    "a pause, also of a Whisparr that Prowlarr changes",
    { ...DOWNLOADS_PAUSED, hasProwlarrIndexer: true },
    "Paused since 14 Dec 2026Downloads that had already started continue.",
    ["Resume downloads"],
  ],
  [
    "a pause and everything on again",
    { ...NOT_COMPLETE, readsNewReleases: true },
    "The pause is not completeWhisparr may still start new downloads. Cove paused downloads on 14 Dec 2026, and Search in Cove stays off until you resume.",
    ["Pause again", "Resume downloads"],
  ],
  [
    "a pause and automatic search on, with an indexer from Prowlarr",
    { ...NOT_COMPLETE, hasProwlarrIndexer: true },
    `The pause is not completeWhisparr may still start new downloads. Cove paused downloads on 14 Dec 2026, and Search in Cove stays off until you resume.${PROWLARR_LINE}`,
    ["Pause again", "Resume downloads"],
  ],
  [
    "a pause and only new releases on, with an indexer from Prowlarr",
    {
      ...NOT_COMPLETE,
      readsNewReleases: true,
      searchesAutomatically: false,
      hasProwlarrIndexer: true,
    },
    "The pause is not completeWhisparr may still start new downloads. Cove paused downloads on 14 Dec 2026, and Search in Cove stays off until you resume.",
    ["Pause again", "Resume downloads"],
  ],
  [
    "both ways off without a pause",
    { ...DOWNLOADS_PAUSED, state: "offInWhisparr", pausedAtUtc: null },
    "Downloads are off in WhisparrTurn them on in Whisparr's Settings → Indexers (opens in a new tab).",
    [],
  ],
  [
    "a Whisparr without indexers",
    { ...DOWNLOADS_ON, state: "noIndexers", searchesAutomatically: false },
    "Whisparr has no indexersNothing can download until you add one in Whisparr's Settings → Indexers (opens in a new tab).",
    [],
  ],
  [
    "a Whisparr that does not answer",
    { ...NOT_READ, pausedAtUtc: null },
    "Cove could not reach WhisparrCove cannot tell if downloads are on or paused. Check that Whisparr is running.",
    ["Try again"],
  ],
  [
    "a Whisparr that does not answer during a pause",
    NOT_READ,
    "Cove could not reach WhisparrCove paused downloads on 14 Dec 2026, but cannot tell if they are still paused. Check that Whisparr is running.",
    ["Try again"],
  ],
  [
    "a Whisparr that refuses the read",
    { ...NOT_READ, pausedAtUtc: null, notReadBecause: "instanceRefused" },
    "Whisparr refused the requestCove cannot tell if downloads are on or paused. The reason is in Whisparr's System → Log Files (opens in a new tab).",
    ["Try again"],
  ],
  [
    "a Whisparr that refuses the read during a pause",
    { ...NOT_READ, notReadBecause: "instanceRefused" },
    "Whisparr refused the requestCove paused downloads on 14 Dec 2026, but cannot tell if they are still paused. The reason is in Whisparr's System → Log Files (opens in a new tab).",
    ["Try again"],
  ],
])("the card for %s", async (_, view, text, controls) => {
  await openPage(view);

  expect(status()).toBe(text);
  expect(buttons()).toEqual(controls);
});

test("a pause asks first, keeps the button busy, and then the card and the rest of the page show it", async () => {
  const user = await openPage(DOWNLOADS_ON);
  onRoute("POST", "downloads/pause", neverAnswers);

  await user.click(card().getByRole("button", { name: "Pause downloads" }));
  await user.click(screen.getByRole("button", { name: "Cancel" }));
  expect(callsTo("POST", "downloads/pause")).toEqual([]);

  await user.click(card().getByRole("button", { name: "Pause downloads" }));
  expect(screen.getByRole("dialog").textContent).toContain(
    "Whisparr stops looking for new releases and stops automatic searches, including for scenes you did not add from Cove.\n\nDownloads that have started continue, and everything stays monitored.",
  );
  await answerQuestion(user, "Pause downloads");

  const busy = card().getByRole("button", {
    name: "Pause downloads. Waiting for Whisparr.",
  });
  expect(busy.getAttribute("aria-disabled")).toBe("true");
  await user.click(busy);
  expect(callsTo("POST", "downloads/pause")).toHaveLength(1);
});

test("a resume of a pause that is not complete asks first, and puts the focus on the card, whose button went away", async () => {
  const user = await openPage(NOT_COMPLETE);
  onRoute("POST", "downloads/resume", { outcome: "done", pause: DOWNLOADS_ON });

  await user.click(card().getByRole("button", { name: "Resume downloads" }));
  await answerQuestion(user, "Resume downloads");

  await waitFor(() => expect(buttons()).toEqual(["Pause downloads"]));
  expect(message()).toBe("");
  expect(document.activeElement?.textContent).toContain("Downloads are on");
  expect(document.activeElement).not.toBe(document.body);
});

test("Pause again asks nothing first", async () => {
  const user = await openPage(NOT_COMPLETE);
  onRoute("POST", "downloads/pause", { outcome: "done", pause: DOWNLOADS_PAUSED });

  await user.click(card().getByRole("button", { name: "Pause again" }));

  await waitFor(() => expect(status()).toContain("Paused since 14 Dec 2026"));
  expect(document.activeElement).toBe(card().getByRole("button", { name: "Resume downloads" }));
});

test.each<[DownloadsPauseOutcome, DownloadsPauseView, string]>([
  [
    "refused",
    DOWNLOADS_ON,
    "Whisparr refused the change. The reason is in Whisparr's System → Log Files (opens in a new tab).",
  ],
  ["notAnswered", DOWNLOADS_ON, "Whisparr did not answer in time. This is its state now."],
  ["notStored", DOWNLOADS_ON, "Cove could not save the pause, so nothing was changed. Try again."],
  // The card says it.
  ["notAnswered", { ...NOT_READ, pausedAtUtc: null }, ""],
])("a pause that was %s says so under the buttons", async (outcome, pause, sentence) => {
  const user = await openPage(DOWNLOADS_ON);
  onRoute("GET", "downloads/pause", pause);
  onRoute("POST", "downloads/pause", { outcome, pause });

  await user.click(card().getByRole("button", { name: "Pause downloads" }));
  await answerQuestion(user, "Pause downloads");

  await waitFor(() => expect(card().queryByText("Waiting for Whisparr.")).toBeNull());
  await waitFor(() => expect(message()).toBe(sentence));
});

test("a pause whose answer was lost shows what Whisparr holds, and is not called a failure", async () => {
  const user = await openPage(DOWNLOADS_ON);
  onRoute("POST", "downloads/pause", errorAnswer(500));
  onRoute("GET", "downloads/pause", DOWNLOADS_PAUSED);

  await user.click(card().getByRole("button", { name: "Pause downloads" }));
  await answerQuestion(user, "Pause downloads");

  await waitFor(() => expect(status()).toContain("Paused since 14 Dec 2026"));
  expect(message()).toBe("");
});

test("a pause that Cove cannot read offers a new read", async () => {
  onRoute("GET", "downloads/pause", errorAnswer(500));
  render(withQueryClient(<WhisparrSyncPage />));
  const user = userEvent.setup();

  await screen.findByText("Cove cannot tell if downloads are on or paused");
  expect(status()).toBe("Cove cannot tell if downloads are on or paused");
  onRoute("GET", "downloads/pause", DOWNLOADS_ON);
  await user.click(card().getByRole("button", { name: "Try again" }));

  await waitFor(() => expect(status()).toContain("Downloads are on"));
});

const addressField = () => screen.getByLabelText("Whisparr address");

async function typeNewAddress(user: UserEvent) {
  await user.clear(addressField());
  await user.type(addressField(), "http://moved:6969");
  await user.type(screen.getByLabelText("API key"), "example-key");
}

function addressHelp() {
  const describedBy = addressField().getAttribute("aria-describedby");
  return document.getElementById(describedBy ?? "")?.textContent;
}

const RESUME_THE_OLD_ONE =
  "Downloads are paused. If this is another Whisparr, resume the old one first.";

test("during a pause a new address is saved at once, and the card drops what it read at the old one", async () => {
  const user = await openPage(DOWNLOADS_PAUSED);
  await user.click(screen.getByRole("button", { name: "Change Whisparr address and API key" }));
  expect(addressHelp()).toBe("The address Cove uses to reach Whisparr.");
  await typeNewAddress(user);
  expect(addressHelp()).toBe(RESUME_THE_OLD_ONE);

  onRoute("GET", "downloads/pause", neverAnswers);
  await user.click(screen.getByRole("button", { name: "Save changes" }));

  await waitFor(() => expect(screen.queryByText("Paused since 14 Dec 2026")).toBeNull());
  expect(callsTo("PUT", "settings").map((call) => call.body)).toEqual([
    {
      ...NOTHING_WRITTEN,
      connection: { address: "http://moved:6969", keyWrite: "replace", apiKey: "example-key" },
    },
  ]);
});

const NOT_CONNECTED: DownloadsPauseView = { ...NOT_READ, notReadBecause: "notConfigured" };

function failTheConnection(pause: DownloadsPauseView, reason: SetupFailureReason) {
  answerSetup(setupFailing({ kind: "connection", reason }));
  onRoute("GET", "downloads/pause", pause);
  render(withQueryClient(<WhisparrSyncPage />));
}

test("while the connection check fails, a pause stays on the page and can be read again", async () => {
  failTheConnection(NOT_CONNECTED, "versionTooOld");

  await screen.findByRole("heading", { name: "Cove cannot tell if downloads are on or paused" });
  expect(status()).toBe(
    "Cove cannot tell if downloads are on or pausedCove paused downloads on 14 Dec 2026.",
  );
  expect(buttons()).toEqual(["Try again"]);
});

const NO_KEY = {
  ...STORED_SETTINGS,
  connection: { ...STORED_SETTINGS.connection, keyIsSet: false },
};

test("once the stored key is cleared, another address can be connected during a pause", async () => {
  onRoute("GET", "settings", NO_KEY);
  const user = await openPage(NOT_CONNECTED);
  await typeNewAddress(user);

  expect(addressHelp()).toBe(RESUME_THE_OLD_ONE);
  onRoute("POST", "connection/test", neverAnswers);
  await user.click(screen.getByRole("button", { name: "Connect" }));
  expect(callsTo("POST", "connection/test").map((call) => call.body)).toEqual([
    { address: "http://moved:6969", apiKey: "example-key" },
  ]);
});

test.each<[string, DownloadsPauseView, number]>([
  ["is not asked again without a connection", NOT_CONNECTED, 1],
  ["is asked again while Whisparr does not answer", NOT_READ, 2],
])("the pause %s", async (_, view, reads) => {
  vi.useFakeTimers({ shouldAdvanceTime: true });
  onRoute("GET", "settings", NO_KEY);
  onRoute("GET", "downloads/pause", view);
  render(withQueryClient(<WhisparrSyncPage />));
  await screen.findByRole("region", { name: "Pause downloads" });

  await act(() => vi.advanceTimersByTimeAsync(6_000));

  expect(callsTo("GET", "downloads/pause")).toHaveLength(reads);
});

test("while the connection check fails without a pause, there is no card", async () => {
  failTheConnection({ ...NOT_READ, pausedAtUtc: null }, "unreachable");

  await screen.findByRole("heading", { name: "Whisparr Sync has stopped" });
  await waitFor(() => expect(callsTo("GET", "downloads/pause")).toHaveLength(1));
  await act(() => new Promise((resolve) => setTimeout(resolve, 0)));

  expect(screen.queryByRole("region", { name: "Pause downloads" })).toBeNull();
});
