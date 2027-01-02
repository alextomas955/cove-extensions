// @vitest-environment jsdom
import { beforeEach, expect, test, vi } from "vitest";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { withQueryClient } from "@cove-extensions/ui-shared/testQueryClient";

import { callsTo, errorAnswer, neverAnswers, onRoute } from "../../common/lib/testHost";
import { bannerLineFor, bannerOf, STUCK_SCENE, stuckDownload } from "../../common/lib/testAnswers";
import { answerSetup, createSetupQueryClient } from "../../common/lib/testSetup";
import type { ImportRetryResult, StuckDownload } from "../../wire";
import { whisparrSyncGetStuckDownloadsQueryKey } from "../../wire/@tanstack/react-query.gen";
import { WaitingBar } from "./WaitingBar";
import { WaitingView } from "./WaitingView";

const DOWNLOADS = "Downloads that need a decision";
const FILES = "Cove did not import these files";

const listing = (...downloads: StuckDownload[]) => ({
  count: downloads.length,
  downloads,
  mayDeleteFiles: true,
});

beforeEach(() => {
  answerSetup();
});

function open(
  downloads: Parameters<typeof onRoute<"GET", "downloads/stuck">>[2],
  files: Parameters<typeof onRoute<"GET", "import/banner">>[2],
  isConnected = true,
) {
  onRoute("GET", "downloads/stuck", downloads);
  onRoute("GET", "import/banner", files);
  render(
    withQueryClient(
      <WaitingView whisparrBase="http://whisparr:6969" isConnected={isConnected} />,
      createSetupQueryClient(),
    ),
  );
  return userEvent.setup();
}

const links = () => screen.queryAllByRole("link", { name: /^(\d+|At least) / });

test("with both lists, a link for each goes to it", async () => {
  const scrolledTo: Element[] = [];
  Element.prototype.scrollIntoView = vi.fn(function (this: Element) {
    scrolledTo.push(this);
  });
  const user = open(listing(stuckDownload()), bannerOf(bannerLineFor("/media", 3, 2)));

  await waitFor(() => {
    expect(links().map((link) => link.textContent)).toEqual([
      "1 download",
      "At least 3 files not imported",
    ]);
  });
  await user.click(links()[1]);

  const files = screen.getByRole("region", { name: FILES });
  expect(scrolledTo).toEqual([files]);
  expect(document.activeElement).toBe(files);
});

test("with one list, only that list is drawn and no link", async () => {
  open(listing(), bannerOf(bannerLineFor("/media", 2, 2)));

  await screen.findByRole("region", { name: FILES });
  await waitFor(() => {
    expect(screen.queryByRole("region", { name: DOWNLOADS })).toBeNull();
  });
  expect(links()).toEqual([]);
});

test("files show while Whisparr has not answered for the downloads", async () => {
  open(neverAnswers, bannerOf(bannerLineFor("/media", 1, 1)));

  expect(await screen.findByRole("listitem", { name: "/media/0.mp4" })).toBeDefined();
  expect(
    within(screen.getByRole("region", { name: DOWNLOADS })).getByText("Loading…"),
  ).toBeDefined();
});

test.each([
  [
    DOWNLOADS,
    errorAnswer(500),
    bannerOf(bannerLineFor("/media", 1, 1)),
    "/media/0.mp4",
    () => {
      onRoute("GET", "downloads/stuck", listing(stuckDownload()));
    },
  ],
  [
    FILES,
    listing(stuckDownload()),
    errorAnswer(500),
    STUCK_SCENE.title,
    () => {
      onRoute("GET", "import/banner", bannerOf(bannerLineFor("/media", 1, 1)));
    },
  ],
] as const)(
  "%s: a list that was never read says so under its heading, and the other list still shows",
  async (title, downloads, files, other, answerNow) => {
    const user = open(downloads, files);

    const list = await screen.findByRole("region", { name: title });
    const focus = vi.spyOn(list, "focus");
    await within(list).findByRole("region", { name: "Cove could not read this list" });
    expect(await screen.findByRole("listitem", { name: other })).toBeDefined();
    expect(screen.queryByText("All done")).toBeNull();

    answerNow();
    await user.click(within(list).getByRole("button", { name: "Try again" }));

    expect(await within(list).findAllByRole("listitem")).not.toEqual([]);
    expect(within(list).queryByText("Cove could not read this list")).toBeNull();
    expect(document.activeElement).toBe(list);
    // The user can read the other list by then.
    expect(focus).toHaveBeenCalledExactlyOnceWith({ preventScroll: true });
  },
);

