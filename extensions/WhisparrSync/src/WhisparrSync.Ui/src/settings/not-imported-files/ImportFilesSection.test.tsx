// @vitest-environment jsdom
import { beforeEach, expect, test, vi } from "vitest";
import { act, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { withQueryClient } from "@cove-extensions/ui-shared/testQueryClient";

import { callsTo, errorAnswer, neverAnswers, onRoute } from "../../common/lib/testHost";
import {
  bannerLineFor,
  bannerOf,
  permissionDenial,
  SETUP_READY,
  setupFailing,
} from "../../common/lib/testAnswers";
import { answerSetup, createSetupQueryClient } from "../../common/lib/testSetup";
import { CoveLinksContext } from "../../common/ui/PlaceSentence";
import {
  whisparrSyncCountWaitingQueryKey,
  type ImportBannerPathLine,
  type ImportBannerView,
  type ImportRefusalCause,
  type SetupFailureReason,
} from "../../wire";
import { WaitingView } from "../waiting/WaitingView";

const LIST = "Cove did not import these files";
const SOME = "Cove did not import some files";
const RETRY = "import/banner/retry";
const DISMISS = "import/banner/dismiss";
const REFUSED = "Cove tried again and could not import this file.";
const NOT_TRIED = "Cove did not try this file again. It is no longer listed here.";
const CANNOT_TRY = "Cove cannot try this file again.";

const NOTHING: ImportBannerView = bannerOf();

const refused = (
  path: string,
  cause: ImportRefusalCause = "notFoundUnderAnyRoot",
  more: Partial<ImportBannerPathLine> = {},
): ImportBannerPathLine => ({ path, cause, canRetry: true, hasSceneId: true, ...more });

const listing = (...newestPaths: ImportBannerPathLine[]): ImportBannerView =>
  bannerOf({ root: "/media", countSinceLastSuccess: newestPaths.length, newestPaths });

const A = refused("/media/a.mp4");
const B = refused("/media/b.mp4");

beforeEach(() => {
  answerSetup();
  onRoute("GET", "downloads/stuck", { count: 0, downloads: [], mayDeleteFiles: true });
});

function open(view: ImportBannerView, client = createSetupQueryClient()) {
  onRoute("GET", "import/banner", view);
  render(
    withQueryClient(
      <CoveLinksContext value={true}>
        <WaitingView whisparrBase="http://whisparr:6969" isConnected />
      </CoveLinksContext>,
      client,
    ),
  );
  return userEvent.setup();
}

async function list(name = LIST): Promise<HTMLElement> {
  await screen.findByRole("button", { name: "Dismiss all files" });
  return screen.getByRole("region", { name });
}

const row = (path: string) => screen.getByRole("listitem", { name: path });
const tryAgain = (path: string) => screen.findByRole("button", { name: `Try again ${path}` });

/** Each card as its heading and the paths below it. */
const cards = () =>
  screen.getAllByRole("heading", { level: 5 }).map((heading) => [
    heading.textContent,
    ...within(heading.closest("li") ?? heading)
      .queryAllByRole("listitem")
      .map((item) => item.getAttribute("aria-label"))
      .filter((path) => path !== null),
  ]);

async function dismissAll(user: ReturnType<typeof open>) {
  await user.click(await screen.findByRole("button", { name: "Dismiss all files" }));
  await user.click(
    within(screen.getByRole("dialog", { name: "Dismiss all files" })).getByRole("button", {
      name: "Dismiss all files",
    }),
  );
}

test("files of every root folder stand in one card for each thing to do, in a fixed order", async () => {
  open(
    bannerOf(
      {
        root: "/media",
        countSinceLastSuccess: 9,
        newestPaths: [
          refused("/media/failed", "unreadable"),
          refused("/media/no-scene", "heldWithoutScene"),
          refused("/media/no-id", "heldWithoutScene", { hasSceneId: false }),
          refused("/media/other-video", "heldByAnotherVideo"),
          refused("/media/two-videos", "ambiguousIdentity"),
          refused("/media/no-root", "noWhisparrRootFolders"),
          refused("/media/no-library", "noLibraryFolders"),
          refused("/media/twice", "ambiguousCandidates"),
          refused("/media/not-read", "whisparrRootFoldersNotRead"),
        ],
      },
      {
        root: "/other",
        countSinceLastSuccess: 2,
        newestPaths: [
          refused("/other/outside", "outsideWhisparrRootFolders"),
          refused("/other/not-found", "notFoundUnderAnyRoot"),
        ],
      },
    ),
  );
  expect((await list()).textContent).toContain("11 waiting");

  expect(cards()).toEqual([
    ["Check that Whisparr is running", "/media/not-read"],
    ["Check the library paths in Cove", "/media/no-library", "/media/twice", "/other/not-found"],
    ["Check the root folders in Whisparr", "/media/no-root", "/other/outside"],
    ["Merge the videos", "/media/other-video", "/media/two-videos"],
    ["Add the scene's ID", "/media/no-scene"],
    ["Try again, then scan the library", "/media/failed"],
    ["Run Clean, then scan the folder", "/media/no-id"],
  ]);
  expect(
    screen
      .getByRole("link", { name: /^Whisparr's Settings → Media Management/ })
      .getAttribute("href"),
  ).toBe("http://whisparr:6969/settings/mediamanagement");
});

// An ID added to a video helps only a file that can be tried again.
test.each([
  ["Whisparr sent no ID for it", { hasSceneId: false }],
  ["Cove did not keep its delivery", { canRetry: false, hasSceneId: false }],
])("a file with an entry and no video is for Clean and a scan where %s", async (_, more) => {
  open(listing(refused("/media/a.mp4", "heldWithoutScene", more)));
  await list();

  expect(cards()).toEqual([["Run Clean, then scan the folder", "/media/a.mp4"]]);
  const text = screen.getByRole("heading", { level: 5 }).nextElementSibling;
  expect(text?.textContent).toBe("Cove has an entry for this file, but no video.");
  const steps = text?.nextElementSibling;
  expect(steps?.tagName).toBe("OL");
  expect([...(steps?.children ?? [])].map((step) => step.textContent)).toEqual([
    "Connect all drives, because Clean also removes videos whose files it cannot find.",
    "Run Clean in Settings → Operations → Maintenance.",
    'Scan only the file\'s folder in Settings → Operations → Scan & Generate, with "Force rescan (ignore mtime)" on.',
  ]);
  expect(
    ["Settings → Operations → Maintenance", "Settings → Operations → Scan & Generate"].map((name) =>
      screen.getByRole("link", { name }).getAttribute("href"),
    ),
  ).toEqual(["/settings/operations/maintenance", "/settings/operations/scan-generate"]);
  expect(row("/media/a.mp4").textContent).toBe("a.mp4/media");
});

const ROOT_FOLDERS_NOT_READ = refused("/media/not-read.mp4", "whisparrRootFoldersNotRead");

const connectionFailing = (reason: SetupFailureReason) =>
  setupFailing({ kind: "connection", reason });

test.each([
  [
    "notConfigured",
    "Connect Whisparr",
    "Whisparr is not connected. Connect it in Settings → Extensions → Whisparr Sync.",
  ],
  [
    "versionTooOld",
    "Update Whisparr to the latest version",
    "Whisparr is too old for Whisparr Sync. Update Whisparr to the latest version.",
  ],
  [
    "keyRejected",
    "Copy the API key from Whisparr",
    "Whisparr refused the API key. Copy the key from Whisparr's Settings → General into Settings → Extensions → Whisparr Sync.",
  ],
] as const)(
  "with the connection %s, the card says what to do and every Try again says why it cannot be used",
  async (reason, heading, why) => {
    const failing = connectionFailing(reason);
    answerSetup(failing);
    const user = open(listing(ROOT_FOLDERS_NOT_READ, B), createSetupQueryClient(failing));
    const { textContent } = await list();

    expect(textContent).not.toContain("Fix the reason");
    expect(cards()).toEqual([
      [heading, "/media/not-read.mp4"],
      ["Check the library paths in Cove", "/media/b.mp4"],
    ]);
    expect(
      screen.getByRole("heading", { level: 5, name: heading }).nextElementSibling?.textContent,
    ).toBe("Cove could not read Whisparr's root folders.");
    for (const path of ["/media/not-read.mp4", "/media/b.mp4"]) {
      const button = screen.getByRole("button", { name: `Try again ${path}. ${why}` });
      expect(button.getAttribute("aria-disabled")).toBe("true");
      await user.click(button);
    }
    expect(callsTo("POST", RETRY)).toEqual([]);
    expect(
      screen.getByRole("button", { name: "Dismiss all files" }).getAttribute("aria-disabled"),
    ).toBeNull();
  },
);

// A touch screen shows no tooltip, and no card of these files says it.
test.each([
  ["notConfigured", "Whisparr is not connected."],
  ["versionTooOld", "Whisparr is too old for Whisparr Sync."],
  ["keyRejected", "Whisparr refused the API key."],
] as const)("with the connection %s, the list itself says why", async (reason, why) => {
  const failing = connectionFailing(reason);
  answerSetup(failing);
  open(listing(B), createSetupQueryClient(failing));

  expect(within(await list()).getByRole("note").textContent).toContain(why);
});

test("the list says what Whisparr refused where no file can be tried again", async () => {
  const failing = connectionFailing("keyRejected");
  answerSetup(failing);
  open(listing({ ...ROOT_FOLDERS_NOT_READ, canRetry: false }), createSetupQueryClient(failing));

  const files = within(await list());
  expect(files.getByRole("note").textContent).toContain("Whisparr refused the API key.");
  expect(files.queryByRole("button", { name: /^Try again/ })).toBeNull();
});

test("an open page sees by itself that Whisparr was updated", async () => {
  vi.useFakeTimers({ shouldAdvanceTime: true });
  const failing = connectionFailing("versionTooOld");
  answerSetup(failing);
  open(listing(ROOT_FOLDERS_NOT_READ), createSetupQueryClient(failing));
  await list();
  expect(screen.queryByRole("button", { name: "Try again /media/not-read.mp4" })).toBeNull();

  answerSetup();
  await act(() => vi.advanceTimersByTimeAsync(10_000));

  expect(await tryAgain("/media/not-read.mp4")).toBeDefined();
  expect(cards()).toEqual([["Check that Whisparr is running", "/media/not-read.mp4"]]);
  expect(screen.queryByRole("note")).toBeNull();
});

// Each starts from a page whose buttons cannot be used.
test.each([
  ["Whisparr does not answer", connectionFailing("unreachable")],
  ["another check failed", setupFailing({ kind: "callback", reason: "notRegistered" })],
  ["the setup could not be read", errorAnswer(500)],
  ["the user has connected Whisparr", SETUP_READY],
])("a file can be tried again where %s", async (_, setup) => {
  onRoute("GET", "setup", setup);
  open(listing(ROOT_FOLDERS_NOT_READ), createSetupQueryClient(connectionFailing("notConfigured")));

  const button = await tryAgain("/media/not-read.mp4");
  expect(button.getAttribute("aria-disabled")).toBeNull();
  expect(cards()).toEqual([["Check that Whisparr is running", "/media/not-read.mp4"]]);
});

test.each([
  [true, 1],
  [false, 0],
])("the list asks for Try again only while a file offers it: %s", async (canRetry, times) => {
  open(listing({ ...A, canRetry }));
  const { textContent } = await list();

  expect(textContent.split("Fix the problem, then select Try again.")).toHaveLength(times + 1);
  expect(screen.queryAllByRole("button", { name: "Try again /media/a.mp4" })).toHaveLength(times);
  expect(screen.queryByText(CANNOT_TRY)).toBeNull();
});

test("a file that cannot be tried again says so beside one that can", async () => {
  open(listing(A, { ...B, canRetry: false }));
  await list();

  expect(row("/media/a.mp4").textContent).toBe("a.mp4/mediaTry again");
  expect(row("/media/b.mp4").textContent).toBe(`b.mp4/media${CANNOT_TRY}`);
});

const SCAN =
  "files are not listed here. A scan in Settings → Operations → Scan & Generate adds files that are in a library path and that Cove does not have yet.";

test.each([
  [
    "a root folder with more refusals than files",
    bannerOf(bannerLineFor("/media", 3, 2)),
    LIST,
    "At least 3 waiting",
    `More ${SCAN}`,
  ],
  [
    "a record the catch-up passed over",
    { ...bannerOf(bannerLineFor("/media", 2, 2)), recordsContained: 1 },
    LIST,
    "At least 3 waiting",
    `More ${SCAN}`,
  ],
  [
    "only files it does not list",
    { ...NOTHING, recordsContained: 1 },
    SOME,
    "At least 1 waiting",
    `These ${SCAN} After the scan, select Dismiss all files.`,
  ],
])("%s adds the card about files that are not listed", async (_, view, heading, count, text) => {
  open(view);

  expect((await list(heading)).textContent).toContain(count);
  const last = screen.getAllByRole("heading", { level: 5 }).at(-1);
  expect(last?.textContent).toBe("Scan the library");
  expect(last?.nextElementSibling?.textContent).toBe(text);
});

test("while one file runs again its button says so, and no other button can be used", async () => {
  onRoute("POST", RETRY, neverAnswers);
  const user = open(listing(A, B));
  await user.click(await tryAgain("/media/a.mp4"));

  const [pressed, other, dismiss] = [
    "Trying again /media/a.mp4",
    "Try again /media/b.mp4",
    "Dismiss all files",
  ].map((name) => screen.getByRole("button", { name: `${name}. Waiting for Whisparr.` }));
  expect(pressed.textContent).toBe("Trying again");
  expect(pressed.getAttribute("aria-disabled")).toBe("true");
  expect(other.getAttribute("aria-disabled")).toBe("true");
  await user.click(dismiss);
  expect(screen.queryByRole("dialog")).toBeNull();
});

// Another browser can dismiss the list meanwhile, and a refused file is then listed again.
test("the page is not done while a file that left the list runs again", async () => {
  onRoute("POST", RETRY, neverAnswers);
  const client = createSetupQueryClient();
  const user = open(listing(A), client);
  await user.click(await tryAgain("/media/a.mp4"));

  onRoute("GET", "import/banner", NOTHING);
  await act(() => client.refetchQueries());
  await waitFor(() => {
    expect(screen.queryByRole("region", { name: LIST })).toBeNull();
  });

  expect(screen.queryByText("All done")).toBeNull();
});

test("an imported file leaves one line in its place, and counts no longer", async () => {
  onRoute("POST", RETRY, { outcome: "inLibrary", banner: listing(B) });
  const client = createSetupQueryClient();
  client.setQueryData(whisparrSyncCountWaitingQueryKey(), {
    downloads: 0,
    files: 2,
    hasUnlistedFiles: true,
  });
  const user = open(listing(A, B), client);
  await user.click(await tryAgain("/media/a.mp4"));

  const line = await within(row("/media/a.mp4")).findByText("Imported");
  expect(line.closest("li")?.textContent).toBe("a.mp4Imported");
  expect(document.activeElement).toBe(row("/media/a.mp4"));
  expect(cards()).toEqual([["Check the library paths in Cove", "/media/a.mp4", "/media/b.mp4"]]);
  expect((await list()).textContent).toContain("1 waiting");
  await waitFor(() => {
    expect(client.getQueryData(whisparrSyncCountWaitingQueryKey())).toEqual({
      downloads: 0,
      files: 1,
      hasUnlistedFiles: false,
    });
  });
  expect(callsTo("POST", RETRY).map((call) => call.body)).toEqual([
    { root: "/media", path: "/media/a.mp4" },
  ]);
});

test.each([
  [
    "a file that was imported",
    RETRY,
    listing(B),
    async (user: ReturnType<typeof open>) => {
      await user.click(await tryAgain("/media/a.mp4"));
      await within(row("/media/a.mp4")).findByText("Imported");
    },
    "1 waiting",
  ],
  ["files that were dismissed", DISMISS, NOTHING, dismissAll, null],
] as const)(
  "a read of the list from before the press does not bring back %s",
  async (_, route, after, press, count) => {
    vi.useFakeTimers({ shouldAdvanceTime: true });
    onRoute("POST", RETRY, { outcome: "inLibrary", banner: after });
    onRoute("POST", DISMISS, after);
    const user = open(listing(A, B));
    await list();
    const older = Promise.withResolvers<ImportBannerView>();
    onRoute("GET", "import/banner", () => older.promise);
    await act(() => vi.advanceTimersByTimeAsync(10_000));
    expect(callsTo("GET", "import/banner")).toHaveLength(2);

    await press(user);
    await waitFor(() => {
      expect(callsTo("POST", route)).toHaveLength(1);
    });
    await act(async () => {
      older.resolve(listing(A, B));
      await vi.advanceTimersByTimeAsync(100);
    });

    if (count === null) expect(screen.queryByRole("region", { name: LIST })).toBeNull();
    else expect((await list()).textContent).toContain(count);
  },
);

test("the last file of a card takes the reason away with it", async () => {
  onRoute("POST", RETRY, { outcome: "inLibrary", banner: NOTHING });
  const user = open(listing(A));
  await user.click(await tryAgain("/media/a.mp4"));

  expect(await within(row("/media/a.mp4")).findByText("Imported")).toBeDefined();
  expect(screen.queryAllByRole("heading", { level: 5 })).toEqual([]);
  expect(screen.queryByRole("button", { name: "Dismiss all files" })).toBeNull();
  expect(screen.getByText("All done")).toBeDefined();
});

test("a file refused again says so in the card of the reason found this time", async () => {
  onRoute("POST", RETRY, {
    outcome: "refused",
    banner: listing(refused("/media/a.mp4", "unreadable"), B),
  });
  const user = open(listing(A, B));
  await user.click(await tryAgain("/media/a.mp4"));

  expect(await within(await waitForRow("/media/a.mp4")).findByText(REFUSED)).toBeDefined();
  expect(cards()).toEqual([
    ["Check the library paths in Cove", "/media/b.mp4"],
    ["Try again, then scan the library", "/media/a.mp4"],
  ]);
  expect(document.activeElement).toBe(row("/media/a.mp4"));
});

const waitForRow = (path: string) => screen.findByRole("listitem", { name: path });

test("each file keeps its own answer until it is tried again", async () => {
  onRoute("POST", RETRY, { outcome: "refused", banner: listing(A, B) });
  const user = open(listing(A, B));
  await user.click(await tryAgain("/media/a.mp4"));
  await within(row("/media/a.mp4")).findByText(REFUSED);

  onRoute("POST", RETRY, { outcome: "held", banner: listing(A, B) });
  await user.click(await tryAgain("/media/b.mp4"));
  await waitFor(() => {
    expect(row("/media/b.mp4").textContent).toContain(
      "Cove needs a metadata server to import this file. Add one in Settings → Data Sources & Data → Metadata Servers.",
    );
  });
  expect(within(row("/media/a.mp4")).getByText(REFUSED)).toBeDefined();

  onRoute("POST", RETRY, neverAnswers);
  await user.click(await tryAgain("/media/a.mp4"));
  expect(within(row("/media/a.mp4")).queryByText(REFUSED)).toBeNull();
});

test.each([
  [errorAnswer(500), "Cove could not finish the change."],
  [
    errorAnswer(403, permissionDenial("extensions.configure")),
    "You need permission to configure extensions to do this.",
  ],
])(
  "a press that Cove did not carry out says so at the file and at Dismiss",
  async (answer, said) => {
    onRoute("POST", RETRY, answer);
    onRoute("POST", DISMISS, answer);
    const user = open(listing(A));
    await user.click(await tryAgain("/media/a.mp4"));
    expect(await within(row("/media/a.mp4")).findByText(said)).toBeDefined();

    await dismissAll(user);
    await waitFor(() => {
      expect(screen.getAllByText(said, { ignore: "[role=status]" })).toHaveLength(2);
    });

    onRoute("POST", RETRY, neverAnswers);
    await user.click(await tryAgain("/media/a.mp4"));
    expect(screen.queryByText(said)).toBeNull();
  },
);

// Another browser can dismiss the list after this one read it.
test.each([
  ["the list is empty", NOTHING],
  ["other files are listed", listing(B)],
])("a file that is no longer listed says so when %s", async (_, banner) => {
  onRoute("POST", RETRY, { outcome: "notRetryable", banner });
  const client = createSetupQueryClient();
  const user = open(listing(A), client);
  await user.click(await tryAgain("/media/a.mp4"));
  await waitFor(() => {
    expect(row("/media/a.mp4").textContent).toBe(`a.mp4${NOT_TRIED}`);
  });
  expect(screen.getAllByRole("status").map((line) => line.textContent)).toContain(
    `a.mp4. ${NOT_TRIED}`,
  );

  await act(() => client.refetchQueries());

  expect(await tryAgain("/media/a.mp4")).toBeDefined();
  expect(row("/media/a.mp4").textContent).not.toContain(NOT_TRIED);
});

test("a file still listed that cannot be tried again says that alone", async () => {
  onRoute("POST", RETRY, {
    outcome: "notRetryable",
    banner: listing({ ...A, canRetry: false }, B),
  });
  const user = open(listing(A, B));
  await user.click(await tryAgain("/media/a.mp4"));

  await waitFor(() => {
    expect(row("/media/a.mp4").textContent).toBe(`a.mp4/media${CANNOT_TRY}`);
  });
});

test("Dismiss all files asks first, and sends the list that was on screen", async () => {
  const view = bannerOf(bannerLineFor("/media", 2, 1));
  onRoute("POST", DISMISS, NOTHING);
  const user = open(view);

  await user.click(await screen.findByRole("button", { name: "Dismiss all files" }));
  const dialog = screen.getByRole("dialog", { name: "Dismiss all files" });
  expect(dialog.textContent).toContain(
    "This clears the list, and you cannot undo it. No file is deleted.",
  );
  await user.click(within(dialog).getByRole("button", { name: "Cancel" }));
  expect(callsTo("POST", DISMISS)).toEqual([]);
  await dismissAll(user);

  await waitFor(() => {
    expect(screen.queryByRole("region", { name: LIST })).toBeNull();
  });
  expect(callsTo("POST", DISMISS).map((call) => call.body)).toEqual([view]);
});

test("a file that is listed while the question is open is not dismissed", async () => {
  const seen = listing(A);
  onRoute("POST", DISMISS, listing(B));
  const client = createSetupQueryClient();
  const user = open(seen, client);
  await user.click(await screen.findByRole("button", { name: "Dismiss all files" }));

  onRoute("GET", "import/banner", listing(A, B));
  await act(() => client.refetchQueries());
  await screen.findByRole("listitem", { name: "/media/b.mp4" });
  await user.click(
    within(screen.getByRole("dialog")).getByRole("button", { name: "Dismiss all files" }),
  );

  await waitFor(() => {
    expect(callsTo("POST", DISMISS).map((call) => call.body)).toEqual([seen]);
  });
});

test("while the list is cleared, no button can be used and each says why", async () => {
  onRoute("POST", DISMISS, neverAnswers);
  const user = open(listing(A));
  await dismissAll(user);

  const control = await screen.findByRole("button", {
    name: "Dismiss all files. Clearing the list.",
  });
  expect(control.getAttribute("aria-disabled")).toBe("true");
  expect(
    screen.getByRole("button", { name: "Try again /media/a.mp4. Clearing the list." }),
  ).toBeDefined();
});

test("files that could not be read again stay, with a notice above Dismiss", async () => {
  const client = createSetupQueryClient();
  const user = open(listing(A), client);
  const files = await list();

  onRoute("GET", "import/banner", errorAnswer(500));
  await act(() => client.refetchQueries());
  const notice = await within(files).findByRole("region", {
    name: "Cove could not refresh this",
  });
  expect(notice.textContent).toContain("These are the last values it read.");
  const dismiss = within(files).getByRole("button", { name: "Dismiss all files" });
  expect(notice.compareDocumentPosition(dismiss) & Node.DOCUMENT_POSITION_FOLLOWING).not.toBe(0);
  expect(await tryAgain("/media/a.mp4")).toBeDefined();

  onRoute("GET", "import/banner", listing(A));
  await user.click(within(notice).getByRole("button", { name: "Try again" }));
  await waitFor(() => {
    expect(screen.queryByText("Cove could not refresh this")).toBeNull();
  });
  expect(document.activeElement).toBe(files);
});
