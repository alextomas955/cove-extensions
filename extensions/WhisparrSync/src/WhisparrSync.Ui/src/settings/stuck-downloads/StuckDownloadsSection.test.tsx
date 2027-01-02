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
  bannerOf,
  FULL_ACCESS,
  SETUP_READY,
  setupFailing,
  STUCK_SCENE,
  stuckDownload,
} from "../../common/lib/testAnswers";
import { answerSetup, createSetupQueryClient } from "../../common/lib/testSetup";
import { withQueryClient } from "@cove-extensions/ui-shared/testQueryClient";
import {
  whisparrSyncCountWaitingQueryKey,
  whisparrSyncGetStuckDownloadsQueryKey,
  type AccessView,
  type SetupCheckView,
  type StuckAfterReject,
  type StuckDownload,
  type StuckImportResult,
  type StuckImportState,
  type StuckRejectResult,
} from "../../wire";
import { WaitingView } from "../waiting/WaitingView";

const IMPORT = "downloads/stuck/import";
const SENT: StuckImportResult = { outcome: "sent", refusal: "none", objection: null };
const OTHER = stuckDownload({
  downloadId: "B2",
  name: "Someone.Else.720p",
  heldId: 42,
  scene: { ...STUCK_SCENE, id: 42, title: "Night Ferry" },
});
const REJECT = "downloads/stuck/reject";
const REJECT_AND_DELETE = "downloads/stuck/reject-and-delete";
const AFTER_REJECT = "downloads/stuck/after-reject";
const AFTER: StuckAfterReject = { search: "searches", title: STUCK_SCENE.title };
const REJECTED: StuckRejectResult = { outcome: "rejected", refusal: "none" };

function listed(
  downloads: StuckDownload[],
  count: number | null = downloads.length,
  mayDeleteFiles = true,
): void {
  onRoute("GET", "downloads/stuck", { count, downloads, mayDeleteFiles });
}

function open(
  setup: SetupCheckView = SETUP_READY,
  access: AccessView = FULL_ACCESS,
  client = createSetupQueryClient(setup, access),
) {
  answerSetup(setup);
  render(withQueryClient(<WaitingView whisparrBase="http://whisparr:6969/" isConnected />, client));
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
  onRoute("GET", AFTER_REJECT, AFTER);
  onRoute("GET", "import/banner", bannerOf());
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
  expect(within(row).queryByRole("link", { name: /queue/ })).toBeNull();
  expect(
    within(row)
      .getByRole("heading", { name: new RegExp(STUCK_SCENE.title) })
      .compareDocumentPosition(within(row).getByText("Download")) &
      Node.DOCUMENT_POSITION_FOLLOWING,
  ).not.toBe(0);
  expect(
    within(row)
      .getAllByRole("button")
      .map((button) => button.textContent),
  ).toEqual(["Import", "Reject"]);
  expect(screen.getByRole("link", { name: /^Whisparr's queue/ }).getAttribute("href")).toBe(
    "http://whisparr:6969/activity/queue",
  );
  expect(screen.getByText("2 waiting")).toBeDefined();
});

test("Import sends the scene the row showed, and the row says when the file is in", async () => {
  answerImport(SENT, "imported");
  const user = open();
  const button = await importButton();
  listed([OTHER]);

  await user.click(button);

  const imported = await within(rowOf(STUCK_SCENE.title)).findByText("Imported");
  const scene = within(rowOf(STUCK_SCENE.title)).getByRole("link", {
    name: new RegExp(STUCK_SCENE.title),
  });
  expect(scene.getAttribute("href")).toBe(STUCK_SCENE.url);
  expect(scene.compareDocumentPosition(imported) & Node.DOCUMENT_POSITION_FOLLOWING).not.toBe(0);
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
    "Whisparr refused the file. Sample.",
  ],
  [{ outcome: "whisparrObjects", refusal: "none", objection: null }, "Whisparr refused the file."],
  [
    { outcome: "severalFiles", refusal: "none", objection: null },
    "The download has several files.",
  ],
  [
    { outcome: "sceneHasFile", refusal: "none", objection: null },
    "Whisparr already has a file for this scene.",
  ],
])("a refusal that a second press cannot change takes Import away: %j", async (result, text) => {
  onRoute("POST", IMPORT, result);
  const user = open();
  await user.click(await importButton());

  await waitFor(() => {
    expect(rowOf(STUCK_SCENE.title).textContent).toContain(text);
  });
  const row = within(rowOf(STUCK_SCENE.title));
  expect(row.queryByRole("button", { name: /^Import/ })).toBeNull();
  expect(row.getByRole("button", { name: /^Reject/ })).toBeDefined();
  expect(row.getByRole("link", { name: /queue/ })).toBeDefined();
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
  const notice = await screen.findByRole("region", { name: "Cove could not refresh this" });
  expect(notice.textContent).toContain("These are the last values it read.");
  expect(names()).toEqual([STUCK_SCENE.title, "Night Ferry"]);
  expect(
    rowOf("Night Ferry").compareDocumentPosition(notice) & Node.DOCUMENT_POSITION_FOLLOWING,
  ).not.toBe(0);
});

