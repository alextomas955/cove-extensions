// @vitest-environment jsdom
import { afterEach, expect, test } from "vitest";
import { useState } from "react";
import { act, render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { onRoute } from "../common/lib/testHost";
import { libraryStatus } from "../common/lib/testAnswers";
import { withQueryClient } from "@cove-extensions/ui-shared/testQueryClient";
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

afterEach(() => {
  if (libraryStatusOn()) toggleLibraryStatus();
});

// On an endless page Cove draws only the cards near the user, and the row can count no others.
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

// A file is a fact about one scene, and Whisparr's exclusion list is read for scenes only.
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

// Without them the figures cover fewer cards than the page holds, which reads as a failed read.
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

test("the figures account for every card on the page", async () => {
  showBadges();

  await pageOf([
    { state: "monitored", inLibrary: true },
    { state: "monitored", inLibrary: false },
    { state: "unmonitored", inLibrary: true },
    { state: "notAdded", inLibrary: false },
    { state: "excluded", inLibrary: false },
    { state: "statusUnknown", inLibrary: null },
    null,
  ]);

  const text = rowText();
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
  expect(figure(FILE_MARKER.label)).toBe(2);
});

// Without a mark a subtotal reads like a finished count. The sentence is asserted with the fade,
// because the fade alone does not reach a screen reader. The second read is held open here.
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
  expect(announced(), "a subtotal was announced while a read was still out").toBe("");

  release();
  await answered("video", [1, 2]);
  await waitFor(() => {
    expect(announced()).toBe(`On this page2 ${STATE_MONITORED}`);
  });
});
