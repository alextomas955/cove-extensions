// @vitest-environment jsdom
// The row is rendered beside the card badges it counts. Feeding the row its own numbers would let
// it agree with itself while the two surfaces disagreed on screen.
//
// The shared primitives and the host's authenticated request are mocked because each resolves only
// inside a consuming bundle.
import { afterEach, beforeEach, expect, test, vi } from "vitest";
import { useState, type ReactNode } from "react";
import { act, cleanup, render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { hostCalls, onRoute, resetHost, type HostCall } from "../common/lib/testHost";
import { jsonResponse } from "../common/lib/testResponses";
import { FILE_MARKER, NOT_LINKED_MARKER } from "../common/ui/stateVocabularyLogic";
import {
  STATE_EXCLUDED,
  STATE_MONITORED,
  STATE_NOT_ADDED,
  STATE_STATUS_UNKNOWN,
  STATE_UNMONITORED,
  STILL_COUNTING,
} from "../common/ui/copy";
import type { LibraryCardKind, LibraryCardReading, LibraryStatusView } from "../wire";

vi.mock("@cove-extensions/ui-shared", () => ({
  Spinner: () => <span>checking</span>,
  // The mark is rendered, not dropped: a stub that discards `icon` lets a pill that carries none
  // pass.
  StatusPill: (props: { children: ReactNode; icon?: ReactNode; title?: string }) => (
    <span title={props.title}>
      {props.icon}
      {props.children}
    </span>
  ),
}));

vi.mock("@cove/runtime/api", () => import("../common/lib/testHost"));

const { WhisparrVideoLibraryRow, WhisparrStudioLibraryRow } = await import("./LibraryStatusRow");
const { WhisparrVideoCardBadge } = await import("./WhisparrVideoCardBadge");
const { WhisparrStudioCardBadge } = await import("./WhisparrEntityCardBadge");
const { libraryStatusOn, toggleLibraryStatus } = await import("./libraryToggleStore");
const { cardStatusSettled, requestCardStatus } = await import("./cardStatusStore");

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

function answering(readings: (LibraryCardReading | null)[]): void {
  onRoute("POST", "library/video/status", (call) =>
    jsonResponse({
      kind: "video",
      rows: idsIn(call).map((coveId, index) => ({ coveId, reading: readings[index] ?? null })),
      refusal: "none",
      moreNotAnswered: false,
      source: "stashDb",
    } satisfies LibraryStatusView),
  );
}

async function answered(kind: LibraryCardKind, coveIds: number[]): Promise<void> {
  await waitFor(() => {
    expect(coveIds.every((coveId) => cardStatusSettled(kind, coveId))).toBe(true);
  });
}

// The row and the cards are mounted together, as the host mounts them.
async function pageOf(readings: (LibraryCardReading | null)[]): Promise<void> {
  answering(readings);
  const ids = readings.map((_reading, index) => index + 1);
  render(
    <div>
      <WhisparrVideoLibraryRow />
      {ids.map((id) => (
        <WhisparrVideoCardBadge key={id} video={{ id }} />
      ))}
    </div>,
  );
  if (libraryStatusOn()) await answered("video", ids);
}

function rowText(): string {
  return screen.getByRole("status").textContent;
}

test("the row counts the cards on the page and names what it counted", async () => {
  showBadges();

  await pageOf([
    { excluded: false, present: true, monitored: true },
    { excluded: false, present: true, monitored: true },
    { excluded: false, present: true, monitored: false },
    { excluded: false, present: false, monitored: null },
  ]);

  expect(rowText()).toContain(`2${STATE_MONITORED}`);
  expect(rowText()).toContain(`1${STATE_UNMONITORED}`);
  expect(rowText()).toContain(`1${STATE_NOT_ADDED}`);
});

test("the row says its counts are the page's and not the library's", async () => {
  showBadges();

  await pageOf([{ excluded: false, present: true, monitored: true }]);

  expect(screen.getByRole("status").getAttribute("title")).toBe(
    "These counts are for the cards on this page, not for the whole library.",
  );
});

test("the row asks for nothing of its own", async () => {
  showBadges();

  await pageOf([{ excluded: false, present: true, monitored: true }]);

  // One request for the whole page, which is the badges' own. A second would be the row asking.
  expect(hostCalls).toHaveLength(1);
});

test("the row is absent until a reader asks for the status", async () => {
  await pageOf([{ excluded: false, present: true, monitored: true }]);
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
  release();
});

test("a page the extension cannot speak for draws no row of zeroes", async () => {
  showBadges();

  await pageOf([null, null]);

  expect(screen.queryByRole("status")).toBeNull();
});

test("cards the instance answered nothing usable for are counted as unknown, not as absent", async () => {
  showBadges();

  await pageOf([
    { excluded: false, present: null, monitored: null },
    { excluded: false, present: null, monitored: null },
  ]);

  expect(rowText()).toContain(`2${STATE_STATUS_UNKNOWN}`);
  expect(rowText()).toContain(`0${STATE_NOT_ADDED}`);
});

test("a file is counted beside the states it cross-cuts", async () => {
  showBadges();

  await pageOf([
    { excluded: false, present: true, monitored: true, inLibrary: true },
    { excluded: false, present: true, monitored: false, inLibrary: true },
  ]);

  expect(rowText()).toContain(`2${FILE_MARKER.label}`);
  expect(rowText()).toContain(`1${STATE_MONITORED}`);
  expect(rowText()).toContain(`1${STATE_UNMONITORED}`);
});

test("the key keeps every entry at a count of zero, so it does not change as you page", async () => {
  showBadges();

  await pageOf([{ excluded: false, present: false, monitored: null }]);

  expect(rowText()).toContain(`0${STATE_MONITORED}`);
  expect(rowText()).toContain(`0${STATE_UNMONITORED}`);
  expect(rowText()).toContain(`0${STATE_EXCLUDED}`);
  expect(rowText()).toContain(`0${FILE_MARKER.label}`);
});

test("the unknown state is drawn only where a card is in it", async () => {
  showBadges();

  await pageOf([{ excluded: false, present: true, monitored: true }]);

  expect(rowText()).toContain(`1${STATE_MONITORED}`);
  expect(rowText()).not.toContain(STATE_STATUS_UNKNOWN);
});

test("a display mode that mounts no card mounts no row either", () => {
  showBadges();

  render(<WhisparrVideoLibraryRow />);

  expect(screen.queryByRole("status")).toBeNull();
});

// Holding a file is a fact about one scene. No answer on the studio path carries one, so a figure
// there would read as none held when nothing was ever asked.
test("the studio row draws no file figure, because no studio answer carries one", async () => {
  onRoute("POST", "library/studio/status", (call) =>
    jsonResponse({
      kind: "studio",
      rows: idsIn(call).map((coveId) => ({
        coveId,
        reading: { excluded: false, present: true, monitored: false, inLibrary: null },
      })),
      refusal: "none",
      moreNotAnswered: false,
    } satisfies LibraryStatusView),
  );
  showBadges();

  render(
    <div>
      <WhisparrStudioLibraryRow />
      <WhisparrStudioCardBadge studio={{ id: 1 }} />
    </div>,
  );
  await answered("studio", [1]);

  expect(rowText()).toContain(`1${STATE_UNMONITORED}`);
  expect(rowText()).not.toContain(FILE_MARKER.label);
});

// A card carrying no id Whisparr could name is answered with nothing. Left out of every figure, the
// row accounts for fewer cards than the page holds and a reader cannot tell that from a read that
// went missing.
test("the row counts the cards nothing could be asked about, and it and they name the link they lack", async () => {
  showBadges();

  await pageOf([{ excluded: false, present: true, monitored: true }, null, null]);

  expect(rowText()).toContain(`2${NOT_LINKED_MARKER.label}`);
  // The row's figure and the two cards' chips.
  expect(
    screen.getAllByTitle(
      "No usable StashDB link in Cove: none, or several that disagree. Your Whisparr finds scenes only by StashDB, so it was never asked. Fix the link in Cove first.",
    ),
  ).toHaveLength(3);
});

// A state drawn nowhere leaves the reader short of the page's own total with nothing naming the
// difference, which reads as a read that went missing.
test("the figures account for every card on the page", async () => {
  showBadges();

  await pageOf([
    { excluded: false, present: true, monitored: true },
    { excluded: false, present: true, monitored: false },
    { excluded: false, present: false, monitored: null },
    { excluded: true, present: true, monitored: true },
    { excluded: false, present: null, monitored: null },
    null,
  ]);

  const text = rowText();
  // `In library` is left out because it cross-cuts the states rather than partitioning them.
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
test("the row says it is still counting and holds the figures back while a read is still out", async () => {
  const user = userEvent.setup();
  showBadges();
  let release = (): void => undefined;
  const held = new Promise<void>((resolve) => {
    release = resolve;
  });

  onRoute("POST", "library/video/status", async (call) => {
    if (!idsIn(call).includes(1)) await held;
    return jsonResponse({
      kind: "video",
      rows: idsIn(call).map((coveId) => ({
        coveId,
        reading: { excluded: false, present: true, monitored: true, inLibrary: false },
      })),
      refusal: "none",
      moreNotAnswered: false,
    } satisfies LibraryStatusView);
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
        <WhisparrVideoLibraryRow />
        <WhisparrVideoCardBadge key={1} video={{ id: 1 }} />
        {more ? <WhisparrVideoCardBadge key={2} video={{ id: 2 }} /> : null}
      </div>
    );
  }

  const { container } = render(<Harness />);
  await answered("video", [1]);
  expect(rowText()).toContain(`1${STATE_MONITORED}`);
  expect(container.querySelector(".opacity-60")).toBeNull();

  await user.click(screen.getByRole("button", { name: "mount more" }));

  expect(await screen.findByText(STILL_COUNTING)).toBeDefined();
  expect(container.querySelector(".opacity-60")).not.toBeNull();
  release();
});