test("a download whose scene changed shows the new one and asks to compare again", async () => {
  onRoute("POST", IMPORT, { outcome: "noLongerWaiting", refusal: "none", objection: null });
  const user = open();
  const button = await importButton();
  listed([
    stuckDownload({ heldId: 77, scene: { ...STUCK_SCENE, id: 77, title: "Glass House" } }),
    OTHER,
  ]);
  await user.click(button);

  expect(await importButton("Glass House")).toBeDefined();
  expect(rowOf("Glass House").textContent).toContain(
    "This download changed in Whisparr. Compare it again.",
  );
});

test("a download without a scene, for no scene, or for a scene with a file, has no Import", async () => {
  listed([
    stuckDownload({ heldId: null, scene: null, mayImport: false }),
    stuckDownload({
      downloadId: "C3",
      heldId: 50,
      scene: null,
      isNotAScene: true,
      mayImport: false,
    }),
    stuckDownload({
      downloadId: "B2",
      scene: { ...STUCK_SCENE, hasFile: true },
      mayImport: false,
    }),
  ]);
  open();

  expect(await screen.findByText("Whisparr does not know the scene.")).toBeDefined();
  expect(screen.getByText("This download is not a scene.")).toBeDefined();
  expect(screen.getByText("Whisparr already has a file for this scene.")).toBeDefined();
  expect(screen.queryByRole("button", { name: /^Import/ })).toBeNull();
  expect(screen.getAllByRole("button", { name: /^Reject/ })).toHaveLength(2);
});

async function pressReject(user: ReturnType<typeof open>, title = STUCK_SCENE.title) {
  await user.click(await screen.findByRole("button", { name: `Reject ${title}` }));
  return within(screen.getByRole("dialog", { name: "Reject download" }));
}

test.each([
  { ticked: false, route: REJECT, note: "File kept" },
  { ticked: true, route: REJECT_AND_DELETE, note: "File deleted" },
] as const)("a rejected download says what became of its file: $note", async (one) => {
  onRoute("POST", one.route, REJECTED);
  const user = open();
  const dialog = await pressReject(user);
  if (one.ticked) await user.click(dialog.getByRole("checkbox"));
  listed([OTHER]);
  await user.click(dialog.getByRole("button", { name: "Reject" }));

  const row = rowOf(STUCK_SCENE.title);
  expect(await within(row).findByText("Rejected")).toBeDefined();
  expect(within(row).getByText(one.note)).toBeDefined();
  expect(callsTo("POST", one.route).map((call) => call.body)).toEqual([
    { downloadId: "A1", heldId: 41 },
  ]);
  expect(await screen.findByText("1 waiting")).toBeDefined();
  expect(document.activeElement).toBe(row);
});

test("a rejected download counts no longer, also while Whisparr still lists it", async () => {
  onRoute("POST", REJECT, REJECTED);
  const user = open();
  await user.click((await pressReject(user)).getByRole("button", { name: "Reject" }));

  expect(await screen.findByText("1 waiting")).toBeDefined();
  expect(screen.getAllByRole("listitem")).toHaveLength(2);
});

