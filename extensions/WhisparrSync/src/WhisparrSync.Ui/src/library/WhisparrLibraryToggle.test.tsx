// @vitest-environment jsdom
// The control carries no visible label, so its `aria-label` and hover text are the only name it
// has.
//
// The host module is replaced by the scripted stand-in, because only a running host serves it.
import { afterEach, beforeEach, expect, test, vi } from "vitest";
import { act, cleanup, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { onRoute, resetHost } from "../common/lib/testHost";

vi.mock("@cove/runtime/api", () => import("../common/lib/testHost"));

const { WhisparrLibraryToggle } = await import("./WhisparrLibraryToggle");
const { requestCardStatus } = await import("./cardStatusStore");
const { libraryStatusOn, toggleLibraryStatus } = await import("./libraryToggleStore");
const { COULD_NOT_REACH_WHISPARR, HIDE_WHISPARR_STATUS, SHOW_WHISPARR_STATUS } =
  await import("../common/ui/copy");

const NO_PLACE_FOR_A_BADGE =
  "Hide Whisparr status. Cards show a Whisparr status only in Grid mode. Select Grid to see it.";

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

// A card registers straight through the store: it is the store the control shares with the cards,
// not a card component, that carries the reason to it.
async function anOnControlBesideABlankStudioCard(): Promise<HTMLElement> {
  onRoute("POST", "library/studio/status", {
    kind: "studio",
    rows: [{ coveId: 1, reading: null }],
    refusal: "instanceUnreachable",
    moreNotAnswered: false,
  });
  act(() => {
    teardowns.push(requestCardStatus("studio", 1));
    toggleLibraryStatus();
  });
  render(<WhisparrLibraryToggle totalCount={1} isLoading={false} />);

  return screen.findByRole("button", { name: REFUSED });
}

test("an on control states the page's reason while a blank card of that kind is on screen", async () => {
  const button = await anOnControlBesideABlankStudioCard();

  expect(button.getAttribute("aria-pressed")).toBe("true");
  expect(
    button.getAttribute("title"),
    "a card that drew no badge left the page with no reason on the control",
  ).toBe(REFUSED);
});

test("an off control states no reason, however the read before it ended", async () => {
  const user = userEvent.setup();
  // Found by the reason first, so the case cannot pass on a control that never held one.
  const button = await anOnControlBesideABlankStudioCard();

  await user.click(button);

  expect(button.getAttribute("aria-pressed")).toBe("false");
  expect(
    button.getAttribute("aria-label"),
    "a control claiming nothing about any card still stated a reason for one",
  ).toBe(SHOW_WHISPARR_STATUS);
  expect(button.getAttribute("title")).toBe(SHOW_WHISPARR_STATUS);
});

test("the reason comes back with a second press, while the blank card is still on screen", async () => {
  const user = userEvent.setup();
  const button = await anOnControlBesideABlankStudioCard();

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
  const { rerender } = render(<WhisparrLibraryToggle totalCount={4} isLoading={false} />);
  // Found by the display-mode sentence first, so the case cannot pass before the control settled.
  const button = await screen.findByRole("button", { name: NO_PLACE_FOR_A_BADGE });

  rerender(<WhisparrLibraryToggle totalCount={0} isLoading={false} />);

  expect(
    button.getAttribute("aria-label"),
    "the control told the reader to switch to Grid on a page with no cards",
  ).toBe(HIDE_WHISPARR_STATUS);
});

test("a reason from a list page the reader has left is not stated on the next one", async () => {
  await anOnControlBesideABlankStudioCard();
  onRoute("POST", "library/video/status", {
    kind: "video",
    rows: [{ coveId: 2, reading: { state: "monitored" } }],
    refusal: "none",
    moreNotAnswered: false,
  });

  act(() => {
    teardowns.pop()?.();
    teardowns.push(requestCardStatus("video", 2));
  });

  expect(await screen.findByRole("button", { name: HIDE_WHISPARR_STATUS })).toBeDefined();
});
