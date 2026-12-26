// @vitest-environment jsdom
import { afterEach, beforeEach, expect, test, vi } from "vitest";
import { Profiler } from "react";
import { act, cleanup, render, screen, waitFor } from "@testing-library/react";

import userEvent from "@testing-library/user-event";

import {
  MARKER_NOT_LINKED,
  STATE_MONITORED,
  STATE_NOT_ADDED,
  STATE_STATUS_UNKNOWN,
  WORKING_IN_WHISPARR,
} from "../common/ui/copy";
import { callsTo, hostCalls, neverAnswers, onRoute, resetHost } from "../common/lib/testHost";
import { jobStatus, libraryStatus } from "../common/lib/testAnswers";
import { announceCardsChanged, announceWhenRunEnds } from "../common/lib/cardsChanged";
import type { LibraryStatusView } from "../wire";
import {
  WhisparrPerformerCardBadge,
  WhisparrStudioCardBadge,
  WhisparrVideoCardBadge,
} from "./CardStatusBadge";
import { cardStatusOf, registerStatusRow, requestCardStatus } from "./cardStatusStore";
import { libraryStatusOn, toggleLibraryStatus } from "./libraryToggleStore";

vi.mock("@cove/runtime/api", () => import("../common/lib/testHost"));

// A host object as the slot delivers one. The identity rows and title beside the Cove id are what
// the browser must not send anywhere.
const HOST_OBJECT = {
  id: 7,
  name: "A studio nobody outside this library knows about",
  externalId: "an-identity-row-value",
  providerIds: ["another-identity-row-value"],
};

beforeEach(() => {
  resetHost();
});

afterEach(() => {
  cleanup();
  if (libraryStatusOn()) toggleLibraryStatus();
});

function answering(
  rows: LibraryStatusView["rows"],
  source: LibraryStatusView["source"] = null,
): void {
  for (const kind of ["studio", "video", "performer"] as const) {
    onRoute("POST", `library/${kind}/status`, libraryStatus({ kind, rows, source }));
  }
}

function showBadges(): void {
  if (!libraryStatusOn()) toggleLibraryStatus();
}

test.each([
  ["studio", (host: typeof HOST_OBJECT) => <WhisparrStudioCardBadge studio={host} />],
  ["video", (host: typeof HOST_OBJECT) => <WhisparrVideoCardBadge video={host} />],
  ["performer", (host: typeof HOST_OBJECT) => <WhisparrPerformerCardBadge performer={host} />],
])(
  "a %s badge rides its kind in the address, naming the Cove id and nothing else the host gave it",
  async (kind, badge) => {
    answering([]);
    showBadges();

    render(badge(HOST_OBJECT));

    await waitFor(() => {
      expect(callsTo("POST", `library/${kind}/status`)).toHaveLength(1);
    });
    expect(hostCalls).toHaveLength(1);
    // The whole body, so a member nobody thought to forbid fails here too.
    expect(hostCalls[0].body).toEqual({ coveIds: [7] });
    expect(hostCalls[0].query.toString()).toBe("");
  },
);

test("a badge sends nothing at all until a reader asks for the badges", async () => {
  answering([]);

  const { container } = render(<WhisparrStudioCardBadge studio={HOST_OBJECT} />);
  // Registered in the same tick as the badge, so a registration from the badge would fold into
  // this request.
  let release = (): void => undefined;
  act(() => {
    release = requestCardStatus("studio", 99);
  });

  await waitFor(() => {
    expect(hostCalls).toHaveLength(1);
  });
  expect(hostCalls[0].body).toEqual({ coveIds: [99] });
  expect(container.textContent).toBe("");
  release();
});

test("the answered reading is drawn on the card, and a row with none says it is not linked", async () => {
  answering([{ coveId: 7, reading: { state: "monitored", inLibrary: null } }]);
  showBadges();

  render(<WhisparrStudioCardBadge studio={HOST_OBJECT} />);
  expect(await screen.findByText(STATE_MONITORED)).toBeDefined();

  // The library holds no id Whisparr could name the studio by, so the instance was
  // never asked. Left blank, the card could not be told from one whose read is still in flight.
  answering([{ coveId: 8, reading: null }], "thePornDb");
  render(<WhisparrStudioCardBadge studio={{ ...HOST_OBJECT, id: 8 }} />);
  expect(await screen.findByText(MARKER_NOT_LINKED)).toBeDefined();
  const reason =
    'Cove has no usable ThePornDB ID for this studio. Whisparr finds studios only by ThePornDB ID. Check the IDs under "Remote IDs" in the studio\'s Edit dialog.';
  // Reachable by keyboard and touch, not only on hover: the chip takes focus and is described by it.
  const chip = screen.getByTitle(reason);
  await userEvent.tab();
  expect(document.activeElement).toBe(chip);
  expect(screen.getByRole("button", { name: MARKER_NOT_LINKED, description: reason })).toBe(chip);
});

test("a scene Whisparr has the file for carries the Downloaded mark beside its state", async () => {
  answering([
    { coveId: 7, reading: { state: "monitored", inLibrary: true } },
    { coveId: 8, reading: { state: "monitored", inLibrary: false } },
  ]);
  showBadges();

  render(<WhisparrVideoCardBadge video={HOST_OBJECT} />);
  render(<WhisparrVideoCardBadge video={{ ...HOST_OBJECT, id: 8 }} />);

  expect(await screen.findAllByText(STATE_MONITORED)).toHaveLength(2);
  expect(screen.getAllByText("Downloaded")).toHaveLength(1);
});

