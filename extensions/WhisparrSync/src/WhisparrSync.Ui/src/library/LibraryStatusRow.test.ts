// @vitest-environment jsdom
// The row is rendered beside the card badges it counts. Feeding the row its own numbers would let
// it agree with itself while the two surfaces disagreed on screen.
//
// The shared primitives and the host's authenticated request are mocked because each resolves only
// inside a consuming bundle.
import { afterEach, beforeEach, expect, test, vi } from "vitest";
import { act, createElement, useState, type ReactNode } from "react";

import { hostCalls, onRoute, resetHost, type HostCall } from "../common/lib/testHost";
import { jsonResponse } from "../common/lib/testResponses";
import { press, render } from "../common/lib/testRender";
import { FILE_MARKER, NOT_LINKED_MARKER } from "../common/ui/stateVocabularyLogic";
import {
  STATE_EXCLUDED,
  STATE_MONITORED,
  STATE_NOT_ADDED,
  STATE_STATUS_UNKNOWN,
  STATE_UNMONITORED,
  STILL_COUNTING,
} from "../common/ui/copy";
import type { LibraryCardReading, LibraryStatusView } from "../wire";

vi.mock("@cove-extensions/ui-shared", async () => {
  const { createElement: h } = await import("react");
  return {
    Spinner: () => h("span", null, "checking"),
    // The mark is rendered, not dropped: a stub that discards `icon` lets a pill that carries none
    // pass.
    StatusPill: (props: { children: ReactNode; icon?: ReactNode }) =>
      h("span", null, props.icon, props.children),
  };
});

vi.mock("@cove/runtime/api", () => import("../common/lib/testHost"));

const { WhisparrVideoLibraryRow, WhisparrStudioLibraryRow } = await import("./LibraryStatusRow");
const { WhisparrVideoCardBadge } = await import("./WhisparrVideoCardBadge");
const { WhisparrStudioCardBadge } = await import("./WhisparrEntityCardBadge");
const { libraryStatusOn, toggleLibraryStatus } = await import("./libraryToggleStore");

beforeEach(() => {
  resetHost();
});

afterEach(() => {
  if (libraryStatusOn()) toggleLibraryStatus();
});

function idsIn(call: HostCall): number[] {
  return (call.body as { coveIds: number[] }).coveIds;
}

// The generated client reads a reply across more microtask turns than one act flushes, so a
// render waits for the next task, by which every scripted reply has settled.
async function rendered(node: ReactNode): Promise<HTMLDivElement> {
  const container = await render(node);
  await act(() => new Promise((resume) => setTimeout(resume, 0)));
  return container;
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
    } satisfies LibraryStatusView),
  );
}

// The row and the cards are mounted together, as the host mounts them.
async function pageOf(readings: (LibraryCardReading | null)[]): Promise<HTMLDivElement> {
  answering(readings);
  return rendered(
    createElement(
      "div",
      null,
      createElement(WhisparrVideoLibraryRow),
      ...readings.map((_reading, index) =>
        createElement(WhisparrVideoCardBadge, { key: index, video: { id: index + 1 } }),
      ),
    ),
  );
}

test("the row counts the cards on the page and names what it counted", async () => {
  showBadges();

  const page = await pageOf([
    { excluded: false, present: true, monitored: true },
    { excluded: false, present: true, monitored: true },
    { excluded: false, present: true, monitored: false },
    { excluded: false, present: false, monitored: null },
  ]);

  const row = page.querySelector("[role=status]");
  expect(row?.textContent).toContain(`2${STATE_MONITORED}`);
  expect(row?.textContent).toContain(`1${STATE_UNMONITORED}`);
  expect(row?.textContent).toContain(`1${STATE_NOT_ADDED}`);
});

