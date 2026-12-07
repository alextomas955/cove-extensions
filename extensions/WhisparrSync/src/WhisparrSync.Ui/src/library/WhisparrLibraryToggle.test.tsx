// @vitest-environment jsdom
// The control carries no visible label, so its `aria-label` and hover text are the only name it
// has.
//
// The host's authenticated request is mocked because it resolves only inside a consuming bundle.
import { afterEach, beforeEach, expect, test, vi } from "vitest";
import { act, cleanup, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { onRoute, resetHost } from "../common/lib/testHost";

vi.mock("@cove/runtime/api", () => import("../common/lib/testHost"));

const { WhisparrLibraryToggle } = await import("./WhisparrLibraryToggle");
const { requestCardStatus } = await import("./cardStatusStore");
const { libraryStatusOn, toggleLibraryStatus } = await import("./libraryToggleStore");
const { HIDE_WHISPARR_STATUS, SHOW_WHISPARR_STATUS, WHISPARR_STATUS_COULD_NOT_BE_READ } =
  await import("../common/ui/copy");

const REFUSED = `${HIDE_WHISPARR_STATUS}. ${WHISPARR_STATUS_COULD_NOT_BE_READ}`;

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

// A card registers straight through the store: the control reads no slot context, so it is the
// store it shares with the cards, not a card component, that carries the reason to it.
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
  render(<WhisparrLibraryToggle />);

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