test("after the last one the page says so and offers the way back", async () => {
  onRoute("POST", "downloads/stuck/reject", { outcome: "rejected", refusal: "none" });
  onRoute("GET", "downloads/stuck/after-reject", { search: "searches", title: "x" });
  onRoute("POST", "import/banner/dismiss", bannerOf());
  const user = open(listing(stuckDownload()), bannerOf(bannerLineFor("/media", 1, 1)));

  await user.click(await screen.findByRole("button", { name: "Dismiss all files" }));
  await user.click(
    within(screen.getByRole("dialog")).getByRole("button", { name: "Dismiss all files" }),
  );
  await waitFor(() => {
    expect(screen.queryByRole("region", { name: FILES })).toBeNull();
  });
  expect(document.activeElement?.textContent).toContain("Waiting for you");
  expect(screen.queryByText("All done")).toBeNull();

  await user.click(screen.getByRole("button", { name: `Reject ${STUCK_SCENE.title}` }));
  await user.click(within(screen.getByRole("dialog")).getByRole("button", { name: "Reject" }));

  expect(await screen.findByText("All done")).toBeDefined();
  expect(screen.getAllByRole("button", { name: "Back to Whisparr Sync" })).toHaveLength(2);
  expect(screen.getByText("Rejected")).toBeDefined();
});

test("a file imported after the user went back leaves the count of the settings page too", async () => {
  const count = { downloads: 0, files: 1, hasUnlistedFiles: false };
  const file = {
    path: "/media/a.mp4",
    cause: "notFoundUnderAnyRoot",
    canRetry: true,
    hasSceneId: true,
  } as const;
  const answer = Promise.withResolvers<ImportRetryResult>();
  const client = createSetupQueryClient();
  onRoute("GET", "downloads/stuck", listing());
  onRoute(
    "GET",
    "import/banner",
    bannerOf({ root: "/media", countSinceLastSuccess: 1, newestPaths: [file] }),
  );
  onRoute("GET", "waiting/count", count);
  onRoute("POST", "import/banner/retry", () => answer.promise);
  const page = render(
    withQueryClient(<WaitingView whisparrBase="http://whisparr:6969" isConnected />, client),
  );
  await userEvent.setup().click(await screen.findByRole("button", { name: /^Try again/ }));

  page.unmount();
  render(withQueryClient(<WaitingBar isConnected />, client));
  await screen.findByRole("region", { name: "Waiting for you" });
  onRoute("GET", "waiting/count", { ...count, files: 0 });
  answer.resolve({ outcome: "inLibrary", banner: bannerOf() });

  await waitFor(() => {
    expect(screen.queryByRole("region", { name: "Waiting for you" })).toBeNull();
  });
});

test("the page is not done while Whisparr still imports the last download", async () => {
  onRoute("POST", "downloads/stuck/import", { outcome: "sent", refusal: "none", objection: null });
  onRoute("GET", "downloads/stuck/import/41", { state: "importing" });
  const client = createSetupQueryClient();
  onRoute("GET", "downloads/stuck", listing(stuckDownload()));
  onRoute("GET", "import/banner", bannerOf());
  render(withQueryClient(<WaitingView whisparrBase="http://whisparr:6969" isConnected />, client));
  const user = userEvent.setup();
  await user.click(await screen.findByRole("button", { name: `Import ${STUCK_SCENE.title}` }));
  await screen.findByText("Importing");

  // Whisparr takes the download off its list when the import starts.
  onRoute("GET", "downloads/stuck", listing());
  await client.refetchQueries();
  await waitFor(() => {
    expect(screen.queryByText("1 waiting")).toBeNull();
  });

  expect(screen.queryByText("All done")).toBeNull();
});

test("a file that Cove refuses after its import shows without a press", async () => {
  vi.useFakeTimers({ shouldAdvanceTime: true });
  open(listing(stuckDownload()), bannerOf());
  await screen.findByRole("region", { name: DOWNLOADS });

  onRoute("GET", "import/banner", bannerOf(bannerLineFor("/media", 1, 1)));
  await vi.advanceTimersByTimeAsync(10_000);

  expect(await screen.findByRole("listitem", { name: "/media/0.mp4" })).toBeDefined();
});

test("a page that opens with nothing to do explains the empty list of downloads", async () => {
  open(listing(), bannerOf());

  await waitFor(() => {
    expect(screen.getByRole("region", { name: DOWNLOADS }).textContent).toContain(
      "No download needs a decision, or Whisparr cannot reach its download client.",
    );
  });
  expect(screen.queryByText("All done")).toBeNull();
});

test("on the first run the page asks no Whisparr for downloads", async () => {
  open(listing(stuckDownload()), bannerOf(), false);

  expect(await screen.findByText("All done")).toBeDefined();
  expect(callsTo("GET", "downloads/stuck")).toEqual([]);
});

test("without a Whisparr, the downloads kept from an earlier visit are not shown", async () => {
  const client = createSetupQueryClient();
  client.setQueryData(whisparrSyncGetStuckDownloadsQueryKey(), listing(stuckDownload()));
  onRoute("GET", "import/banner", bannerOf());
  render(withQueryClient(<WaitingView whisparrBase="" isConnected={false} />, client));

  expect(await screen.findByText("All done")).toBeDefined();
  expect(screen.queryByText(STUCK_SCENE.title)).toBeNull();
});
