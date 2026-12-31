// @vitest-environment jsdom
import { beforeEach, expect, test, vi } from "vitest";
import { act, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import {
  callsTo,
  errorAnswer,
  neverAnswers,
  onRoute,
  type RouteAnswer,
} from "../../common/lib/testHost";
import {
  FULL_ACCESS,
  SETUP_READY,
  setupFailing,
  STUCK_SCENE,
  stuckDownload,
} from "../../common/lib/testAnswers";
import { createSetupQueryClient } from "../../common/lib/testSetup";
import { withQueryClient } from "@cove-extensions/ui-shared/testQueryClient";
import {
  whisparrSyncCountStuckDownloadsQueryKey,
  whisparrSyncGetStuckDownloadsQueryKey,
  type AccessView,
  type SetupCheckView,
  type StuckDownload,
  type StuckImportResult,
  type StuckImportState,
} from "../../wire";
import { StuckDownloadsView } from "./StuckDownloadsView";

const IMPORT = "downloads/stuck/import";
const SENT: StuckImportResult = { outcome: "sent", refusal: "none", objection: null };
const OTHER = stuckDownload({
  downloadId: "B2",
  name: "Someone.Else.720p",
  scene: { ...STUCK_SCENE, id: 42, title: "Night Ferry" },
});

function listed(downloads: StuckDownload[], count: number | null = downloads.length): void {
  onRoute("GET", "downloads/stuck", { count, downloads });
}

function open(
  setup: SetupCheckView = SETUP_READY,
  access: AccessView = FULL_ACCESS,
  client = createSetupQueryClient(setup, access),
) {
  render(withQueryClient(<StuckDownloadsView whisparrBase="http://whisparr:6969/" />, client));
  return userEvent.setup();
}

const rowOf = (title: string) => screen.getByRole("listitem", { name: title });

const importButton = (title = STUCK_SCENE.title) =>
  screen.findByRole("button", { name: `Import ${title}` });

function answerImport(result: StuckImportResult, state: StuckImportState = "importing"): void {
  onRoute("POST", IMPORT, result);
  onRoute("GET", `${IMPORT}/41`, { state });
}

beforeEach(() => {
  listed([stuckDownload(), OTHER]);
});

test("a row shows the download beside the scene, and where to decide in Whisparr", async () => {
  open();
  await importButton();

  const row = rowOf(STUCK_SCENE.title);
  expect(row.textContent).toContain("Harbor.Lane.24.05.17.Mara.Quill.1080p");
  expect(row.textContent).toContain("Date 2024-05-17");
  expect(row.textContent).toContain("Studio Harbor Lane");
  expect(row.textContent).toContain("Performers Mara Quill");
  expect(within(row).getByText("Whisparr's reason: Manual Import required.")).toBeDefined();
  expect(
    within(row)
      .getByRole("link", { name: /^Whisparr's queue/ })
      .getAttribute("href"),
  ).toBe("http://whisparr:6969/activity/queue");
  expect(screen.getByText("2 waiting")).toBeDefined();
});

test("Import sends the scene the row showed, and the row says when the file is in", async () => {
  answerImport(SENT, "imported");
  const user = open();
  const button = await importButton();
  listed([OTHER]);

  await user.click(button);

  expect(await within(rowOf(STUCK_SCENE.title)).findByText("Imported")).toBeDefined();
  expect(callsTo("POST", IMPORT).map((call) => call.body)).toEqual([
    { downloadId: "A1", sceneId: 41 },
  ]);
  expect(await screen.findByText("1 waiting")).toBeDefined();
  expect(document.activeElement).toBe(rowOf(STUCK_SCENE.title));
  expect(screen.getAllByRole("listitem").map((row) => row.getAttribute("aria-label"))).toEqual([
    STUCK_SCENE.title,
    "Night Ferry",
  ]);
});

test("a running import is asked about until it ends", async () => {
  vi.useFakeTimers({ shouldAdvanceTime: true });
  answerImport(SENT);
  const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime });
  open();
  await user.click(await importButton());
  expect(await screen.findByText("Can take a minute")).toBeDefined();

  onRoute("GET", `${IMPORT}/41`, { state: "notRead" });
  await act(() => vi.advanceTimersByTimeAsync(2_000));
  expect(await screen.findByText("Whisparr does not answer")).toBeDefined();

  onRoute("GET", `${IMPORT}/41`, { state: "notImported" });
  await act(() => vi.advanceTimersByTimeAsync(2_000));
  expect(await screen.findByText("Whisparr did not import the file.")).toBeDefined();
  expect(await importButton()).toBeDefined();
  const asked = callsTo("GET", `${IMPORT}/41`).length;
  await act(() => vi.advanceTimersByTimeAsync(6_000));
  expect(callsTo("GET", `${IMPORT}/41`)).toHaveLength(asked);
});

test("a second press does not show the end of the first", async () => {
  answerImport(SENT, "notImported");
  const user = open();
  await user.click(await importButton());
  await screen.findByText("Whisparr did not import the file.");

  onRoute("GET", `${IMPORT}/41`, neverAnswers);
  await user.click(await importButton());

  expect(await screen.findByText("Can take a minute")).toBeDefined();
});

test.each<[StuckImportResult, string]>([
  [
    { outcome: "whisparrObjects", refusal: "none", objection: "Sample" },
    "Whisparr refused the file. Sample. Decide in Whisparr.",
  ],
  [
    { outcome: "whisparrObjects", refusal: "none", objection: null },
    "Whisparr refused the file. Decide in Whisparr.",
  ],
  [
    { outcome: "severalFiles", refusal: "none", objection: null },
    "The download has several files. Decide in Whisparr.",
  ],
  [
    { outcome: "sceneHasFile", refusal: "none", objection: null },
    "Whisparr already has a file for this scene. Decide in Whisparr.",
  ],
])("a refusal that a second press cannot change takes Import away: %j", async (result, text) => {
  onRoute("POST", IMPORT, result);
  const user = open();
  await user.click(await importButton());

  await waitFor(() => {
    expect(rowOf(STUCK_SCENE.title).textContent).toContain(text);
  });
  expect(within(rowOf(STUCK_SCENE.title)).queryByRole("button")).toBeNull();
  expect(within(rowOf(STUCK_SCENE.title)).getByRole("link", { name: /queue/ })).toBeDefined();
});

test.each<[string, RouteAnswer<"POST", typeof IMPORT>]>([
  ["the request failed", errorAnswer(500)],
  [
    "Whisparr could not read the file",
    { outcome: "fileNotRead", refusal: "none", objection: null },
  ],
])("the import can be sent again after %s", async (_, answer) => {
  onRoute("POST", IMPORT, answer);
  const user = open();
  await user.click(await importButton());

  await waitFor(() => {
    expect(within(rowOf(STUCK_SCENE.title)).getByRole("status").textContent).not.toBe("");
  });
  expect(await importButton()).toBeDefined();
});

test("a download that left Whisparr's list has no Import", async () => {
  onRoute("POST", IMPORT, { outcome: "noLongerWaiting", refusal: "none", objection: null });
  const user = open();
  const button = await importButton();
  listed([OTHER]);
  await user.click(button);

  expect(
    await within(rowOf(STUCK_SCENE.title)).findByText("This download left the list."),
  ).toBeDefined();
  expect(within(rowOf(STUCK_SCENE.title)).queryByRole("button")).toBeNull();
  expect(rowOf("Night Ferry")).toBeDefined();
});

test("an imported download counts no longer, also while Whisparr still lists it", async () => {
  answerImport(SENT, "imported");
  const user = open();
  await user.click(await importButton());

  expect(await screen.findByText("1 waiting")).toBeDefined();
  expect(within(rowOf(STUCK_SCENE.title)).getByText("Imported")).toBeDefined();
  expect(screen.getAllByRole("listitem")).toHaveLength(2);
});

test("the end of another import for the same scene is not the import of this download", async () => {
  answerImport({ ...SENT, outcome: "alreadyImporting" }, "imported");
  const user = open();
  await user.click(await importButton());

  const row = rowOf(STUCK_SCENE.title);
  await waitFor(() => {
    expect(row.textContent).toContain("Whisparr already has a file for this scene.");
  });
  expect(within(row).queryByText("Imported")).toBeNull();
  expect(screen.getByText("2 waiting")).toBeDefined();
});

test("a refused row says so when the user decided it in Whisparr", async () => {
  vi.useFakeTimers({ shouldAdvanceTime: true });
  onRoute("POST", IMPORT, { outcome: "severalFiles", refusal: "none", objection: null });
  const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime });
  open();
  await user.click(await importButton());
  await screen.findByText("The download has several files.");

  listed([OTHER]);
  await act(() => vi.advanceTimersByTimeAsync(10_000));

  expect(
    await within(rowOf(STUCK_SCENE.title)).findByText("This download left the list."),
  ).toBeDefined();
  expect(within(rowOf(STUCK_SCENE.title)).queryByRole("button")).toBeNull();
});