test.each([
  ["searches", "It then searches for another release."],
  [
    "notMonitored",
    "The scene or movie is not monitored, so Whisparr does not search for another release.",
  ],
  [
    "notReleased",
    "Whisparr does not list the scene or movie as released yet, so it does not search for another release.",
  ],
  ["turnedOff", "The search for another release is turned off in Whisparr."],
  [
    "picked",
    "You picked this release yourself in Whisparr, so Whisparr does not search for another one.",
  ],
  [
    "noIndexer",
    "No indexer in Whisparr has automatic search on, so Whisparr does not search for another release.",
  ],
  ["unknown", "Cove could not read whether Whisparr then searches for another release."],
] as const)("the question says what Whisparr does next: %s", async (search, says) => {
  onRoute("GET", AFTER_REJECT, { search, title: "Glass House" });
  const dialog = await pressReject(open());

  expect(await dialog.findByText(says, { exact: false })).toBeDefined();
});

test("the question names the release, and the scene or movie it was downloaded for", async () => {
  onRoute("GET", AFTER_REJECT, { search: "searches", title: "Glass House" });
  await pressReject(open());
  await screen.findByText(/Downloaded for/);

  expect(screen.getByRole("dialog").textContent).toContain(
    "Release: Harbor.Lane.24.05.17.Mara.Quill.1080p\nDownloaded for: Glass House\n\nWhisparr blocks this release and does not download it again. It then searches for another release.\n\nThe download stays in your download client, and a torrent keeps seeding, unless you also delete it.",
  );
});

test("the question is there before Cove knows what Whisparr does next, and asks anew each time", async () => {
  onRoute("GET", AFTER_REJECT, neverAnswers);
  const user = open();
  const waiting = await pressReject(user);
  expect(
    waiting.getByText("Checking if Whisparr will search for another release.", { exact: false }),
  ).toBeDefined();
  expect(waiting.queryByText(/Downloaded for/)).toBeNull();
  await user.click(waiting.getByRole("button", { name: "Cancel" }));

  onRoute("GET", AFTER_REJECT, errorAnswer(500));
  const failed = await pressReject(user);
  expect(await failed.findByText("Cove could not read whether", { exact: false })).toBeDefined();
  await user.click(failed.getByRole("button", { name: "Cancel" }));

  onRoute("GET", AFTER_REJECT, AFTER);
  const answered = await pressReject(user);
  expect(await answered.findByText("It then searches", { exact: false })).toBeDefined();
});

test("the question closes when Whisparr takes the download for another scene", async () => {
  const client = createSetupQueryClient(SETUP_READY, FULL_ACCESS);
  const dialog = await pressReject(open(SETUP_READY, FULL_ACCESS, client));
  expect(dialog.getByRole("button", { name: "Reject" })).toBeDefined();

  listed([stuckDownload({ heldId: 77, scene: { ...STUCK_SCENE, id: 77, title: "Glass House" } })]);
  await act(() => client.refetchQueries());
  expect(await screen.findByRole("listitem", { name: "Glass House" })).toBeDefined();
  expect(screen.queryByRole("dialog")).toBeNull();

  listed([stuckDownload()]);
  await act(() => client.refetchQueries());
  expect(await screen.findByRole("listitem", { name: STUCK_SCENE.title })).toBeDefined();
  expect(screen.queryByRole("dialog")).toBeNull();
});

test("an account that may not delete files is not asked about the file", async () => {
  listed([stuckDownload()], 1, false);
  const user = open();

  expect((await pressReject(user)).queryByRole("checkbox")).toBeNull();
});

test("Cancel rejects nothing", async () => {
  const user = open();
  await user.click((await pressReject(user)).getByRole("button", { name: "Cancel" }));

  expect(screen.queryByRole("dialog")).toBeNull();
  expect(callsTo("POST", REJECT)).toEqual([]);
});

