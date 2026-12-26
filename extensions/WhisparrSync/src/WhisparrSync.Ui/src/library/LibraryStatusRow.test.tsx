// @vitest-environment jsdom
// The row is rendered beside the card badges it counts. Feeding the row its own numbers would let
// it agree with itself while the two surfaces disagreed on screen.
import { afterEach, beforeEach, expect, test, vi } from "vitest";
import { useState } from "react";
import { act, cleanup, render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { errorAnswer, type HostCall, hostCalls, onRoute, resetHost } from "../common/lib/testHost";
import { FULL_ACCESS, libraryStatus, permissionDenial } from "../common/lib/testAnswers";
import { withQueryClient } from "../common/lib/testQueryClient";
import type { Sent } from "../common/lib/testRoutes";
import { answerSetupReadAgain } from "../common/lib/testSetup";
import { FILE_MARKER, NOT_LINKED_MARKER } from "../common/ui/stateVocabularyLogic";
import {
  CHECKING_WHISPARR,
  STATE_EXCLUDED,
  STATE_MONITORED,
  STATE_NOT_ADDED,
  STATE_STATUS_UNKNOWN,
  STATE_UNMONITORED,
  TRY_AGAIN,
  WHISPARR_LOGO_NAME,
} from "../common/ui/copy";
import type { LibraryCardKind, LibraryCardReading, LibraryStatusRefusalKind } from "../wire";

import { WhisparrStudioCardBadge, WhisparrVideoCardBadge } from "./CardStatusBadge";
import { cardStatusSettled, requestCardStatus } from "./cardStatusStore";
import { WhisparrStudioLibraryRow, WhisparrVideoLibraryRow } from "./LibraryStatusRow";
import { libraryStatusOn, toggleLibraryStatus } from "./libraryToggleStore";

vi.mock("@cove/runtime/api", () => import("../common/lib/testHost"));

beforeEach(() => {
  resetHost();
});

afterEach(() => {
  cleanup();
  if (libraryStatusOn()) toggleLibraryStatus();
});

function idsIn(call: HostCall): number[] {
  return (call.body as { coveIds: number[] }).coveIds;
}

function showBadges(): void {
  if (!libraryStatusOn()) toggleLibraryStatus();
}

function answering(
  readings: (Sent<LibraryCardReading> | null)[],
  refusal: LibraryStatusRefusalKind = "none",
): void {
  onRoute("POST", "library/video/status", (call) =>
    libraryStatus({
      rows: idsIn(call).map((coveId, index) => ({ coveId, reading: readings[index] ?? null })),
      refusal,
      source: "stashDb",
    }),
  );
}

async function answered(kind: LibraryCardKind, coveIds: number[]): Promise<void> {
  await waitFor(() => {
    expect(coveIds.every((coveId) => cardStatusSettled(kind, coveId))).toBe(true);
  });
}

// The row and the cards are mounted together, as the host mounts them.
async function pageOf(
  readings: (Sent<LibraryCardReading> | null)[],
  refusal: LibraryStatusRefusalKind = "none",
): Promise<void> {
  answering(readings, refusal);
  const ids = readings.map((_reading, index) => index + 1);
  render(
    withQueryClient(
      <div>
        <WhisparrVideoLibraryRow totalCount={ids.length} isLoading={false} />
        {ids.map((id) => (
          <WhisparrVideoCardBadge key={id} video={{ id }} />
        ))}
      </div>,
    ),
  );
  if (libraryStatusOn()) await answered("video", ids);
}

// What the row draws on screen.
function rowText(): string {
  return screen.getByRole("heading", { name: WHISPARR_LOGO_NAME }).parentElement?.textContent ?? "";
}

// The notice a page's reason is stated in, found by its title.
function noticeText(title: string): string {
  return screen.getByRole("region", { name: title }).textContent;
}

// What a screen reader hears. Only this copy is live.
function announced(): string {
  return screen.getByRole("status").textContent;
}

test("the row counts the cards on the page and names what it counted", async () => {
  showBadges();

  await pageOf([
    { state: "monitored", inLibrary: false },
    { state: "monitored", inLibrary: false },
    { state: "unmonitored", inLibrary: false },
    { state: "notAdded", inLibrary: false },
  ]);

  expect(rowText()).toContain(`2${STATE_MONITORED}`);
  expect(rowText()).toContain(`1${STATE_UNMONITORED}`);
  expect(rowText()).toContain(`1${STATE_NOT_ADDED}`);
});

// Cove passes its list filter to the row. On an endless page it draws only the cards near the
// reader, and those are the only cards the row can count.
test.each([
  [undefined, "On this page"],
  [{ perPage: 0 }, "On screen"],
])("the row says which cards its counts cover, for the filter %o", async (filter, scope) => {
  showBadges();
  answering([{ state: "monitored", inLibrary: false }]);

  render(
    withQueryClient(
      <div>
        <WhisparrVideoLibraryRow totalCount={1} isLoading={false} filter={filter} />
        <WhisparrVideoCardBadge video={{ id: 1 }} />
      </div>,
    ),
  );
  await answered("video", [1]);

  expect(rowText()).toBe(`Whisparr${scope}1${STATE_MONITORED}`);
  expect(announced()).toContain(scope);
});

test("a list page of 40 cards sends nothing while the status is off, and one request once it is on", async () => {
  await pageOf(Array.from({ length: 40 }, () => ({ state: "monitored", inLibrary: false })));
  // The coalescer sends in the tick after a registration, so a request would have been sent by now.
  await act(async () => {
    await new Promise((resolve) => setTimeout(resolve));
  });
  expect(hostCalls).toHaveLength(0);

  const ids = Array.from({ length: 40 }, (_, index) => index + 1);
  act(toggleLibraryStatus);
  await answered("video", ids);

  // The one request is the badges' own. A second would be the row asking.
  expect(hostCalls).toHaveLength(1);
  expect(idsIn(hostCalls[0])).toEqual(ids);
  expect(rowText()).toContain(`40${STATE_MONITORED}`);
});

test("the row is absent until a reader asks for the status", async () => {
  await pageOf([{ state: "monitored", inLibrary: false }]);
  // Registered in the same tick as the page, so a registration from its card would fold into this
  // request.
  let release = (): void => undefined;
  act(() => {
    release = requestCardStatus("video", 99);
  });

  await waitFor(() => {
    expect(hostCalls).toHaveLength(1);
  });
  expect(idsIn(hostCalls[0])).toEqual([99]);
  expect(screen.queryByRole("status")).toBeNull();
  expect(screen.queryByText(WHISPARR_LOGO_NAME)).toBeNull();
  release();
});

// The server answers an unreached page either way: no card named, or every card of unknown status.
test.each([
  ["no card named", [null, null]],
  [
    "every card unknown",
    [
      { state: "statusUnknown", inLibrary: null },
      { state: "statusUnknown", inLibrary: null },
    ],
  ],
] as const)(
  "a page Whisparr could not be reached for states that on the row in place of figures, %s",
  async (_named, readings) => {
    showBadges();

    await pageOf([...readings], "instanceUnreachable");

    expect(noticeText("Cove could not reach Whisparr")).toBe(
      `Cove could not reach WhisparrCheck that Whisparr is running.${TRY_AGAIN}`,
    );
    expect(screen.queryByRole("heading", { name: WHISPARR_LOGO_NAME })).toBeNull();
    expect(announced()).toBe("Cove could not reach Whisparr. Check that Whisparr is running.");
  },
);

// Whisparr writes nothing in its log for a key it refuses, and reading again meets the same key.
test.each([
  [
    "keyRejected",
    "Whisparr refused the API key",
    "Copy the key from Whisparr's Settings → General into Settings → Extensions → Whisparr Sync.",
    0,
  ],
  [
    "instanceRefused",
    "Whisparr refused the request",
    "The reason is in Whisparr's System → Log Files.",
    1,
  ],
] as const)(
  "a page Whisparr refused says what to look at, %s",
  async (refusal, title, body, tryAgain) => {
    showBadges();

    await pageOf([null], refusal);

    expect(noticeText(title)).toContain(body);
    expect(screen.queryAllByRole("button", { name: TRY_AGAIN })).toHaveLength(tryAgain);
  },
);

// While the server holds a setup reading that found Whisparr unreachable, it answers every card
// read from it and sends nothing to Whisparr, so the setup is read again first.
test("a page Whisparr could not be reached for is read again from the row once Whisparr is back", async () => {
  const user = userEvent.setup();
  onRoute("GET", "access", FULL_ACCESS);
  showBadges();
  await pageOf([null, null], "instanceUnreachable");

  answerSetupReadAgain();
  answering([
    { state: "monitored", inLibrary: false },
    { state: "notAdded", inLibrary: false },
  ]);
  await user.click(screen.getByRole("button", { name: TRY_AGAIN }));

  await waitFor(() => {
    expect(rowText()).toContain(`1${STATE_MONITORED}`);
  });
  expect(rowText()).toContain(`1${STATE_NOT_ADDED}`);
  const reads = hostCalls.filter((call) => call.route !== "access");
  expect(reads.map((call) => `${call.method} ${call.route}`)).toEqual([
    "POST library/video/status",
    "POST setup/read-again",
    "POST library/video/status",
  ]);
  expect(idsIn(reads[2])).toEqual([1, 2]);
});

test("a page whose status request failed says so on the row and offers to read it again", async () => {
  const user = userEvent.setup();
  showBadges();
  onRoute("POST", "library/video/status", () => Promise.reject(new Error("nothing answered")));
  render(
    withQueryClient(
      <div>
        <WhisparrVideoLibraryRow totalCount={1} isLoading={false} />
        <WhisparrVideoCardBadge video={{ id: 1 }} />
      </div>,
    ),
  );
  await answered("video", [1]);

  expect(noticeText("Cove could not read the Whisparr status")).toBe(
    `Cove could not read the Whisparr status${TRY_AGAIN}`,
  );

  answerSetupReadAgain();
  answering([{ state: "monitored", inLibrary: false }]);
  await user.click(screen.getByRole("button", { name: TRY_AGAIN }));

  await waitFor(() => {
    expect(rowText()).toContain(`1${STATE_MONITORED}`);
  });
});

test("a page read only in part states why beside its figures, and blames no ID for the rest", async () => {
  const user = userEvent.setup();
  showBadges();
  onRoute("POST", "library/video/status", (call) =>
    idsIn(call).includes(1)
      ? libraryStatus({
          rows: [{ coveId: 1, reading: { state: "monitored", inLibrary: false } }],
          moreNotAnswered: true,
          source: "stashDb",
        })
      : Promise.reject(new Error("nothing answered")),
  );
  render(
    withQueryClient(
      <div>
        <WhisparrVideoLibraryRow totalCount={2} isLoading={false} />
        <WhisparrVideoCardBadge video={{ id: 1 }} />
        <WhisparrVideoCardBadge video={{ id: 2 }} />
      </div>,
    ),
  );
  await answered("video", [1, 2]);

  expect(rowText()).toContain(`1${STATE_MONITORED}`);
  expect(rowText()).not.toContain(NOT_LINKED_MARKER.label);
  expect(
    screen.getByRole("region", { name: "Cove could not read the Whisparr status" }),
  ).toBeDefined();
  expect(announced()).toContain("Cove could not read the Whisparr status.");

  answerSetupReadAgain();
  answering([
    { state: "monitored", inLibrary: false },
    { state: "notAdded", inLibrary: false },
  ]);
  await user.click(screen.getByRole("button", { name: TRY_AGAIN }));

  await waitFor(() => {
    expect(rowText()).toContain(`1${STATE_NOT_ADDED}`);
  });
  expect(screen.queryByRole("region")).toBeNull();
});

test("a page Whisparr stopped answering part way through counts no card as Unknown", async () => {
  showBadges();

  await pageOf(
    [
      { state: "monitored", inLibrary: false },
      { state: "statusUnknown", inLibrary: null },
    ],
    "instanceUnreachable",
  );

  expect(rowText()).toContain(`1${STATE_MONITORED}`);
  expect(screen.getByRole("region", { name: "Cove could not reach Whisparr" })).toBeDefined();
  expect(rowText()).not.toContain("Unknown");
});

// Reading again needs the same permission the refused read needed, so it would be refused too.
test("a page whose status read was refused for want of the Videos view permission says so and offers nothing to press", async () => {
  showBadges();
  onRoute("POST", "library/video/status", errorAnswer(403, permissionDenial("videos.read")));
  render(
    withQueryClient(
      <div>
        <WhisparrVideoLibraryRow totalCount={1} isLoading={false} />
        <WhisparrVideoCardBadge video={{ id: 1 }} />
      </div>,
    ),
  );
  await answered("video", [1]);

  const sentence =
    "Your Cove account cannot read Whisparr status. It needs the Videos view permission.";
  expect(rowText()).toBe(`Whisparr${sentence}`);
  expect(screen.queryByRole("region")).toBeNull();
  expect(announced()).toBe(sentence);
  expect(screen.queryByRole("button", { name: TRY_AGAIN })).toBeNull();
});

test.each([
  [true, 1],
  [false, 0],
])(
  "a page refused because nothing is connected links the settings tab only for an account that can open settings (%s)",
  async (canOpenSettings, links) => {
    onRoute("GET", "access", { canChangeWhisparr: true, canOpenSettings });
    showBadges();

    await pageOf([null, null], "noInstanceConnected");

    expect(noticeText("Whisparr is not connected")).toBe(
      "Whisparr is not connectedConnect it in Settings → Extensions → Whisparr Sync.",
    );
    await waitFor(() => {
      expect(
        screen.queryAllByRole("link", { name: "Settings → Extensions → Whisparr Sync" }),
      ).toHaveLength(links);
    });
  },
);

// Nothing refused the page, so the toolbar control states no reason. Without the row the reader is
// left with blank cards and nothing that says why.
test("a page where every card is Not linked still draws the row and its Not linked figure", async () => {
  showBadges();

  await pageOf([null, null]);

  expect(rowText()).toContain(`2${NOT_LINKED_MARKER.label}`);
});

// A kind's reason outlives its page. Read on another kind's page, it hid that page's row and blanked
// its cards while the toolbar control's reason no longer applied.
test("a refused page left behind does not hide another kind's Not linked page", async () => {
  showBadges();
  await pageOf([null], "noInstanceConnected");
  cleanup();

  onRoute("POST", "library/studio/status", (call) =>
    libraryStatus({
      kind: "studio",
      rows: idsIn(call).map((coveId) => ({ coveId, reading: null })),
      source: "stashDb",
    }),
  );
  render(
    withQueryClient(
      <div>
        <WhisparrStudioLibraryRow totalCount={2} isLoading={false} />
        <WhisparrStudioCardBadge studio={{ id: 1 }} />
        <WhisparrStudioCardBadge studio={{ id: 2 }} />
      </div>,
    ),
  );
  await answered("studio", [1, 2]);

  expect(rowText()).toContain(`2${NOT_LINKED_MARKER.label}`);
  expect(screen.getAllByText(NOT_LINKED_MARKER.label)).toHaveLength(3);
});

test("cards the instance answered nothing usable for are counted as unknown, not as absent", async () => {
  showBadges();

  await pageOf([
    { state: "statusUnknown", inLibrary: null },
    { state: "statusUnknown", inLibrary: null },
  ]);

  expect(rowText()).toContain(`2${STATE_STATUS_UNKNOWN}`);
  expect(rowText()).not.toContain(STATE_NOT_ADDED);
});

test("a file is counted beside the states it cross-cuts", async () => {
  showBadges();

  await pageOf([
    { state: "monitored", inLibrary: true },
    { state: "unmonitored", inLibrary: true },
  ]);

  expect(rowText()).toContain(`2${FILE_MARKER.label}`);
  expect(rowText()).toContain(`1${STATE_MONITORED}`);
  expect(rowText()).toContain(`1${STATE_UNMONITORED}`);
});

test("a figure is drawn only where a card on the page is in it", async () => {
  showBadges();

  await pageOf([{ state: "notAdded", inLibrary: false }]);

  expect(rowText()).toBe(`WhisparrOn this page1${STATE_NOT_ADDED}`);
});

// The host mounts a card slot in its grid display mode only. Turned on in another mode, the status
// changes nothing on screen unless the row says why.
test("a display mode that mounts no card says on the row where the status shows", async () => {
  showBadges();

  render(withQueryClient(<WhisparrVideoLibraryRow totalCount={4} isLoading={false} />));

  const sentence = "Select Grid to see Whisparr status on the cards.";
  await waitFor(() => {
    expect(rowText()).toBe(`${WHISPARR_LOGO_NAME}${sentence}`);
  });
  expect(announced()).toBe(sentence);
});

// Drawn before the first card, so the row does not appear above cards already on screen.
test("the row says it is checking while Cove still loads the page", () => {
  showBadges();

  render(withQueryClient(<WhisparrVideoLibraryRow totalCount={0} isLoading />));

  expect(rowText()).toBe(`Whisparr${CHECKING_WHISPARR}`);
});

// A filter that matched nothing registers no card either, and there Grid may already be showing.
test("a page with no cards draws no row", async () => {
  showBadges();

  render(withQueryClient(<WhisparrVideoLibraryRow totalCount={0} isLoading={false} />));
  await act(async () => {
    await new Promise((resolve) => setTimeout(resolve));
  });

  expect(screen.queryByText(WHISPARR_LOGO_NAME)).toBeNull();
  expect(announced()).toBe("");
});

// A group can hold only images, whose cards show no status in Grid mode either.
test("a group with no status on its cards says where the status shows, not to select Grid", async () => {
  showBadges();

  render(withQueryClient(<WhisparrVideoLibraryRow totalCount={4} listKey="groupitems" />));

  const sentence = "Whisparr status shows only on video cards in Grid.";
  await waitFor(() => {
    expect(rowText()).toBe(`${WHISPARR_LOGO_NAME}${sentence}`);
  });
  expect(announced()).toBe(sentence);
});

// Holding a file is a fact about one scene, and the exclusion list is read for scenes only. No answer
// on the studio path carries either, so a figure there would claim something never asked.
test("the studio row draws no file and no Excluded figure, because no studio answer carries either", async () => {
  onRoute("POST", "library/studio/status", (call) =>
    libraryStatus({
      kind: "studio",
      rows: idsIn(call).map((coveId) => ({
        coveId,
        reading: { state: "unmonitored", inLibrary: null },
      })),
      refusal: "none",
      moreNotAnswered: false,
    }),
  );
  showBadges();

  render(
    withQueryClient(
      <div>
        <WhisparrStudioLibraryRow totalCount={1} isLoading={false} />
        <WhisparrStudioCardBadge studio={{ id: 1 }} />
      </div>,
    ),
  );
  await answered("studio", [1]);

  expect(rowText()).toContain(`1${STATE_UNMONITORED}`);
  expect(rowText()).not.toContain(FILE_MARKER.label);
  expect(rowText()).not.toContain(STATE_EXCLUDED);
});

// A card carrying no id Whisparr could name is answered with nothing. Left out of every figure, the
// row accounts for fewer cards than the page holds and a reader cannot tell that from a read that
// went missing.
test("the row counts the cards nothing could be asked about, and the figure opens what to check", async () => {
  const user = userEvent.setup();
  showBadges();

  await pageOf([{ state: "monitored", inLibrary: false }, null, null]);

  const figure = screen.getByRole("button", { name: /^2\s*No usable ID$/ });
  const help =
    'Whisparr finds scenes only by StashDB ID. Check the IDs under "Remote IDs" on the video\'s Edit tab.';
  expect(rowText()).not.toContain(help);

  await user.click(figure);
  expect(figure.getAttribute("aria-expanded")).toBe("true");
  expect(rowText()).toContain(help);

  act(toggleLibraryStatus);
  expect(screen.queryByText(WHISPARR_LOGO_NAME)).toBeNull();
  act(toggleLibraryStatus);
  const shownAgain = await screen.findByRole("button", { name: /^2\s*No usable ID$/ });
  expect(shownAgain.getAttribute("aria-expanded")).toBe("true");
  expect(rowText()).toContain(help);

  await user.click(shownAgain);
  expect(shownAgain.getAttribute("aria-expanded")).toBe("false");
  expect(rowText()).not.toContain(help);
});

// A state drawn nowhere leaves the reader short of the page's own total with nothing naming the
// difference, which reads as a read that went missing.
test("the figures account for every card on the page", async () => {
  showBadges();

  await pageOf([
    { state: "monitored", inLibrary: false },
    { state: "unmonitored", inLibrary: false },
    { state: "notAdded", inLibrary: false },
    { state: "excluded", inLibrary: false },
    { state: "statusUnknown", inLibrary: null },
    null,
  ]);

  const text = rowText();
  // `Downloaded` is left out because it cross-cuts the states rather than partitioning them.
  const figure = (label: string) => Number(new RegExp(`(\\d+)${label}`).exec(text)?.[1] ?? NaN);
  const drawn = [
    figure(STATE_MONITORED),
    figure(STATE_UNMONITORED),
    figure(STATE_NOT_ADDED),
    figure(STATE_EXCLUDED),
    figure(STATE_STATUS_UNKNOWN),
    figure(NOT_LINKED_MARKER.label),
  ];

  expect(drawn, `the row read "${text}"`).toEqual([1, 1, 1, 1, 1, 1]);
  expect(drawn.reduce((total, one) => total + one, 0)).toBe(6);
});

// A page is answered a batch at a time, so a subtotal is on screen well before the read finishes.
// Drawn without a mark it reads exactly like a finished count. The fade never carries the meaning
// by itself, so the sentence is asserted with it: a reader who cannot see the difference still
// learns the figures are provisional.
//
// The two rounds are what a real page does: cards mount as the reader scrolls, so a later batch is
// still out while the first one's answers are already drawn. The second read is held open here.
test("the row says it is still counting, holds the figures back and announces only the settled count", async () => {
  const user = userEvent.setup();
  showBadges();
  let release = (): void => undefined;
  const held = new Promise<void>((resolve) => {
    release = resolve;
  });

  onRoute("POST", "library/video/status", async (call) => {
    if (!idsIn(call).includes(1)) await held;
    return libraryStatus({
      rows: idsIn(call).map((coveId) => ({
        coveId,
        reading: { state: "monitored", inLibrary: false },
      })),
    });
  });

  function Harness() {
    const [more, setMore] = useState(false);
    return (
      <div>
        <button
          type="button"
          onClick={() => {
            setMore(true);
          }}
        >
          mount more
        </button>
        <WhisparrVideoLibraryRow totalCount={2} isLoading={false} />
        <WhisparrVideoCardBadge key={1} video={{ id: 1 }} />
        {more ? <WhisparrVideoCardBadge key={2} video={{ id: 2 }} /> : null}
      </div>
    );
  }

  const { container } = render(withQueryClient(<Harness />));
  await answered("video", [1]);
  expect(rowText()).toContain(`1${STATE_MONITORED}`);
  expect(container.querySelector(".opacity-60")).toBeNull();
  expect(announced()).toBe(`On this page1 ${STATE_MONITORED}`);

  await user.click(screen.getByRole("button", { name: "mount more" }));

  expect(await screen.findByText(CHECKING_WHISPARR)).toBeDefined();
  expect(container.querySelector(".opacity-60")).not.toBeNull();
  // The row changes on every batch, so a live row would read out every subtotal.
  expect(announced(), "a subtotal was announced while a read was still out").toBe("");

  release();
  await answered("video", [1, 2]);
  await waitFor(() => {
    expect(announced()).toBe(`On this page2 ${STATE_MONITORED}`);
  });
});