test("a failed import that Whisparr no longer lists has no Import", async () => {
  answerImport(SENT, "notImported");
  const user = open();
  const button = await importButton();
  listed([OTHER]);
  await user.click(button);
  await screen.findByText("1 waiting");

  expect(
    await within(rowOf(STUCK_SCENE.title)).findByText("This download left the list."),
  ).toBeDefined();
  expect(within(rowOf(STUCK_SCENE.title)).queryByRole("button")).toBeNull();
});

test("a poll moves no row, also when it fails", async () => {
  vi.useFakeTimers({ shouldAdvanceTime: true });
  open();
  await importButton("Night Ferry");
  const names = () => screen.getAllByRole("listitem").map((row) => row.getAttribute("aria-label"));

  listed([OTHER]);
  await act(() => vi.advanceTimersByTimeAsync(10_000));
  await screen.findByText("This download left the list.");
  expect(names()).toEqual([STUCK_SCENE.title, "Night Ferry"]);

  listed([], null);
  await act(() => vi.advanceTimersByTimeAsync(10_000));
  const notice = await screen.findByRole("heading", { name: "Cove could not read this list" });
  expect(names()).toEqual([STUCK_SCENE.title, "Night Ferry"]);
  expect(
    rowOf("Night Ferry").compareDocumentPosition(notice) & Node.DOCUMENT_POSITION_FOLLOWING,
  ).not.toBe(0);
});

