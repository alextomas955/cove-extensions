// @vitest-environment jsdom
import { afterEach, beforeEach, expect, test, vi } from "vitest";
import { useState } from "react";
import { act, cleanup, render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { onRoute, resetHost } from "../common/lib/testHost";
import { libraryStatus } from "../common/lib/testAnswers";
import { withQueryClient } from "../common/lib/testQueryClient";
import { FILE_MARKER, NOT_LINKED_MARKER } from "../common/ui/stateVocabularyLogic";
import {
  STATE_EXCLUDED,
  STATE_MONITORED,
  STATE_NOT_ADDED,
  STATE_STATUS_UNKNOWN,
  STATE_UNMONITORED,
  WHISPARR_LOGO_NAME,
} from "../common/ui/copy";
import { WhisparrStudioCardBadge, WhisparrVideoCardBadge } from "./CardStatusBadge";
import { WhisparrStudioLibraryRow, WhisparrVideoLibraryRow } from "./LibraryStatusRow";
import { libraryStatusOn, toggleLibraryStatus } from "./libraryToggleStore";
import { CHECKING_WHISPARR } from "./libraryCopy";
import {
  announced,
  rowText,
  answered,
  idsIn,
  showBadges,
  pageOf,
  showCards,
  answering,
} from "./testLibraryRow";

vi.mock("@cove/runtime/api", () => import("../common/lib/testHost"));

beforeEach(() => {
  resetHost();
});

afterEach(() => {
  cleanup();
  if (libraryStatusOn()) toggleLibraryStatus();
});

// Cove passes its list filter to the row. On an endless page it draws only the cards near the
// reader, and those are the only cards the row can count.
test.each([
  [undefined, "On this page"],
  [{ perPage: 0 }, "On screen"],
])("the row says which cards its counts cover, for the filter %o", async (filter, scope) => {
  showBadges();
  answering([{ state: "monitored", inLibrary: false }]);

  await showCards([1], filter);

  expect(rowText()).toBe(`Whisparr${scope}1${STATE_MONITORED}`);
  expect(announced()).toContain(scope);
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

  expect(drawn, `the row read "${text}"`).toEqual([2, 1, 1, 1, 1, 1]);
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
