// @vitest-environment jsdom
import { beforeEach, describe, expect, test, vi } from "vitest";
import { act, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { callsTo, errorAnswer, neverAnswers, onRoute } from "../common/lib/testHost";
import {
  foundRelease,
  foundReleases,
  noReleases,
  permissionDenial,
  refusal,
  sceneDownload,
  setupFailing,
  setupIncomplete,
} from "../common/lib/testAnswers";
import { answerSetup, createSetupQueryClient } from "../common/lib/testSetup";
import type { FoundReleasesView, RefusalKind, ReleaseDownloadResult } from "../wire";
import { mount, view } from "./testSceneTab";

const FIND = "scene/1/find-releases";
const RELEASES = "scene/1/releases";
const DOWNLOAD = "scene/1/download-release";

const LIKELY = foundRelease({
  id: 7,
  title: "Northwind.Films.24.03.05.Ines.Falkner.Paper.Boats.1080p-HARBOUR",
  match: "likely",
  facts: ["matchedByWhisparr", "title", "studio", "performer", "date"],
  rejections: [],
});

const POSSIBLE = foundRelease({
  id: 8,
  title: "Northwind.Films.24.03.12.Ines.Falkner.Paper.Boats.2160p-TIDE",
  match: "possible",
  facts: ["title", "studio"],
  otherDate: "24.03.12",
  rejections: ["WEBDL-2160p is not wanted in profile", "Wrong movie"],
  fromUsenet: true,
  seeders: null,
  leechers: null,
});

const OTHER = foundRelease({ id: 9 });

/** What the server holds for the scene. A test changes it as a search or a download goes on. */
let held: FoundReleasesView;

const dialog = () => screen.getByRole("dialog", { name: "Choose a release" });
const button = (name: string | RegExp) => within(dialog()).getByRole("button", { name });
const searches = () => callsTo("POST", FIND).length;
const reads = () => callsTo("GET", RELEASES).length;
const row = (title: string) =>
  within(dialog())
    .getAllByRole("listitem")
    .find((item) => within(item).queryByRole("heading", { name: title }) !== null)!;

function user() {
  return userEvent.setup({ advanceTimers: (ms) => vi.advanceTimersByTimeAsync(ms) });
}

async function open(overrides: Parameters<typeof view>[0] = {}) {
  await mount(view(overrides));
  await user().click(screen.getByRole("button", { name: /^Choose a release/ }));
  return within(await screen.findByRole("dialog", { name: "Choose a release" }));
}

async function pick(title: string) {
  await user().click(button(`Download ${title}`));
  return within(screen.getByRole("dialog", { name: /^Download / }));
}

async function pickAndConfirm(title: string) {
  const question = await pick(title);
  await user().click(question.getByRole("button", { name: /^Download/ }));
}

function answerDownload(answer: Partial<ReleaseDownloadResult>): void {
  onRoute("POST", DOWNLOAD, { outcome: "refused", refusal: "none", reason: null, ...answer });
}

beforeEach(() => {
  vi.useFakeTimers({ shouldAdvanceTime: true });
  held = noReleases("none");
  answerSetup();
  onRoute("GET", RELEASES, () => held);
  onRoute("POST", FIND, () => {
    held = noReleases("searching");
    return { refusal: refusal("none") };
  });
});

describe("the search", () => {
  test("opening the dialog searches once, follows the search and shows what it found", async () => {
    const shown = await open();

    expect(
      await shown.findByText("Whisparr is asking your indexers for releases", { selector: "h3" }),
    ).toBeDefined();
    held = foundReleases({ releases: [LIKELY, POSSIBLE, OTHER] });
    await act(() => vi.advanceTimersByTimeAsync(2_000));
    expect(await shown.findByRole("heading", { name: "Likely match 1" })).toBeDefined();
    expect(shown.getByRole("heading", { name: "Possible match 1" })).toBeDefined();
    expect(
      shown.getByText("3 releases, found just now. Cove keeps this list for up to 25 minutes."),
    ).toBeDefined();
    expect(
      shown.getByText("Whisparr found 3 releases. 1 likely match and 1 possible match."),
    ).toBeDefined();
    expect(searches()).toBe(1);
  });

  test("the scene is shown with what the page of a release can be compared with", async () => {
    const found = foundReleases({
      releases: [{ ...LIKELY, pageUrl: "https://tracker.example/torrent/12" }],
    });
    held = {
      ...found,
      scene: {
        ...found.scene!,
        hasFile: true,
        fileQuality: "WEBDL-720p",
        fileSizeBytes: 1_288_490_189,
        coverUrl: "https://pictures.example/paper-boats.jpg",
        minutes: 29,
      },
    };
    const shown = await open();

    const link = await shown.findByRole("link", { name: "Open Paper Boats at StashDB" });
    expect(link.getAttribute("href")).toBe("https://stashdb.org/scenes/paper-boats");
    expect(shown.getByAltText("Paper Boats").getAttribute("src")).toBe(
      "https://pictures.example/paper-boats.jpg",
    );
    for (const text of [
      "Northwind Films",
      "5 Mar 2024",
      "29 minutes",
      "Ines Falkner, Theo Brandt",
      "WEBDL-720p, 1.2 GB",
      "To check a release, open its page and compare the pictures and the length with this scene.",
    ]) {
      expect(shown.getByText(text)).toBeDefined();
    }
  });

  test("without a page to open, the dialog does not tell the user to open one", async () => {
    const found = foundReleases({ releases: [LIKELY] });
    held = { ...found, scene: { ...found.scene!, minutes: 29 } };
    const shown = await open();

    expect(await shown.findByText("29 minutes")).toBeDefined();
    expect(shown.queryByText(/^To check a release/)).toBeNull();
    expect(shown.queryByText("You have:")).toBeNull();
  });

  test("a list that is there is shown without a new search", async () => {
    held = foundReleases({ releases: [LIKELY] });
    const shown = await open();

    expect(await shown.findByRole("heading", { name: LIKELY.title })).toBeDefined();
    expect(searches()).toBe(0);
  });

  test("a search that waits behind other jobs says so", async () => {
    held = noReleases("waiting");
    const shown = await open();

    expect(
      await shown.findByText("The search waits for other jobs in Cove", { selector: "h3" }),
    ).toBeDefined();
    expect(searches()).toBe(0);
  });

  test("after the dialog is closed the control says that Whisparr still searches, until it ends", async () => {
    const shown = await open();
    await shown.findByText("Whisparr is asking your indexers for releases", { selector: "h3" });
    await user().keyboard("{Escape}");

    const waiting = screen.getByRole("button", {
      name: "Choose a release for this scene. Whisparr is still searching.",
    });
    expect(document.activeElement).toBe(waiting);

    held = foundReleases({ releases: [LIKELY] });
    await act(() => vi.advanceTimersByTimeAsync(5_000));
    expect(screen.getByRole("button", { name: "Choose a release" })).toBeDefined();

    const before = reads();
    await act(() => vi.advanceTimersByTimeAsync(20_000));
    expect(reads()).toBe(before);
  });

  test.each([
    ["stopped", "The search was stopped"],
    ["none", "Cove no longer has this list"],
  ] as const)(
    "a list that goes to %s while it is open offers a new search",
    async (stage, title) => {
      held = foundReleases({ releases: [LIKELY] });
      const shown = await open();
      await shown.findByRole("heading", { name: LIKELY.title });

      held = noReleases(stage);
      await act(() => vi.advanceTimersByTimeAsync(60_000));
      expect(await shown.findByRole("heading", { name: title })).toBeDefined();
      expect(searches()).toBe(0);

      await user().click(button("Search again"));
      expect(
        await shown.findByText("Whisparr is asking your indexers for releases", { selector: "h3" }),
      ).toBeDefined();
      expect(dialog().contains(document.activeElement)).toBe(true);
    },
  );

  test("a search that Cove no longer answers for says so, and goes on once Cove answers", async () => {
    const shown = await open();
    await shown.findByText("Whisparr is asking your indexers for releases", { selector: "h3" });

    onRoute("GET", RELEASES, () => {
      throw new TypeError("Failed to fetch");
    });
    await act(() => vi.advanceTimersByTimeAsync(20_000));
    expect(await shown.findByRole("region", { name: "Cove did not answer" })).toBeDefined();
    expect(button("Search again")).toBeDefined();

    held = foundReleases({ releases: [LIKELY] });
    onRoute("GET", RELEASES, () => held);
    await act(() => vi.advanceTimersByTimeAsync(20_000));
    expect(await shown.findByRole("heading", { name: LIKELY.title })).toBeDefined();
    expect(searches()).toBe(1);
  });

  test("Search again replaces the list, also where a read of the old one is on its way", async () => {
    held = foundReleases({ releases: [LIKELY] });
    const shown = await open();
    await shown.findByRole("heading", { name: LIKELY.title });
    const late = Promise.withResolvers<FoundReleasesView>();
    onRoute("GET", RELEASES, () => late.promise);
    await act(() => vi.advanceTimersByTimeAsync(60_000));

    onRoute("GET", RELEASES, () => held);
    await user().click(button("Search again"));
    await shown.findByText("Whisparr is asking your indexers for releases", { selector: "h3" });
    await act(async () => {
      late.resolve(foundReleases({ releases: [LIKELY] }));
      await late.promise;
    });
    expect(shown.queryByRole("heading", { name: LIKELY.title })).toBeNull();
  });

  test("no release, and none that fits, are two different answers", async () => {
    held = foundReleases();
    const shown = await open();
    expect(await shown.findByRole("heading", { name: "Whisparr found no release" })).toBeDefined();
    expect(shown.getByText("Searched just now.")).toBeDefined();

    held = foundReleases({ searchId: "search-2", releases: [OTHER] });
    await act(() => vi.advanceTimersByTimeAsync(60_000));
    expect(
      await shown.findByRole("heading", { name: "No release looks like this scene" }),
    ).toBeDefined();
    expect(shown.queryByRole("heading", { name: OTHER.title })).toBeNull();
    await user().click(button("Show 1 other release"));
    expect(shown.getByRole("heading", { name: OTHER.title })).toBeDefined();
    expect(button("Hide 1 other release").getAttribute("aria-expanded")).toBe("true");
  });

  test("an indexer that allows no search by hand is named as the reason", async () => {
    held = foundReleases({ noIndexerToAsk: true });
    const shown = await open();

    expect(
      await shown.findByRole("region", { name: "No indexer allows a search by hand" }),
    ).toBeDefined();
    expect(shown.queryByRole("heading", { name: "Whisparr found no release" })).toBeNull();
  });

  test.each<[RefusalKind, string, string | null]>([
    ["didNotReachWhisparr", "Whisparr did not answer", "Search again"],
    ["downloadsPaused", "Nothing was searched, because downloads are paused", null],
    ["whisparrHasNoEntryForScene", "This scene is no longer in Whisparr", null],
    ["sceneIsExcluded", "This scene is on Whisparr's exclusion list", "Remove exclusion"],
    ["instanceRefused", "Whisparr refused the request", "Search again"],
  ])("a search refused for %s says why", async (kind, title, offers) => {
    onRoute("POST", FIND, { refusal: refusal(kind) });
    const shown = await open();

    const box = within(await shown.findByRole("region", { name: title }));
    expect(box.queryAllByRole("button").map((each) => each.textContent)).toEqual(
      offers === null ? [] : [offers],
    );
  });

  test("a search that fails later in its job says the same as one that is refused at once", async () => {
    const shown = await open();
    await shown.findByText("Whisparr is asking your indexers for releases", { selector: "h3" });

    held = { ...noReleases("failed"), refusal: "didNotReachWhisparr" };
    await act(() => vi.advanceTimersByTimeAsync(2_000));
    expect(await shown.findByRole("region", { name: "Whisparr did not answer" })).toBeDefined();
    held = noReleases("failed");
    await act(() => vi.advanceTimersByTimeAsync(60_000));
    expect(
      await shown.findByRole("region", { name: "The job stopped before it finished" }),
    ).toBeDefined();
  });

  test("Remove exclusion removes it and then searches", async () => {
    onRoute("POST", FIND, { refusal: refusal("sceneIsExcluded") });
    onRoute("POST", "scene/1/remove-exclusion", () => {
      onRoute("POST", FIND, () => {
        held = foundReleases({ releases: [LIKELY] });
        return { refusal: refusal("none") };
      });
      return { refusal: refusal("none") };
    });
    const shown = await open();
    await shown.findByRole("region", { name: "This scene is on Whisparr's exclusion list" });

    await user().click(button("Remove exclusion"));
    expect(await shown.findByRole("heading", { name: LIKELY.title })).toBeDefined();
  });

  test.each([
    ["nothing", () => errorAnswer(502), "Cove did not answer"],
    [
      "a failed setup check",
      () => errorAnswer(409, setupIncomplete("Root folder")),
      "Whisparr Sync setup is not finished",
    ],
    [
      "a missing permission",
      () => errorAnswer(403, permissionDenial("com.alextomas955.whisparrsync.use")),
      "Your Cove account cannot change Whisparr",
    ],
  ])("a press that Cove answers with %s says so", async (_answer, answer, title) => {
    onRoute("POST", FIND, answer());
    onRoute("GET", "access", neverAnswers);
    const shown = await open();

    expect(await shown.findByRole("region", { name: title })).toBeDefined();
  });
});

describe("one release", () => {
  beforeEach(() => {
    held = foundReleases({ releases: [LIKELY, POSSIBLE, OTHER] });
  });

  test("states why it fits beside Whisparr's own reasons", async () => {
    const shown = await open();
    await shown.findByRole("heading", { name: LIKELY.title });

    const likely = within(row(LIKELY.title));
    expect(likely.getByText("Whisparr matched it to this scene")).toBeDefined();
    expect(likely.getByText("Same title, studio, performer and date")).toBeDefined();
    expect(likely.getByText("Whisparr accepts this release.")).toBeDefined();
    expect(likely.getByText("1.4 GB")).toBeDefined();
    expect(likely.getByText("24 seeders, 3 leechers")).toBeDefined();

    const possible = within(row(POSSIBLE.title));
    expect(possible.getByText("Other date, 24.03.12")).toBeDefined();
    expect(possible.getByText("Usenet")).toBeDefined();
    expect(possible.getByText("WEBDL-2160p is not wanted in profile")).toBeDefined();
    expect(possible.getByText("Wrong movie")).toBeDefined();
  });

  test("leads to its page at the indexer, and says that it was downloaded before", async () => {
    held = foundReleases({
      releases: [
        { ...LIKELY, pageUrl: "https://tracker.example/torrent/12" },
        { ...OTHER, downloadedAt: "2026-12-03T12:00:00Z", downloadFailed: true },
      ],
    });
    const shown = await open();
    await shown.findByRole("heading", { name: LIKELY.title });
    await user().click(button("Show 1 other release"));

    const page = within(row(LIKELY.title)).getByRole("link", {
      name: `Open at Lantern Index: ${LIKELY.title}`,
    });
    expect(page.getAttribute("href")).toBe("https://tracker.example/torrent/12");
    expect(page.getAttribute("rel")).toBe("noreferrer");
    const other = within(row(OTHER.title));
    expect(other.queryByRole("link")).toBeNull();
    expect(other.getByText("Lantern Index")).toBeDefined();
    expect(
      other.getByText("Whisparr already downloaded this on 3 Dec 2026. That download failed."),
    ).toBeDefined();
    expect(within(row(LIKELY.title)).queryByText(/already downloaded/)).toBeNull();
  });

  test("nothing is sent before the question is answered, and Cancel sends nothing", async () => {
    await open();
    const question = await pick(LIKELY.title);
    expect(callsTo("POST", DOWNLOAD)).toEqual([]);

    await user().click(question.getByRole("button", { name: "Cancel" }));
    expect(callsTo("POST", DOWNLOAD)).toEqual([]);
    expect(dialog()).toBeDefined();
  });

  test("a release that is sent says so, keeps the focus, and is not offered again", async () => {
    onRoute("POST", DOWNLOAD, () => {
      held = foundReleases({ releases: [{ ...LIKELY, sending: "sent" }, POSSIBLE, OTHER] });
      return { outcome: "sent", refusal: "none", reason: null };
    });
    const shown = await open();
    await shown.findByRole("heading", { name: LIKELY.title });
    await pickAndConfirm(LIKELY.title);

    const sent = within(row(LIKELY.title));
    expect(
      await sent.findByText(
        "Whisparr gave it to the download client. The Whisparr tab shows the progress.",
      ),
    ).toBeDefined();
    expect(sent.queryByRole("button")).toBeNull();
    expect(row(LIKELY.title).contains(document.activeElement)).toBe(true);
    expect(callsTo("POST", DOWNLOAD).map(({ body }) => body)).toEqual([
      { searchId: "search-1", releaseId: 7 },
    ]);
    expect(button(`Download ${POSSIBLE.title}`).getAttribute("aria-disabled")).toBeNull();
  });

  test("while Whisparr answers, only that release waits", async () => {
    onRoute("POST", DOWNLOAD, neverAnswers);
    held = foundReleases({ releases: [LIKELY, POSSIBLE] });
    await open();
    await pickAndConfirm(LIKELY.title);

    expect(
      button(`Download ${LIKELY.title}. Cove is waiting for Whisparr.`).getAttribute(
        "aria-disabled",
      ),
    ).toBe("true");
    expect(button(`Download ${POSSIBLE.title}`).getAttribute("aria-disabled")).toBeNull();
  });

  test.each<[string, Partial<ReleaseDownloadResult>, string[]]>([
    [
      "a release that is in the download client",
      {
        outcome: "couldNotBeSent",
        reason:
          "Getting release from indexer failed: QBittorrent rejected the torrent file due to a conflict",
      },
      [
        "Whisparr could not send this release to the download client. It can be there already. If it is not, choose another release.",
        "Whisparr's reason: Getting release from indexer failed: QBittorrent rejected the torrent file due to a conflict",
      ],
    ],
    [
      "the download client",
      { outcome: "downloadClientDidNotTakeIt", reason: "Failed to connect to qBittorrent" },
      [
        "Not downloaded. No download client took this release. Check Whisparr's Settings → Download Clients.",
        "Whisparr's reason: Failed to connect to qBittorrent",
      ],
    ],
    [
      "a pause",
      { refusal: "downloadsPaused" },
      [
        "Not downloaded, because downloads are paused. Resume them in Settings → Extensions → Whisparr Sync.",
      ],
    ],
    [
      "the exclusion list",
      { refusal: "sceneIsExcluded" },
      [
        "Not downloaded. This scene is on Whisparr's exclusion list. Remove the exclusion, then try again.",
      ],
    ],
    [
      "a Whisparr that cannot be reached",
      { refusal: "didNotReachWhisparr" },
      ["Not downloaded. Cove could not reach Whisparr. Check that Whisparr is running."],
    ],
    [
      "Whisparr",
      { refusal: "instanceRefused", reason: null },
      [
        "Not downloaded. Whisparr refused the download. Choose another release, or try again later.",
      ],
    ],
    [
      "no answer",
      { outcome: "notConfirmed" },
      [
        "Whisparr did not answer, so the download can be running. Look in Whisparr's Activity → Queue before you try again.",
      ],
    ],
  ])("a download that fails for %s says so and can be tried again", async (_why, answer, lines) => {
    answerDownload(answer);
    const shown = await open();
    await shown.findByRole("heading", { name: LIKELY.title });
    await pickAndConfirm(LIKELY.title);

    await waitFor(() => {
      const said = row(LIKELY.title).textContent;
      for (const line of lines) expect(said).toContain(line);
    });
    expect(button(`Download ${LIKELY.title}`).getAttribute("aria-disabled")).toBeNull();
  });

  test("a release that another page sent shows as sent and is not sent again", async () => {
    onRoute("POST", DOWNLOAD, () => {
      held = foundReleases({ releases: [{ ...LIKELY, sending: "sent" }] });
      return { outcome: "alreadySent", refusal: "none", reason: null };
    });
    const shown = await open();
    await shown.findByRole("heading", { name: LIKELY.title });
    await pickAndConfirm(LIKELY.title);

    expect(await within(row(LIKELY.title)).findByText("Sent")).toBeDefined();
    expect(shown.queryByRole("button", { name: `Download ${LIKELY.title}` })).toBeNull();
  });

  test("a list that Whisparr let go of turns the button into a new search", async () => {
    answerDownload({ outcome: "listIsTooOld" });
    const shown = await open();
    await shown.findByRole("heading", { name: LIKELY.title });
    await pickAndConfirm(LIKELY.title);

    const gone = within(row(LIKELY.title));
    expect(
      await gone.findByText("Not downloaded. Whisparr no longer has this list. Search again."),
    ).toBeDefined();
    await user().click(gone.getByRole("button", { name: "Search again" }));
    expect(searches()).toBe(1);
  });

  test("a press that got no answer of Cove says that the download can be running", async () => {
    onRoute("POST", DOWNLOAD, () => {
      throw new TypeError("Failed to fetch");
    });
    const shown = await open();
    await shown.findByRole("heading", { name: LIKELY.title });
    await pickAndConfirm(LIKELY.title);

    expect(await within(row(LIKELY.title)).findByText(/the download can be running/)).toBeDefined();
  });

  test("a release that does not fit asks another question", async () => {
    const shown = await open();
    await shown.findByRole("heading", { name: LIKELY.title });
    await user().click(button("Show 1 other release"));
    await user().click(button(`Download ${OTHER.title}`));

    const question = within(
      screen.getByRole("dialog", { name: "Download a release that does not fit" }),
    );
    expect(question.getByRole("button", { name: "Download anyway" })).toBeDefined();
    expect(question.getByText(/This is probably not "Paper Boats"/)).toBeDefined();
  });
});

describe("the scene tab", () => {
  test.each<[string, () => ReleaseDownloadResult, RegExp]>([
    ["was sent", () => ({ outcome: "sent", refusal: "none", reason: null }), /^Sent$/],
    [
      "can have been sent, with no answer of Cove",
      () => {
        throw new TypeError("Failed to fetch");
      },
      /the download can be running/,
    ],
  ])("reads the scene again after a release %s", async (_what, answer, said) => {
    held = foundReleases({ releases: [LIKELY] });
    onRoute("POST", DOWNLOAD, answer);
    const shown = await open({ state: "unmonitored" });
    await shown.findByRole("heading", { name: LIKELY.title });
    await pickAndConfirm(LIKELY.title);
    await shown.findByText(said);

    onRoute("GET", "scene/1", view({ state: "unmonitored", downloads: [sceneDownload()] }));
    await act(() => vi.advanceTimersByTimeAsync(5_000));
    expect(await screen.findByText("Downloading")).toBeDefined();
    const settled = callsTo("GET", "scene/1").length;
    await act(() => vi.advanceTimersByTimeAsync(30_000));
    expect(callsTo("GET", "scene/1").length).toBe(settled);

    // The control went away with the download, so the focus goes to the tab.
    await user().keyboard("{Escape}");
    expect(screen.queryByRole("dialog")).toBeNull();
    expect(document.activeElement).not.toBe(document.body);
  });

  test("the dialog stays open when a later read of the scene fails", async () => {
    held = foundReleases({ releases: [LIKELY] });
    onRoute("POST", DOWNLOAD, { outcome: "sent", refusal: "none", reason: null });
    const shown = await open({ state: "unmonitored" });
    await shown.findByRole("heading", { name: LIKELY.title });
    await pickAndConfirm(LIKELY.title);
    await shown.findByText("Sent");

    onRoute("GET", "scene/1", view({ refusal: "didNotReachWhisparr" }));
    await act(() => vi.advanceTimersByTimeAsync(5_000));
    expect(screen.queryByRole("button", { name: /^Choose a release/ })).toBeNull();
    expect(shown.getByText("Sent")).toBeDefined();

    await user().keyboard("{Escape}");
    expect(screen.queryByRole("dialog")).toBeNull();
    expect(document.activeElement).not.toBe(document.body);
  });

  test.each(["notAdded", "excluded"] as const)(
    "a scene that is %s offers no releases",
    async (state) => {
      await mount(view({ state }));
      expect(screen.queryByRole("button", { name: /^Choose a release/ })).toBeNull();
    },
  );

  test("a failed setup check holds the control and says why", async () => {
    await mount(
      view(),
      createSetupQueryClient(setupFailing({ kind: "rootFolders", reason: "noRootFolders" })),
    );
    const control = screen.getByRole("button", { name: /^Choose a release\. Whisparr Sync setup/ });
    await user().click(control);
    expect(screen.queryByRole("dialog")).toBeNull();
    expect(searches()).toBe(0);
  });
});
