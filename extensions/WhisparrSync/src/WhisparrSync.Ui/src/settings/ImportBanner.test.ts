// @vitest-environment jsdom
import { afterEach, expect, test, vi } from "vitest";
import { createElement } from "react";
import { cleanup, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { callsTo, onRoute, resetHost } from "../common/lib/testHost";
import { lineFor, viewOf } from "../common/lib/testImportBanner";
import { withQueryClient } from "../common/lib/testQueryClient";
import type { AsyncRead } from "../common/ui/asyncRegionLogic";
import type { ImportBannerView } from "../wire";
import {
  IMPORT_CAUSE_AMBIGUOUS,
  IMPORT_CAUSE_NOT_FOUND,
  IMPORT_CAUSE_UNREADABLE,
  IMPORT_DISMISS,
  IMPORT_REPORT_UNREADABLE,
  IMPORT_BLOCK_HEADING,
  minutesAgo,
} from "./settingsCopy";
import { ImportBanner } from "./ImportBanner";
import { useImportBanner } from "./useImportBanner";

vi.mock("@cove/runtime/api", () => import("../common/lib/testHost"));

const ANSWERED: AsyncRead = { reading: false, failed: false, hasContent: true };
const STILL_READING: AsyncRead = { reading: true, failed: false, hasContent: false };

const NOW_MS = Date.parse("2026-08-31T09:00:00Z");

function show(read: AsyncRead, view: ImportBannerView | null) {
  const { container } = render(
    createElement(ImportBanner, {
      read,
      view,
      now: NOW_MS,
      onDismiss: () => undefined,
      dismissing: false,
    }),
  );
  return {
    blocks: within(container).queryAllByRole("alert"),
    rootLines: container.querySelectorAll('[role="alert"] > ul > li'),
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
        { path: "/whisparr-media/a.mp4", cause: "notFoundUnderAnyRoot" },
        { path: "/whisparr-media/b.mp4", cause: "ambiguousCandidates" },
        { path: "/whisparr-media/c.mp4", cause: "unreadable" },
      ],
    }),
  );

  expect(view.text).toContain(IMPORT_CAUSE_NOT_FOUND);
  expect(view.text).toContain(IMPORT_CAUSE_AMBIGUOUS);
  expect(view.text).toContain(IMPORT_CAUSE_UNREADABLE);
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
  expect(view.text).toContain("3 files");
  expect(view.text).toContain(minutesAgo(30));
  // The heading belongs to the root list, and there is no root list here.
  expect(view.text).not.toContain(IMPORT_BLOCK_HEADING);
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
  expect(view.text).toContain("2 files");
});

function ConnectedBanner() {
  const banner = useImportBanner();
  return createElement(ImportBanner, {
    read: banner.read,
    view: banner.view,
    now: NOW_MS,
    onDismiss: banner.dismiss,
    dismissing: banner.dismissing,
  });
}

test("Dismiss clears what the server recorded and takes the block off the screen", async () => {
  resetHost();
  onRoute("GET", "import/banner", viewOf(lineFor("/whisparr-media", 2, 1)));
  onRoute("DELETE", "import/banner", { roots: [], recordsContained: 0, lastContainedAtUtc: null });
  const user = userEvent.setup();
  render(withQueryClient(createElement(ConnectedBanner)));

  await user.click(await screen.findByRole("button", { name: IMPORT_DISMISS }));

  await waitFor(() => {
    expect(screen.queryByRole("alert")).toBeNull();
  });
  expect(callsTo("DELETE", "import/banner")).toHaveLength(1);
});