test("the row says its counts are the page's and not the library's", async () => {
  showBadges();

  const page = await pageOf([{ excluded: false, present: true, monitored: true }]);

  expect(page.querySelector("[role=status]")?.getAttribute("title")).toBe(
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
  const page = await pageOf([{ excluded: false, present: true, monitored: true }]);

  expect(page.querySelector("[role=status]")).toBeNull();
  expect(hostCalls).toEqual([]);
});

test("a page the extension cannot speak for draws no row of zeroes", async () => {
  showBadges();

  const page = await pageOf([null, null]);

  expect(page.querySelector("[role=status]")).toBeNull();
});

test("cards the instance answered nothing usable for are counted as unknown, not as absent", async () => {
  showBadges();

  const page = await pageOf([
    { excluded: false, present: null, monitored: null },
    { excluded: false, present: null, monitored: null },
  ]);

  const row = page.querySelector("[role=status]");
  expect(row?.textContent).toContain(`2${STATE_STATUS_UNKNOWN}`);
  expect(row?.textContent).toContain(`0${STATE_NOT_ADDED}`);
});

test("a file is counted beside the states it cross-cuts", async () => {
  showBadges();

  const page = await pageOf([
    { excluded: false, present: true, monitored: true, inLibrary: true },
    { excluded: false, present: true, monitored: false, inLibrary: true },
  ]);

  const row = page.querySelector("[role=status]");
  expect(row?.textContent).toContain(`2${FILE_MARKER.label}`);
  expect(row?.textContent).toContain(`1${STATE_MONITORED}`);
  expect(row?.textContent).toContain(`1${STATE_UNMONITORED}`);
});

test("the key keeps every entry at a count of zero, so it does not change as you page", async () => {
  showBadges();

  const page = await pageOf([{ excluded: false, present: false, monitored: null }]);

  const row = page.querySelector("[role=status]");
  expect(row?.textContent).toContain(`0${STATE_MONITORED}`);
  expect(row?.textContent).toContain(`0${STATE_UNMONITORED}`);
  expect(row?.textContent).toContain(`0${STATE_EXCLUDED}`);
  expect(row?.textContent).toContain(`0${FILE_MARKER.label}`);
});

test("the unknown state is drawn only where a card is in it", async () => {
  showBadges();

  const known = await pageOf([{ excluded: false, present: true, monitored: true }]);
  expect(known.querySelector("[role=status]")?.textContent).not.toContain(STATE_STATUS_UNKNOWN);
});

test("a display mode that mounts no card mounts no row either", async () => {
  showBadges();

  const page = await rendered(createElement(WhisparrVideoLibraryRow));

  expect(page.querySelector("[role=status]")).toBeNull();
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

  const page = await rendered(
    createElement(
      "div",
      null,
      createElement(WhisparrStudioLibraryRow),
      createElement(WhisparrStudioCardBadge, { studio: { id: 1 } }),
    ),
  );

  expect(page.textContent).toContain(STATE_UNMONITORED);
  expect(page.textContent).not.toContain(FILE_MARKER.label);
});

// A card carrying no id the connected generation could name is answered with nothing. Left out of
// every figure, the row accounts for fewer cards than the page holds and a reader cannot tell that
// from a read that went missing.
test("the row counts the cards nothing could be asked about", async () => {
  showBadges();
  const page = await pageOf([{ excluded: false, present: true, monitored: true }, null, null]);

  expect(page.textContent).toContain(NOT_LINKED_MARKER.label);
  const linked = new RegExp(`(\\d+)\\s*${NOT_LINKED_MARKER.label}`).exec(page.textContent);
  expect(linked?.[1]).toBe("2");
});

// A state drawn nowhere leaves the reader short of the page's own total with nothing naming the
// difference, which reads as a read that went missing.
test("the figures account for every card on the page", async () => {
  showBadges();

  const page = await pageOf([
    { excluded: false, present: true, monitored: true },
    { excluded: false, present: true, monitored: false },
    { excluded: false, present: false, monitored: null },
    { excluded: true, present: true, monitored: true },
    { excluded: false, present: null, monitored: null },
    null,
  ]);

  const text = page.querySelector("[role=status]")?.textContent ?? "";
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
  showBadges();
  let release!: () => void;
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
    return createElement(
      "div",
      null,
      createElement(
        "button",
        {
          type: "button",
          onClick: () => {
            setMore(true);
          },
        },
        "mount more",
      ),
      createElement(WhisparrVideoLibraryRow),
      createElement(WhisparrVideoCardBadge, { key: 1, video: { id: 1 } }),
      ...(more ? [createElement(WhisparrVideoCardBadge, { key: 2, video: { id: 2 } })] : []),
    );
  }

  const page = await rendered(createElement(Harness));
  expect(page.textContent).toContain(STATE_MONITORED);
  expect(page.querySelector(".opacity-60")).toBeNull();

  await press(page.querySelector("button"));

  expect(page.querySelector(".opacity-60")).not.toBeNull();
  expect(page.textContent).toContain(STILL_COUNTING);
  release();
});
