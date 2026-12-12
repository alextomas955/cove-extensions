// @vitest-environment jsdom
import { afterEach, beforeEach, expect, test, vi } from "vitest";
import { act, cleanup, render, screen, waitFor } from "@testing-library/react";

import { MARKER_NOT_LINKED, STATE_MONITORED, STATE_STATUS_UNKNOWN } from "../common/ui/copy";
import { callsTo, hostCalls, onRoute, resetHost } from "../common/lib/testHost";
import type { LibraryStatusView } from "../wire";
import {
  WhisparrPerformerCardBadge,
  WhisparrStudioCardBadge,
  WhisparrVideoCardBadge,
} from "./CardStatusBadge";
import { cardStatusSettled, requestCardStatus } from "./cardStatusStore";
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

function answering(rows: LibraryStatusView["rows"], source?: LibraryStatusView["source"]): void {
  for (const kind of ["studio", "video", "performer"]) {
    onRoute("POST", `library/${kind}/status`, {
      kind: "studio",
      rows,
      refusal: "none",
      moreNotAnswered: false,
      source,
    });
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
  "a %s badge rides its kind in the address, naming the Cove id and nothing else",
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
  },
);

test("nothing else the host object carries reaches the request at all", async () => {
  answering([]);
  showBadges();

  render(<WhisparrVideoCardBadge video={HOST_OBJECT} />);

  await waitFor(() => {
    expect(hostCalls).toHaveLength(1);
  });
  const sent = JSON.stringify({ ...hostCalls[0], query: hostCalls[0].query.toString() });
  for (const value of [HOST_OBJECT.name, HOST_OBJECT.externalId, ...HOST_OBJECT.providerIds]) {
    expect(sent, `the request carried ${value}`).not.toContain(value);
  }
});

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
  answering([{ coveId: 7, reading: { state: "monitored" } }]);
  showBadges();

  render(<WhisparrStudioCardBadge studio={HOST_OBJECT} />);
  expect(await screen.findByText(STATE_MONITORED)).toBeDefined();

  // The library holds no id Whisparr could name the studio by, so the instance was
  // never asked. Left blank, the card could not be told from one whose read is still in flight.
  answering([{ coveId: 8, reading: null }], "thePornDb");
  render(<WhisparrStudioCardBadge studio={{ ...HOST_OBJECT, id: 8 }} />);
  expect(await screen.findByText(MARKER_NOT_LINKED)).toBeDefined();
  expect(
    screen.getByTitle(
      "No usable ThePornDB link in Cove: none, or several that disagree. Your Whisparr finds studios only by ThePornDB, so it was never asked. Fix the link in Cove first.",
    ),
  ).toBeDefined();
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
  const marks = screen.getAllByRole("img", { name: "Downloaded" });
  expect(marks).toHaveLength(1);
  expect(marks[0].title).toBe("Downloaded");
});

test("a card whose status could not be read claims nothing at all", async () => {
  // What the server sends for a card whose batch was dropped or whose read failed: it is on the
  // list, and neither presence nor the monitored flag was established.
  answering([{ coveId: 7, reading: { state: "statusUnknown" } }]);
  showBadges();

  const { container } = render(<WhisparrStudioCardBadge studio={HOST_OBJECT} />);
  await waitFor(() => {
    expect(cardStatusSettled("studio", 7)).toBe(true);
  });

  // Not linked is the original defect: it claims the library holds no identifier, when the instance
  // was asked and did not answer. Unknown is the tally's word, and on the card it would report the
  // failed read as a status the instance gave.
  expect(screen.queryByText(MARKER_NOT_LINKED)).toBeNull();
  expect(screen.queryByText(STATE_STATUS_UNKNOWN)).toBeNull();
  expect(container.textContent).toBe("");
});