test("a download whose scene changed shows the new one and asks to compare again", async () => {
  onRoute("POST", IMPORT, { outcome: "noLongerWaiting", refusal: "none", objection: null });
  const user = open();
  const button = await importButton();
  listed([stuckDownload({ scene: { ...STUCK_SCENE, id: 77, title: "Glass House" } }), OTHER]);
  await user.click(button);

  expect(await importButton("Glass House")).toBeDefined();
  expect(rowOf("Glass House").textContent).toContain(
    "This download changed in Whisparr. Compare it again.",
  );
});

test("a download without a scene, for no scene, or for a scene with a file, has no Import", async () => {
  listed([
    stuckDownload({ scene: null, mayImport: false }),
    stuckDownload({ downloadId: "C3", scene: null, isNotAScene: true, mayImport: false }),
    stuckDownload({
      downloadId: "B2",
      scene: { ...STUCK_SCENE, hasFile: true },
      mayImport: false,
    }),
  ]);
  open();

  expect(await screen.findByText("Whisparr does not know the scene")).toBeDefined();
  expect(screen.getByText("This download is not a scene. Decide in Whisparr.")).toBeDefined();
  expect(
    screen.getByText("Whisparr already has a file for this scene. Decide in Whisparr."),
  ).toBeDefined();
  expect(screen.queryByRole("button", { name: /^Import/ })).toBeNull();
});

test.each([
  [
    "the account may not change Whisparr",
    SETUP_READY,
    { ...FULL_ACCESS, canChangeWhisparr: false },
  ],
  [
    "the setup is not finished",
    setupFailing({ kind: "callback", reason: "notRegistered" }),
    FULL_ACCESS,
  ],
])("Import sends nothing while %s", async (_, setup, access) => {
  const user = open(setup, access);
  const button = await screen.findByRole("button", {
    name: new RegExp(`^Import ${STUCK_SCENE.title}`),
  });

  await user.click(button);

  expect(button.getAttribute("aria-disabled")).toBe("true");
  expect(callsTo("POST", IMPORT)).toEqual([]);
});

test("the count is taken from a read of this visit, not from a kept list", async () => {
  const client = createSetupQueryClient(SETUP_READY, FULL_ACCESS);
  const counted = () => client.getQueryData(whisparrSyncCountStuckDownloadsQueryKey());
  client.setQueryData(whisparrSyncGetStuckDownloadsQueryKey(), {
    count: 1,
    downloads: [stuckDownload()],
  });
  client.setQueryData(whisparrSyncCountStuckDownloadsQueryKey(), { count: 3 });
  listed([], null);
  const user = open(SETUP_READY, FULL_ACCESS, client);
  await screen.findByRole("heading", { name: "Cove could not read this list" });
  expect(counted()).toEqual({ count: 3 });

  listed([stuckDownload(), OTHER]);
  await user.click(screen.getByRole("button", { name: "Try again" }));
  await importButton("Night Ferry");
  expect(counted()).toEqual({ count: 2 });
});

test("a long list says that more follow", async () => {
  listed([stuckDownload(), OTHER], 1_430);
  open();

  expect(await screen.findByText("1,430 waiting, 2 shown")).toBeDefined();
  expect(document.body.textContent).toContain("More follow as these leave the list.");
});

test("an empty list does not say that nothing waits", async () => {
  listed([]);
  open();

  await screen.findByRole("heading", { name: "Downloads that need a decision" });
  expect(document.body.textContent).toContain(
    "It also reports none when it cannot reach its download program.",
  );
});

test("a list that Whisparr did not answer for can be read again", async () => {
  listed([], null);
  const user = open();
  await screen.findByRole("heading", { name: "Cove could not read this list" });
  expect(document.body.textContent).not.toContain("Whisparr reports no such download");

  listed([OTHER]);
  await user.click(screen.getByRole("button", { name: "Try again" }));

  expect(await importButton("Night Ferry")).toBeDefined();
  expect(screen.queryByRole("heading", { name: "Cove could not read this list" })).toBeNull();
});
