// @vitest-environment jsdom
// The control carries no visible label, so its `aria-label` and hover text are the only name it
// has.
//
// The host module is replaced by the scripted stand-in, because only a running host serves it.
import { afterEach, beforeEach, expect, test, vi } from "vitest";
import type { ComponentProps } from "react";
import { act, cleanup, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { onRoute, resetHost } from "../common/lib/testHost";
import { libraryStatus } from "../common/lib/testAnswers";
import type { LibraryCardKind } from "../wire";

vi.mock("@cove/runtime/api", () => import("../common/lib/testHost"));

const { WhisparrLibraryToggle } = await import("./WhisparrLibraryToggle");
const { requestCardStatus } = await import("./cardStatusStore");
const { libraryStatusOn, toggleLibraryStatus } = await import("./libraryToggleStore");
const { COULD_NOT_REACH_WHISPARR } = await import("../common/ui/copy");
const { HIDE_WHISPARR_STATUS, SHOW_WHISPARR_STATUS } = await import("./libraryCopy");

const NO_PLACE_FOR_A_BADGE =
  "Hide Whisparr status. Select Grid to see Whisparr status on the cards.";

const REFUSED = `${HIDE_WHISPARR_STATUS}. ${COULD_NOT_REACH_WHISPARR}`;

const teardowns: (() => void)[] = [];

beforeEach(() => {
  resetHost();
});

afterEach(() => {
  cleanup();
  // The card releases run before the boolean is restored, so the next test's first request begins
  // with no answer held and drops the reason this one established.
  while (teardowns.length > 0) teardowns.pop()?.();
  if (libraryStatusOn()) toggleLibraryStatus();
});

// What Cove gives the control on its Studios page.
const STUDIOS_PAGE = { pageKey: "studios", totalCount: 1, isLoading: false } as const;

// A card registers straight through the store: it is the store the control shares with the cards,
// not a card component, that carries the reason to it.
async function anOnControlBesideABlankCard(
  kind: LibraryCardKind = "studio",
  page: ComponentProps<typeof WhisparrLibraryToggle> = STUDIOS_PAGE,
): Promise<HTMLElement> {
  onRoute(
    "POST",
    `library/${kind}/status`,
    libraryStatus({ kind, rows: [{ coveId: 1, reading: null }], refusal: "instanceUnreachable" }),
  );
  act(() => {
    teardowns.push(requestCardStatus(kind, 1));
    toggleLibraryStatus();
  });
  render(<WhisparrLibraryToggle {...page} />);

  return screen.findByRole("button", { name: REFUSED });
}

// Cove names a list page by its page key, and a list inside a detail page by its list key.
test.each([
  ["studio", STUDIOS_PAGE],
  ["performer", { pageKey: "performers", totalCount: 1, isLoading: false }],
  ["video", { pageKey: "videos", totalCount: 1, isLoading: false }],
  ["video", { listKey: "videos", totalCount: 1 }],
  ["video", { listKey: "groupitems", totalCount: 1 }],
] as const)(
  "an on control states the reason of the blank %s card on its page, %o",
  async (kind, page) => {
    const button = await anOnControlBesideABlankCard(kind, page);

    expect(
      button.getAttribute("title"),
      "a card that drew no badge left the page with no reason on the control",
    ).toBe(REFUSED);
  },
);

test("an off control states no reason, however the read before it ended", async () => {
  const user = userEvent.setup();
  // Found by the reason first, so the case cannot pass on a control that never held one.
  const button = await anOnControlBesideABlankCard();

  await user.click(button);

  expect(
    button.getAttribute("aria-label"),
    "a control claiming nothing about any card still stated a reason for one",
  ).toBe(SHOW_WHISPARR_STATUS);
  expect(button.getAttribute("title")).toBe(SHOW_WHISPARR_STATUS);
});

test("the reason comes back with a second press, while the blank card is still on screen", async () => {
  const user = userEvent.setup();
  const button = await anOnControlBesideABlankCard();

  await user.click(button);
  await user.click(button);

  expect(
    button.getAttribute("aria-label"),
    "pressing the control off and on again lost the reason its own page established",
  ).toBe(REFUSED);
});

// The host reports cards on the page while none registered: a display mode with no card slot. A
// filter that matched nothing registers no card either, and there Grid is already showing.
test("a page with no cards gets no display-mode sentence", async () => {
  act(() => {
    toggleLibraryStatus();
  });
  const { rerender } = render(<WhisparrLibraryToggle {...STUDIOS_PAGE} />);
  // Found by the display-mode sentence first, so the case cannot pass before the control settled.
  const button = await screen.findByRole("button", { name: NO_PLACE_FOR_A_BADGE });

  rerender(<WhisparrLibraryToggle {...STUDIOS_PAGE} totalCount={0} />);

  expect(
    button.getAttribute("aria-label"),
    "the control told the reader to switch to Grid on a page with no cards",
  ).toBe(HIDE_WHISPARR_STATUS);
});

// The reason of a kind is held until its cards are read again, so a page on its way could state it.
test("a reason from a page the reader has left is not stated while the next page loads", async () => {
  await anOnControlBesideABlankCard();

  act(() => {
    teardowns.pop()?.();
  });
  cleanup();
  render(<WhisparrLibraryToggle {...STUDIOS_PAGE} isLoading />);

  expect(screen.getByRole("button", { name: HIDE_WHISPARR_STATUS })).toBeDefined();
});

test("a reason read for studio cards is not stated beside answered video cards", async () => {
  await anOnControlBesideABlankCard();
  cleanup();
  onRoute(
    "POST",
    "library/video/status",
    libraryStatus({ rows: [{ coveId: 2, reading: { state: "monitored", inLibrary: false } }] }),
  );
  act(() => {
    teardowns.push(requestCardStatus("video", 2));
  });

  render(<WhisparrLibraryToggle pageKey="videos" totalCount={1} isLoading={false} />);

  expect(await screen.findByRole("button", { name: HIDE_WHISPARR_STATUS })).toBeDefined();
});
