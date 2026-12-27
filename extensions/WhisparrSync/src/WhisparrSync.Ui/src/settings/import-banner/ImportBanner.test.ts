// @vitest-environment jsdom
import { afterEach, beforeEach, expect, test, vi } from "vitest";
import { createElement } from "react";
import { act, cleanup, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import type { QueryClient } from "@tanstack/react-query";

import { callsTo, errorAnswer, neverAnswers, onRoute, resetHost } from "../../common/lib/testHost";
import { bannerLineFor, bannerOf, permissionDenial } from "../../common/lib/testAnswers";
import { createTestQueryClient, withQueryClient } from "../../common/lib/testQueryClient";
import type { ImportBannerPathLine, ImportBannerView, ImportRefusalCause } from "../../wire";
import { ImportBanner } from "./ImportBanner";

vi.mock("@cove/runtime/api", () => import("../../common/lib/testHost"));

beforeEach(resetHost);
afterEach(cleanup);

const CARD = "Cove did not import these files from Whisparr";
const NOT_CHECKED = "Cove could not check for files it did not import";
const IMPORTED = "a.mp4 is in your Cove library.";
const NOT_TRIED = "Cove did not try a.mp4 again. It is no longer listed here.";

const NOTHING: ImportBannerView = bannerOf();

const refused = (
  path: string,
  cause: ImportRefusalCause,
  more: Partial<ImportBannerPathLine> = {},
): ImportBannerPathLine => ({ path, cause, canRetry: true, hasSceneId: true, ...more });

const listing = (...newestPaths: ImportBannerPathLine[]): ImportBannerView =>
  bannerOf({ root: "/media", countSinceLastSuccess: newestPaths.length, newestPaths });

function mount(
  answer: Parameters<typeof onRoute<"GET", "import/banner">>[2],
  client = createTestQueryClient(),
) {
  onRoute("GET", "import/banner", answer);
  render(
    withQueryClient(createElement(ImportBanner, { whisparrBase: "http://whisparr:6969" }), client),
  );
  return userEvent.setup();
}

// Each group as its heading, its next step and its files.
function groups() {
  const lists = screen.getAllByRole("list");
  return screen.getAllByRole("heading", { level: 4 }).map((heading, at) => [
    heading.textContent,
    heading.nextElementSibling?.textContent,
    ...within(lists[at])
      .getAllByRole("listitem")
      .map((item) => item.querySelector("p")?.textContent),
  ]);
}

// The first read has answered.
async function answered(client: QueryClient) {
  await waitFor(() => {
    expect(
      client
        .getQueryCache()
        .getAll()
        .map(({ state }) => state.status),
    ).toEqual(["success"]);
  });
}

test("an answer that lists nothing draws nothing", async () => {
  const client = createTestQueryClient();
  mount(NOTHING, client);
  await answered(client);

  expect(document.body.textContent).toBe("");
});

test("a read that has not answered draws nothing", async () => {
  mount(neverAnswers);

  await waitFor(() => {
    expect(callsTo("GET", "import/banner")).toHaveLength(1);
  });
  expect(document.body.textContent).toBe("");
});

test("says that Cove could not check when the first read failed", async () => {
  mount(errorAnswer(500));

  expect(await screen.findByRole("region", { name: NOT_CHECKED })).toBeTruthy();
  expect(screen.queryByRole("region", { name: CARD })).toBeNull();
});

test("says that Cove could not check when a later read failed over an empty list", async () => {
  const client = createTestQueryClient();
  mount(NOTHING, client);
  await answered(client);

  onRoute("GET", "import/banner", errorAnswer(500));
  await act(() => client.invalidateQueries());

  expect(await screen.findByRole("region", { name: NOT_CHECKED })).toBeTruthy();
  expect(screen.queryByRole("region", { name: CARD })).toBeNull();
});

test("Try again on a failed check reads the list again", async () => {
  const user = mount(errorAnswer(500));

  await user.click(await screen.findByRole("button", { name: "Try again" }));

  await waitFor(() => {
    expect(callsTo("GET", "import/banner")).toHaveLength(2);
  });
});

test("a list that could not be read again stays, with a notice and its own Try again", async () => {
  const client = createTestQueryClient();
  const user = mount(listing(refused("/media/a.mp4", "unreadable")), client);
  const card = await screen.findByRole("region", { name: CARD });

  onRoute("GET", "import/banner", errorAnswer(500));
  await act(() => client.invalidateQueries());
  const notice = await within(card).findByRole("region", {
    name: "Cove could not read this again",
  });
  expect(notice.textContent).toContain("These are the last values it read.");
  const reads = callsTo("GET", "import/banner").length;
  await user.click(within(notice).getByRole("button", { name: "Try again" }));

  await waitFor(() => {
    expect(callsTo("GET", "import/banner")).toHaveLength(reads + 1);
  });
  expect(within(card).getByText("/media/a.mp4")).toBeTruthy();
});

test("files of every root folder stand under the reason they share, with its next step", async () => {
  mount(
    bannerOf(
      {
        root: "/media",
        countSinceLastSuccess: 2,
        newestPaths: [
          refused("/media/b.mp4", "ambiguousCandidates"),
          refused("/media/a.mp4", "notFoundUnderAnyRoot"),
        ],
      },
      {
        root: "/other",
        countSinceLastSuccess: 1,
        newestPaths: [refused("/other/c.mp4", "notFoundUnderAnyRoot")],
      },
    ),
  );
  await screen.findByRole("region", { name: CARD });

  expect(groups()).toEqual([
    [
      "Not found in a library path",
      "Add the folder as a library path in Settings → Library → Paths & Storage.",
      "/media/a.mp4",
      "/other/c.mp4",
    ],
    [
      "Found in more than one library path",
      "Keep one copy, or remove the extra path in Settings → Library → Paths & Storage.",
      "/media/b.mp4",
    ],
  ]);
});

test("a file with no known scene offers the Remote IDs step only where Whisparr sent an ID", async () => {
  mount(
    listing(
      refused("/media/sent.mp4", "heldWithoutScene"),
      refused("/media/not-sent.mp4", "heldWithoutScene", { hasSceneId: false }),
    ),
  );
  await screen.findByRole("region", { name: CARD });

  expect(groups()).toEqual([
    [
      "Cove could not tell which scene the file belongs to",
      `Add the scene's ID to the scene's video, under "Remote IDs" on its Edit tab.`,
      "/media/sent.mp4",
    ],
    [
      "Cove could not tell which scene the file belongs to",
      "Whisparr did not send an ID for the scene.",
      "/media/not-sent.mp4",
    ],
  ]);
  expect(screen.getAllByRole("button", { name: /^Try again/ })).toHaveLength(1);
  expect(screen.getByRole("button", { name: "Try again /media/sent.mp4" })).toBeTruthy();
});

test("a file whose delivery Cove did not keep is not said to have no ID", async () => {
  mount(
    listing(refused("/media/old.mp4", "heldWithoutScene", { canRetry: false, hasSceneId: false })),
  );
  await screen.findByRole("region", { name: CARD });

  expect(groups()).toEqual([
    [
      "Cove could not tell which scene the file belongs to",
      `Add the scene's ID to the scene's video, under "Remote IDs" on its Edit tab.`,
      "/media/old.mp4",
    ],
  ]);
  expect(screen.queryAllByRole("button", { name: /^Try again/ })).toEqual([]);
});

test.each([
  [true, 1],
  [false, 0],
])(
  "the card asks for Try again only while a listed file offers it: %s",
  async (canRetry, times) => {
    mount(listing(refused("/media/a.mp4", "unreadable", { canRetry })));
    await screen.findByRole("region", { name: CARD });

    expect(screen.queryAllByText(/^Fix the reason, then select Try again/)).toHaveLength(times);
    expect(screen.queryAllByRole("button", { name: "Try again /media/a.mp4" })).toHaveLength(times);
    expect(screen.queryAllByText("Cove cannot try this file again.")).toHaveLength(1 - times);
  },
);

test.each([
  [
    "a root folder with more refusals than files",
    bannerOf(bannerLineFor("/media", 3, 2)),
    CARD,
    "More",
  ],
  [
    "a record the catch-up passed over",
    { ...bannerOf(bannerLineFor("/media", 2, 2)), recordsContained: 1 },
    CARD,
    "More",
  ],
  [
    "only files it does not list",
    { ...NOTHING, recordsContained: 1 },
    "Cove did not import some files from Whisparr",
    "These",
  ],
])("%s adds the line about files that are not listed", async (_, view, heading, first) => {
  mount(view);

  expect((await screen.findByRole("region", { name: heading })).textContent).toContain(
    `${first} files are not listed here. A scan in Settings → Operations → Scan & Generate adds files`,
  );
});

test("a card that lists every file says nothing about others", async () => {
  mount(bannerOf(bannerLineFor("/media", 2, 2)));

  expect((await screen.findByRole("region", { name: CARD })).textContent).not.toContain(
    "not listed here",
  );
});

test("while one file runs again its button says so, and no other file offers Try again", async () => {
  onRoute("POST", "import/banner/retry", neverAnswers);
  const user = mount(
    listing(
      refused("/media/a.mp4", "notFoundUnderAnyRoot"),
      refused("/media/b.mp4", "notFoundUnderAnyRoot"),
    ),
  );
  await user.click(await screen.findByRole("button", { name: "Try again /media/a.mp4" }));

  const [pressed, other] = ["Trying again /media/a.mp4", "Try again /media/b.mp4"].map((name) =>
    screen.getByRole("button", { name: `${name}. Cove is waiting for Whisparr.` }),
  );
  expect(pressed.textContent).toBe("Trying again");
  expect(pressed.getAttribute("aria-disabled")).toBe("true");
  expect(other.getAttribute("aria-disabled")).toBe("true");
});

test("Dismiss all asks first, then clears what the server recorded and takes the card off the screen", async () => {
  const view = bannerOf(bannerLineFor("/media", 2, 1));
  onRoute("POST", "import/banner/dismiss", NOTHING);
  const user = mount(view);

  await user.click(await screen.findByRole("button", { name: "Dismiss all" }));
  const dialog = screen.getByRole("dialog", { name: "Dismiss all" });
  expect(dialog.textContent).toContain("Cove stops listing these files. No file is deleted.");
  expect(callsTo("POST", "import/banner/dismiss")).toHaveLength(0);
  await user.click(within(dialog).getByRole("button", { name: "Dismiss all" }));

  await waitFor(() => {
    expect(screen.queryByRole("region", { name: CARD })).toBeNull();
  });
  expect(callsTo("POST", "import/banner/dismiss").map((call) => call.body)).toEqual([view]);
});

test("while the list is cleared, Dismiss all says that Cove is clearing it", async () => {
  onRoute("POST", "import/banner/dismiss", neverAnswers);
  const user = mount(RETRYABLE);

  await user.click(await screen.findByRole("button", { name: "Dismiss all" }));
  await user.click(within(screen.getByRole("dialog")).getByRole("button", { name: "Dismiss all" }));

  const control = await screen.findByRole("button", {
    name: "Dismiss all. Cove is clearing the list.",
  });
  expect(control.title).toBe("Dismiss all. Cove is clearing the list.");
  expect(control.getAttribute("aria-disabled")).toBe("true");
});

test("Cancel in front of Dismiss all clears nothing", async () => {
  const user = mount(bannerOf(bannerLineFor("/media", 2, 1)));

  await user.click(await screen.findByRole("button", { name: "Dismiss all" }));
  await user.click(screen.getByRole("button", { name: "Cancel" }));

  expect(screen.queryByRole("dialog")).toBeNull();
  expect(screen.getByRole("region", { name: CARD })).toBeTruthy();
  expect(callsTo("POST", "import/banner/dismiss")).toHaveLength(0);
});

test("a dismiss that got no answer says so on the card, until a file is tried again", async () => {
  onRoute("POST", "import/banner/dismiss", errorAnswer(500));
  onRoute("POST", "import/banner/retry", {
    outcome: "inLibrary",
    banner: listing(refused("/media/b.mp4", "unreadable")),
  });
  const user = mount(
    listing(refused("/media/a.mp4", "unreadable"), refused("/media/b.mp4", "unreadable")),
  );

  await user.click(await screen.findByRole("button", { name: "Dismiss all" }));
  await user.click(within(screen.getByRole("dialog")).getByRole("button", { name: "Dismiss all" }));
  const card = screen.getByRole("region", { name: CARD });
  expect(
    await within(card).findByText("Cove could not finish the change. Try again."),
  ).toBeTruthy();

  await user.click(screen.getByRole("button", { name: "Try again /media/a.mp4" }));

  expect(await within(card).findByText(IMPORTED)).toBeTruthy();
  expect(within(card).queryByText("Cove could not finish the change. Try again.")).toBeNull();
});

const RETRYABLE = listing(refused("/media/a.mp4", "notFoundUnderAnyRoot"));

test("a file refused again says so under the reason found this time", async () => {
  onRoute("POST", "import/banner/retry", {
    outcome: "refused",
    banner: listing(refused("/media/a.mp4", "unreadable")),
  });
  const user = mount(RETRYABLE);

  await user.click(await screen.findByRole("button", { name: "Try again /media/a.mp4" }));

  const note = await screen.findByText("Cove tried again and could not import this file.");
  expect(note.closest("li")?.textContent).toContain("/media/a.mp4");
  expect(groups().map(([heading]) => heading)).toEqual(["Cove's own import failed"]);
  expect(callsTo("POST", "import/banner/retry").map((call) => call.body)).toEqual([
    { root: "/media", path: "/media/a.mp4" },
  ]);
});

test("a file held for a metadata server says so under the file", async () => {
  onRoute("POST", "import/banner/retry", { outcome: "held", banner: RETRYABLE });
  const user = mount(RETRYABLE);

  await user.click(await screen.findByRole("button", { name: "Try again /media/a.mp4" }));

  await waitFor(() => {
    expect(screen.getByRole("listitem").textContent).toContain(
      "Cove needs a metadata server to import this file. Add one in Settings → Data Sources & Data → Metadata Servers.",
    );
  });
});

test("a Try again that got no answer says so under the file", async () => {
  onRoute("POST", "import/banner/retry", errorAnswer(500));
  const user = mount(RETRYABLE);

  await user.click(await screen.findByRole("button", { name: "Try again /media/a.mp4" }));

  const row = within(screen.getByRole("listitem"));
  expect(await row.findByText("Cove could not finish the change. Try again.")).toBeTruthy();
  expect(row.getByRole("status").querySelector("svg")?.style.color).toBe("var(--color-amber-400)");
});

test("a file the account may not import and a list it may not clear say which permission is missing", async () => {
  const denied = errorAnswer(403, permissionDenial("extensions.configure"));
  onRoute("POST", "import/banner/retry", denied);
  onRoute("POST", "import/banner/dismiss", denied);
  const user = mount(RETRYABLE);
  const said =
    "Your Cove account cannot change Whisparr. It needs permission to configure extensions.";

  await user.click(await screen.findByRole("button", { name: "Try again /media/a.mp4" }));
  expect(await within(screen.getByRole("listitem")).findByText(said)).toBeTruthy();

  await user.click(screen.getByRole("button", { name: "Dismiss all" }));
  await user.click(within(screen.getByRole("dialog")).getByRole("button", { name: "Dismiss all" }));
  await waitFor(() => {
    expect(screen.getAllByText(said)).toHaveLength(2);
  });
});

test("the last file taken in takes the card away and leaves one line", async () => {
  onRoute("POST", "import/banner/retry", { outcome: "inLibrary", banner: NOTHING });
  const user = mount(RETRYABLE);

  await user.click(await screen.findByRole("button", { name: "Try again /media/a.mp4" }));

  expect(await screen.findByText(IMPORTED)).toBeTruthy();
  expect(screen.queryByRole("region")).toBeNull();
});

// Another browser can dismiss the list after this one read it.
test.each([
  ["the list is empty", NOTHING],
  ["other files are listed", listing(refused("/media/b.mp4", "unreadable"))],
])(
  "a file that is no longer listed says that it was not tried again when %s",
  async (_, banner) => {
    onRoute("POST", "import/banner/retry", { outcome: "notRetryable", banner });
    const user = mount(RETRYABLE);

    await user.click(await screen.findByRole("button", { name: "Try again /media/a.mp4" }));

    expect(await screen.findByText(NOT_TRIED)).toBeTruthy();
  },
);

test("a file still listed that cannot be tried again says that alone", async () => {
  onRoute("POST", "import/banner/retry", {
    outcome: "notRetryable",
    banner: listing(refused("/media/a.mp4", "unreadable", { canRetry: false })),
  });
  const user = mount(RETRYABLE);

  await user.click(await screen.findByRole("button", { name: "Try again /media/a.mp4" }));

  await waitFor(() => {
    expect(screen.queryByRole("button", { name: "Try again /media/a.mp4" })).toBeNull();
  });
  expect(screen.queryByText(NOT_TRIED)).toBeNull();
});

test("the line about a file no longer listed goes when the file is listed again", async () => {
  onRoute("POST", "import/banner/retry", { outcome: "notRetryable", banner: NOTHING });
  const client = createTestQueryClient();
  const user = mount(RETRYABLE, client);
  await user.click(await screen.findByRole("button", { name: "Try again /media/a.mp4" }));
  await screen.findByText(NOT_TRIED);

  await act(() => client.invalidateQueries());

  expect(await screen.findByRole("button", { name: "Try again /media/a.mp4" })).toBeTruthy();
  expect(screen.queryByText(NOT_TRIED)).toBeNull();
});

test("dismissing a file that cannot be tried again leaves no line about it", async () => {
  onRoute("POST", "import/banner/retry", {
    outcome: "notRetryable",
    banner: listing(refused("/media/a.mp4", "unreadable", { canRetry: false })),
  });
  onRoute("POST", "import/banner/dismiss", NOTHING);
  const user = mount(RETRYABLE);
  await user.click(await screen.findByRole("button", { name: "Try again /media/a.mp4" }));
  await waitFor(() => {
    expect(screen.queryByRole("button", { name: "Try again /media/a.mp4" })).toBeNull();
  });

  await user.click(screen.getByRole("button", { name: "Dismiss all" }));
  await user.click(within(screen.getByRole("dialog")).getByRole("button", { name: "Dismiss all" }));

  await waitFor(() => {
    expect(screen.queryByRole("region")).toBeNull();
  });
  expect(screen.queryByText(NOT_TRIED)).toBeNull();
});