test.each<[RouteAnswer<"POST", typeof REJECT>, string]>([
  [errorAnswer(500), "Cove could not finish the change. Try again."],
  [
    { outcome: "notRejected", refusal: "instanceDidNotReportTheChange" },
    "Whisparr did not answer. Try again.",
  ],
  [
    { outcome: "importing", refusal: "none" },
    "Not rejected. Whisparr is importing a file for this scene now.",
  ],
  [
    { outcome: "noRecord", refusal: "none" },
    "Not rejected. Whisparr has no record of this release, so it cannot block it.",
  ],
  [
    { outcome: "noLongerWaiting", refusal: "none" },
    "This download changed in Whisparr. Compare it again.",
  ],
])("a download that was not rejected keeps its buttons: %j", async (answer, text) => {
  onRoute("POST", REJECT, answer);
  const user = open();
  await user.click((await pressReject(user)).getByRole("button", { name: "Reject" }));

  await waitFor(() => {
    expect(rowOf(STUCK_SCENE.title).textContent).toContain(text);
  });
  expect(await importButton()).toBeDefined();
  expect(screen.getByRole("button", { name: `Reject ${STUCK_SCENE.title}` })).toBeDefined();
});

test("the row shows the last press, whichever button it was", async () => {
  onRoute("POST", IMPORT, { outcome: "severalFiles", refusal: "none", objection: null });
  onRoute("POST", REJECT, { outcome: "importing", refusal: "none" });
  const user = open();
  await user.click(await importButton());
  await screen.findByText("The download has several files.");

  await user.click((await pressReject(user)).getByRole("button", { name: "Reject" }));
  await screen.findByText("Not rejected.");
  await user.click(await importButton());

  expect(await screen.findByText("The download has several files.")).toBeDefined();
  expect(screen.queryByText("Not rejected.")).toBeNull();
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
])("Import and Reject do nothing while %s", async (_, setup, access) => {
  const user = open(setup, access);
  for (const verb of ["Import", "Reject"]) {
    const button = await screen.findByRole("button", {
      name: new RegExp(`^${verb} ${STUCK_SCENE.title}`),
    });
    await user.click(button);
    expect(button.getAttribute("aria-disabled")).toBe("true");
  }

  expect(callsTo("POST", IMPORT)).toEqual([]);
  expect(screen.queryByRole("dialog")).toBeNull();
});

test("the count is taken from a read of this visit, not from a kept list", async () => {
  const client = createSetupQueryClient(SETUP_READY, FULL_ACCESS);
  const counted = () => client.getQueryData(whisparrSyncCountWaitingQueryKey());
  client.setQueryData(whisparrSyncGetStuckDownloadsQueryKey(), {
    count: 1,
    downloads: [stuckDownload()],
    mayDeleteFiles: true,
  });
  client.setQueryData(whisparrSyncCountWaitingQueryKey(), {
    downloads: 3,
    files: 1,
    hasUnlistedFiles: true,
  });
  listed([], null);
  const user = open(SETUP_READY, FULL_ACCESS, client);
  const notice = await screen.findByRole("region", { name: "Cove could not refresh this" });
  await waitFor(() => {
    expect(counted()).toEqual({ downloads: 3, files: 0, hasUnlistedFiles: false });
  });

  listed([stuckDownload(), OTHER]);
  await user.click(within(notice).getByRole("button", { name: "Try again" }));
  await importButton("Night Ferry");
  expect(counted()).toEqual({ downloads: 2, files: 0, hasUnlistedFiles: false });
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

  const list = await screen.findByRole("region", { name: "Downloads that need a decision" });
  await waitFor(() => {
    expect(list.textContent).toContain(
      "No download needs a decision, or Whisparr cannot reach its download client.",
    );
  });
});

test("a list that Whisparr did not answer for can be read again", async () => {
  listed([], null);
  const user = open();
  await screen.findByRole("heading", { name: "Cove could not read this list" });
  expect(document.body.textContent).not.toContain("No download needs a decision");

  listed([OTHER]);
  await user.click(screen.getByRole("button", { name: "Try again" }));

  expect(await importButton("Night Ferry")).toBeDefined();
  expect(screen.queryByRole("heading", { name: "Cove could not read this list" })).toBeNull();
});
