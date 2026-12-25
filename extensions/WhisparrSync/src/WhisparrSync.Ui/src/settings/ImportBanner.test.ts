// @vitest-environment jsdom
import { afterEach, expect, test, vi } from "vitest";
import { createElement } from "react";
import { cleanup, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { callsTo, jsonResponse, onRoute, resetHost } from "../common/lib/testHost";
import { lineFor, viewOf } from "../common/lib/testImportBanner";
import { withQueryClient } from "../common/lib/testQueryClient";
import type { AsyncRead } from "../common/ui/asyncRegionLogic";
import { ACTION_DID_NOT_REACH_WHISPARR, TRY_AGAIN, WAITING_FOR_WHISPARR } from "../common/ui/copy";
import type { ImportBannerView } from "../wire";
import {
  IMPORT_CAUSE_AMBIGUOUS,
  IMPORT_CAUSE_NOT_FOUND,
  IMPORT_CAUSE_UNREADABLE,
  IMPORT_DISMISS,
  IMPORT_DISMISS_CONFIRM,
  IMPORT_REPORT_UNREADABLE,
  IMPORT_TRIED_AGAIN_HELD,
  IMPORT_TRIED_AGAIN_REFUSED,
  IMPORT_TRY_AGAIN,
  IMPORT_BLOCK_HEADING,
  minutesAgo,
} from "./settingsCopy";
import { ImportBanner } from "./ImportBanner";
import { useImportBanner } from "./useImportBanner";

vi.mock("@cove/runtime/api", () => import("../common/lib/testHost"));

const ANSWERED: AsyncRead = { reading: false, failed: false, hasContent: true };
const STILL_READING: AsyncRead = { reading: true, failed: false, hasContent: false };

const NOW_MS = Date.parse("2026-08-31T09:00:00Z");
const WHISPARR_BASE = "http://whisparr:6969";

function show(read: AsyncRead, view: ImportBannerView | null) {
  const { container } = render(
    createElement(ImportBanner, {
      read,
      view,
      now: NOW_MS,
      whisparrBase: WHISPARR_BASE,
      onReread: () => undefined,
      onDismiss: () => undefined,
      dismissing: false,
      dismissFailed: false,
      onRetry: () => undefined,
      retryFailed: null,
      retrying: null,
      notTakenAgain: null,
    }),
  );
  return {
    blocks: [
      ...within(container).queryAllByRole("region", { name: IMPORT_BLOCK_HEADING }),
      ...within(container).queryAllByRole("alert"),
    ],
    rootLines: within(container).queryAllByRole("list"),
    text: container.textContent,
  };
}

afterEach(cleanup);

test("an answer with no roots puts nothing on the screen", () => {
  const view = show(ANSWERED, viewOf());

  expect(view.blocks.length).toBe(0);
  expect(view.text).toBe("");
});

test("a read that has not answered yet puts nothing on the screen", () => {
  const view = show(STILL_READING, null);

  expect(view.blocks.length).toBe(0);
  expect(view.text).toBe("");
});

test("a read that failed says so rather than reading as imports that all went through", () => {
  const view = show({ reading: false, failed: true, hasContent: false }, null);

  expect(view.blocks.length).toBe(1);
  expect(view.text).toContain(IMPORT_REPORT_UNREADABLE);
});

test("two roots produce ONE block holding one line each", () => {
  const view = show(
    ANSWERED,
    viewOf(lineFor("/whisparr-media", 4, 2), lineFor("/whisparr-elsewhere", 1, 1)),
  );

  expect(view.blocks.length).toBe(1);
  expect(view.rootLines.length).toBe(2);
  expect(view.text).toContain(IMPORT_BLOCK_HEADING);
  expect(view.text).toContain("/whisparr-media");
  expect(view.text).toContain("/whisparr-elsewhere");
});

test("each path names its own cause", () => {
  const view = show(
    ANSWERED,
    viewOf({
      root: "/whisparr-media",
      countSinceLastSuccess: 3,
      newestPaths: [
        { path: "/whisparr-media/a.mp4", cause: "notFoundUnderAnyRoot", canRetry: false },
        { path: "/whisparr-media/b.mp4", cause: "ambiguousCandidates", canRetry: false },
        { path: "/whisparr-media/c.mp4", cause: "unreadable", canRetry: false },
      ],
    }),
  );

  expect(view.text).toContain(IMPORT_CAUSE_NOT_FOUND);
  expect(view.text).toContain(IMPORT_CAUSE_AMBIGUOUS);
  expect(view.text).toContain(IMPORT_CAUSE_UNREADABLE);
});

test("only a file listed with its delivery offers Try again", () => {
  render(
    createElement(ImportBanner, {
      read: ANSWERED,
      view: viewOf({
        root: "/whisparr-media",
        countSinceLastSuccess: 2,
        newestPaths: [
          { path: "/whisparr-media/kept.mp4", cause: "notFoundUnderAnyRoot", canRetry: true },
          { path: "/whisparr-media/older.mp4", cause: "notFoundUnderAnyRoot", canRetry: false },
        ],
      }),
      now: NOW_MS,
      whisparrBase: WHISPARR_BASE,
      onReread: () => undefined,
      onDismiss: () => undefined,
      dismissing: false,
      dismissFailed: false,
      onRetry: () => undefined,
      retryFailed: null,
      retrying: null,
      notTakenAgain: null,
    }),
  );

  const [kept, older] = screen
    .getAllByRole("listitem")
    .filter((item) => item.textContent.startsWith("/whisparr-media/"));
  expect(
    within(kept).getByRole("button", { name: tryAgainFor("/whisparr-media/kept.mp4") }),
  ).toBeTruthy();
  expect(within(older).queryByRole("button", { name: /^Try again/ })).toBeNull();
});

test("while one file runs again, no file offers Try again", () => {
  render(
    createElement(ImportBanner, {
      read: ANSWERED,
      view: viewOf({
        root: "/whisparr-media",
        countSinceLastSuccess: 2,
        newestPaths: [
          { path: "/whisparr-media/a.mp4", cause: "notFoundUnderAnyRoot", canRetry: true },
          { path: "/whisparr-media/b.mp4", cause: "notFoundUnderAnyRoot", canRetry: true },
        ],
      }),
      now: NOW_MS,
      whisparrBase: WHISPARR_BASE,
      onReread: () => undefined,
      onDismiss: () => undefined,
      dismissing: false,
      dismissFailed: false,
      onRetry: () => undefined,
      retryFailed: null,
      retrying: { root: "/whisparr-media", path: "/whisparr-media/a.mp4" },
      notTakenAgain: null,
    }),
  );

  const buttons = screen.getAllByRole("button", { name: /^Try again/ });
  expect(buttons).toHaveLength(2);
  for (const button of buttons) {
    expect(button.getAttribute("aria-disabled")).toBe("true");
    expect(button.getAttribute("aria-label")).toContain(WAITING_FOR_WHISPARR);
  }
});

test("the count is the stored integer rather than the number of paths listed", () => {
  const view = show(ANSWERED, viewOf(lineFor("/whisparr-media", 412, 3)));

  expect(view.text).toContain("412");
});

test("a containment with no root refused at all still puts a block on the screen", () => {
  const view = show(ANSWERED, {
    roots: [],
    recordsContained: 3,
    lastContainedAtUtc: "2026-08-31T08:30:00Z",
  });

  expect(view.blocks.length).toBe(1);
  expect(view.rootLines.length).toBe(0);
  expect(view.text).toContain("3 earlier files");
  expect(view.text).toContain(minutesAgo(30));
  expect(view.text).toContain(IMPORT_BLOCK_HEADING);
});

test("a containment and a refused root share ONE block", () => {
  const view = show(ANSWERED, {
    roots: [lineFor("/whisparr-media", 4, 1)],
    recordsContained: 2,
    lastContainedAtUtc: null,
  });

  expect(view.blocks.length).toBe(1);
  expect(view.rootLines.length).toBe(1);
  expect(view.text).toContain(IMPORT_BLOCK_HEADING);
  expect(view.text).toContain("2 earlier files");
});

function ConnectedBanner() {
  const banner = useImportBanner();
  return createElement(ImportBanner, {
    read: banner.read,
    view: banner.view,
    now: NOW_MS,
    whisparrBase: WHISPARR_BASE,
    onReread: banner.reread,
    onDismiss: banner.dismiss,
    dismissing: banner.dismissing,
    dismissFailed: banner.dismissFailed,
    onRetry: banner.retry,
    retryFailed: banner.retryFailed,
    retrying: banner.retrying,
    notTakenAgain: banner.notTakenAgain,
  });
}

test("Dismiss all asks first, then clears what the server recorded and takes the block off the screen", async () => {
  resetHost();
  onRoute("GET", "import/banner", viewOf(lineFor("/whisparr-media", 2, 1)));
  onRoute("POST", "import/banner/dismiss", {
    roots: [],
    recordsContained: 0,
    lastContainedAtUtc: null,
  });
  const user = userEvent.setup();
  render(withQueryClient(createElement(ConnectedBanner)));

  await user.click(await screen.findByRole("button", { name: IMPORT_DISMISS }));
  const dialog = screen.getByRole("dialog", { name: IMPORT_DISMISS });
  expect(dialog.textContent).toContain(IMPORT_DISMISS_CONFIRM);
  expect(callsTo("POST", "import/banner/dismiss")).toHaveLength(0);
  await user.click(within(dialog).getByRole("button", { name: IMPORT_DISMISS }));

  await waitFor(() => {
    expect(screen.queryByRole("region", { name: IMPORT_BLOCK_HEADING })).toBeNull();
  });
  expect(callsTo("POST", "import/banner/dismiss").map((call) => call.body)).toEqual([
    viewOf(lineFor("/whisparr-media", 2, 1)),
  ]);
});

test("Cancel in front of Dismiss all clears nothing", async () => {
  resetHost();
  onRoute("GET", "import/banner", viewOf(lineFor("/whisparr-media", 2, 1)));
  const user = userEvent.setup();
  render(withQueryClient(createElement(ConnectedBanner)));

  await user.click(await screen.findByRole("button", { name: IMPORT_DISMISS }));
  await user.click(screen.getByRole("button", { name: "Cancel" }));

  expect(screen.queryByRole("dialog")).toBeNull();
  expect(screen.getByRole("region", { name: IMPORT_BLOCK_HEADING })).toBeTruthy();
  expect(callsTo("POST", "import/banner/dismiss")).toHaveLength(0);
});

const tryAgainFor = (path: string) => `${IMPORT_TRY_AGAIN} ${path}`;

// A sentence that names a place is split around its link, so it is matched on the whole line.
const sentence = (text: string) => (_: string, element: Element | null) =>
  element?.tagName === "SPAN" && element.textContent === text;

const RETRYABLE: ImportBannerView = viewOf({
  root: "/whisparr-media",
  countSinceLastSuccess: 1,
  newestPaths: [{ path: "/whisparr-media/a.mp4", cause: "notFoundUnderAnyRoot", canRetry: true }],
});

test("Try again names the file, and a file still refused says so on its line", async () => {
  resetHost();
  onRoute("GET", "import/banner", RETRYABLE);
  onRoute("POST", "import/banner/retry", { outcome: "refused", banner: RETRYABLE });
  const user = userEvent.setup();
  render(withQueryClient(createElement(ConnectedBanner)));

  await user.click(
    await screen.findByRole("button", { name: tryAgainFor("/whisparr-media/a.mp4") }),
  );

  expect(await screen.findByText(IMPORT_TRIED_AGAIN_REFUSED)).toBeTruthy();
  expect(callsTo("POST", "import/banner/retry").map((call) => call.body)).toEqual([
    { root: "/whisparr-media", path: "/whisparr-media/a.mp4" },
  ]);
});

test("a file refused again for a cause on another line shows the note on its new line", async () => {
  resetHost();
  onRoute(
    "GET",
    "import/banner",
    viewOf({
      root: "",
      countSinceLastSuccess: 1,
      newestPaths: [
        { path: "/whisparr-media/a.mp4", cause: "noWhisparrRootFolders", canRetry: true },
      ],
    }),
  );
  onRoute("POST", "import/banner/retry", { outcome: "refused", banner: RETRYABLE });
  const user = userEvent.setup();
  render(withQueryClient(createElement(ConnectedBanner)));

  await user.click(
    await screen.findByRole("button", { name: tryAgainFor("/whisparr-media/a.mp4") }),
  );

  const line = (await screen.findByText(IMPORT_TRIED_AGAIN_REFUSED)).closest("li");
  expect(line?.textContent).toContain(IMPORT_CAUSE_NOT_FOUND);
});

test("Try again that takes the file in takes its line off the screen", async () => {
  resetHost();
  onRoute("GET", "import/banner", RETRYABLE);
  onRoute("POST", "import/banner/retry", {
    outcome: "inLibrary",
    banner: { roots: [], recordsContained: 0, lastContainedAtUtc: null },
  });
  const user = userEvent.setup();
  render(withQueryClient(createElement(ConnectedBanner)));

  await user.click(
    await screen.findByRole("button", { name: tryAgainFor("/whisparr-media/a.mp4") }),
  );

  await waitFor(() => {
    expect(screen.queryByRole("region", { name: IMPORT_BLOCK_HEADING })).toBeNull();
  });
  expect(screen.queryByText(IMPORT_TRIED_AGAIN_REFUSED)).toBeNull();
});

test("a file held for a metadata server says so on its line", async () => {
  resetHost();
  onRoute("GET", "import/banner", RETRYABLE);
  onRoute("POST", "import/banner/retry", { outcome: "held", banner: RETRYABLE });
  const user = userEvent.setup();
  render(withQueryClient(createElement(ConnectedBanner)));

  await user.click(
    await screen.findByRole("button", { name: tryAgainFor("/whisparr-media/a.mp4") }),
  );

  expect(await screen.findByText(sentence(IMPORT_TRIED_AGAIN_HELD))).toBeTruthy();
  expect(screen.queryByText(IMPORT_TRIED_AGAIN_REFUSED)).toBeNull();
});

test("a dismiss that does not reach Cove says so on the block, and the block stays", async () => {
  resetHost();
  onRoute("GET", "import/banner", viewOf(lineFor("/whisparr-media", 2, 1)));
  onRoute("POST", "import/banner/dismiss", () => jsonResponse({}, 500));
  const user = userEvent.setup();
  render(withQueryClient(createElement(ConnectedBanner)));

  await user.click(await screen.findByRole("button", { name: IMPORT_DISMISS }));
  await user.click(
    within(screen.getByRole("dialog", { name: IMPORT_DISMISS })).getByRole("button", {
      name: IMPORT_DISMISS,
    }),
  );

  const block = screen.getByRole("region", { name: IMPORT_BLOCK_HEADING });
  expect(await within(block).findByText(ACTION_DID_NOT_REACH_WHISPARR)).toBeTruthy();
});

test("a block that could not be read offers Try again, which reads it again", async () => {
  resetHost();
  onRoute("GET", "import/banner", () => jsonResponse({}, 500));
  const user = userEvent.setup();
  render(withQueryClient(createElement(ConnectedBanner)));

  await user.click(await screen.findByRole("button", { name: TRY_AGAIN }));

  await waitFor(() => {
    expect(callsTo("GET", "import/banner")).toHaveLength(2);
  });
});
