// @vitest-environment jsdom
import { afterEach, beforeEach, expect, test, vi } from "vitest";
import { act, render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { withQueryClient } from "@cove-extensions/ui-shared/testQueryClient";

import { stateSelectionResult } from "../common/lib/selectionResultStore";
import { callsTo, onRoute } from "../common/lib/testHost";
import { WhisparrStudioLibraryRow, WhisparrVideoLibraryRow } from "./LibraryStatusRow";
import { libraryStatusOn, toggleLibraryStatus } from "./libraryToggleStore";

vi.mock("@cove/runtime/components", () => ({ navigateToUrl: () => true }));

const LINE = "Monitor 6 scenes: 5 scenes monitored, 1 skipped (not in Whisparr).";

function stateResult(line = "5 scenes monitored, 1 skipped (not in Whisparr)."): void {
  stateSelectionResult({
    kind: "video",
    page: "/videos",
    title: "Monitor 6 scenes",
    run: { kind: "partly", failed: false, line },
  });
}

beforeEach(() => {
  window.history.pushState(null, "", "/videos");
  onRoute("GET", "access", {
    canChangeWhisparr: true,
    canConfigure: true,
    canOpenSettings: true,
    canEditVideos: true,
  });
});

afterEach(() => {
  act(() => stateSelectionResult(null));
});

const videosRow = () => withQueryClient(<WhisparrVideoLibraryRow totalCount={0} />);

const stated = () => screen.getAllByRole("status").map((region) => region.textContent);

test("the result stands on the page of its kind, with the status hidden, until it is dismissed", async () => {
  expect(libraryStatusOn()).toBe(false);
  render(
    <>
      {videosRow()}
      {withQueryClient(<WhisparrStudioLibraryRow totalCount={0} />)}
    </>,
  );
  expect(stated()).toEqual(["", ""]);

  act(() => stateResult());
  expect(stated()).toEqual([LINE, ""]);

  await userEvent.click(screen.getByRole("button", { name: "Dismiss" }));
  expect(stated()).toEqual(["", ""]);
});

test("the result stands below the status and stays when the status is hidden", () => {
  act(toggleLibraryStatus);
  render(videosRow());
  act(() => stateResult());
  expect(stated()).toEqual(["", LINE]);

  act(toggleLibraryStatus);
  expect(stated()).toEqual([LINE]);
});

test("a filter and a row mounted again keep the result, and another page ends it", () => {
  const first = render(videosRow());
  act(() => stateResult());
  window.history.pushState(null, "", "/videos?page=2");
  first.unmount();

  const second = render(videosRow());
  expect(stated()).toEqual([LINE]);
  window.history.pushState(null, "", "/studios");
  second.unmount();

  window.history.pushState(null, "", "/videos");
  render(videosRow());
  expect(stated()).toEqual([""]);
});

test.each([
  [true, 1],
  [false, 0],
])(
  "a place in Cove is a link only for an account that can open settings: %s",
  async (canOpenSettings, links) => {
    onRoute("GET", "access", {
      canChangeWhisparr: true,
      canConfigure: true,
      canOpenSettings,
      canEditVideos: true,
    });
    render(videosRow());
    act(() => stateResult("The job stopped. The reason is in Settings → System Info → Logs."));

    await waitFor(() => expect(callsTo("GET", "access")).toHaveLength(1));
    await waitFor(() =>
      expect(screen.queryAllByRole("link", { name: "Settings → System Info → Logs" })).toHaveLength(
        links,
      ),
    );
  },
);