// The card's height is the line's, so a line that came and went would move every card on the page.
test("a card on a list page keeps an empty line until its status arrives, and after a read that failed", async () => {
  let fail = (_reason: Error): void => undefined;
  onRoute(
    "POST",
    "library/video/status",
    () =>
      new Promise((_resolve, reject) => {
        fail = reject;
      }),
  );
  showBadges();
  const release = registerStatusRow("video");

  const { container } = render(<WhisparrVideoCardBadge video={HOST_OBJECT} />);
  expect(container.childElementCount).toBe(1);
  expect(container.textContent).toBe("");

  await waitFor(() => {
    expect(hostCalls).toHaveLength(1);
  });
  fail(new Error("nothing answered"));
  await waitFor(() => {
    expect(cardStatusOf("video", 7).settled).toBe(true);
  });
  expect(container.childElementCount).toBe(1);
  expect(container.textContent).toBe("");
  act(release);
});

// Nothing on such a page can fill the line: it has no control that reads again, or no read can
// answer until the connection changes.
test.each([
  ["on a page with no status row", false, "instanceUnreachable"],
  ["while nothing is connected", true, "noInstanceConnected"],
] as const)("a card gives its empty line up %s", async (_where, onAListPage, refusal) => {
  onRoute("POST", "library/video/status", libraryStatus({ refusal }));
  showBadges();
  const release = onAListPage ? registerStatusRow("video") : () => undefined;

  const { container } = render(<WhisparrVideoCardBadge video={HOST_OBJECT} />);
  await waitFor(() => {
    expect(cardStatusOf("video", 7).settled).toBe(true);
  });

  expect(container.childElementCount).toBe(0);
  act(release);
});

// What the instance last answered still stands: the card reports a state that was read. A card of
// unknown status is one the page's reason is about, so it draws no mark of its own.
test("a page Whisparr stopped answering part way through draws the states it read, and no Unknown", async () => {
  onRoute(
    "POST",
    "library/video/status",
    libraryStatus({
      rows: [
        { coveId: 7, reading: { state: "monitored", inLibrary: null } },
        { coveId: 8, reading: { state: "statusUnknown", inLibrary: null } },
      ],
      refusal: "instanceUnreachable",
    }),
  );
  showBadges();

  const { container } = render(
    <>
      <WhisparrVideoCardBadge video={HOST_OBJECT} />
      <WhisparrVideoCardBadge video={{ ...HOST_OBJECT, id: 8 }} />
    </>,
  );

  expect(await screen.findByText(STATE_MONITORED)).toBeDefined();
  expect(container.textContent).toBe(STATE_MONITORED);
});

// The state on screen describes a moment the run is in the middle of leaving.
test("a card a run is working through says so, whether or not its status was read, until the run ends", async () => {
  answering([{ coveId: 7, reading: { state: "notAdded", inLibrary: null } }]);
  onRoute("GET", "job-status/job-1", jobStatus("completed"));
  showBadges();
  const read = render(<WhisparrVideoCardBadge video={HOST_OBJECT} />).container;
  expect(await screen.findByText(STATE_NOT_ADDED)).toBeDefined();
  onRoute("POST", "library/video/status", neverAnswers);
  const unread = render(<WhisparrVideoCardBadge video={{ ...HOST_OBJECT, id: 8 }} />).container;

  let run: Promise<unknown> = Promise.resolve();
  act(() => {
    run = announceWhenRunEnds("video", [7, 8], "job-1");
  });
  expect(read.textContent).toBe(WORKING_IN_WHISPARR);
  expect(unread.textContent).toBe(WORKING_IN_WHISPARR);

  answering([
    { coveId: 7, reading: { state: "monitored", inLibrary: null } },
    { coveId: 8, reading: { state: "monitored", inLibrary: null } },
  ]);
  await act(() => run);
  expect(await screen.findAllByText(STATE_MONITORED)).toHaveLength(2);
  expect(read.textContent).toBe(STATE_MONITORED);
  expect(unread.textContent).toBe(STATE_MONITORED);
});

test("a new answer for one card of a page of 40 draws that card again and no other", async () => {
  const ids = Array.from({ length: 40 }, (_, index) => index + 1);
  const rows = ids.map((coveId) => ({
    coveId,
    reading: { state: "notAdded", inLibrary: null } as const,
  }));
  answering(rows);
  showBadges();
  const drawn: string[] = [];
  render(
    ids.map((id) => (
      <Profiler key={id} id={String(id)} onRender={(card) => drawn.push(card)}>
        <WhisparrVideoCardBadge video={{ id }} />
      </Profiler>
    )),
  );
  expect(await screen.findAllByText(STATE_NOT_ADDED)).toHaveLength(40);

  drawn.length = 0;
  answering([{ coveId: 7, reading: { state: "monitored", inLibrary: null } }]);
  act(() => {
    announceCardsChanged("video", [7]);
  });
  expect(await screen.findByText(STATE_MONITORED)).toBeDefined();

  expect([...new Set(drawn)]).toEqual(["7"]);
});

// What the server sends for a card whose batch was dropped or whose read failed: it is on the list,
// and neither presence nor the monitored flag was established.
test("a card whose status could not be read draws Unknown, the word the row counts it under", async () => {
  answering([{ coveId: 7, reading: { state: "statusUnknown", inLibrary: null } }]);
  showBadges();

  const { container } = render(<WhisparrStudioCardBadge studio={HOST_OBJECT} />);
  await waitFor(() => {
    expect(cardStatusOf("studio", 7).settled).toBe(true);
  });

  expect(container.textContent).toBe(STATE_STATUS_UNKNOWN);
});
