// @vitest-environment jsdom
// What is under test is how many requests leave the browser between a press and the enqueue, so it
// needs a recorded transport.
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { cleanup, render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { callsTo, hostCalls, onRoute, resetHost } from "../common/lib/testHost";
import { withQueryClient } from "../common/lib/testQueryClient";
import { selectionActionsFor } from "./missingSelectionLogic";

vi.mock("@cove/runtime/api", () => import("../common/lib/testHost"));

const MISSING = "entity/studio/7/missing";

const PAGE_ANSWER = {
  cards: [{ providerSceneId: "scene-a" }, { providerSceneId: "scene-b" }],
  page: 1,
  perPage: 40,
  lastPage: 1,
  refusal: "none",
};

const { useMissing } = await import("./useMissing");

beforeEach(() => {
  resetHost();
  onRoute("GET", MISSING, PAGE_ANSWER);
  onRoute("POST", `${MISSING}/bulk-monitor`, { jobId: "ext:missing-bulk:1", refusal: "none" });
});

afterEach(cleanup);

// The whole path a reader takes: tick every scene through Select all, then send that selection.
function Probe() {
  const missing = useMissing("studio", 7, { page: 1, sort: null, q: "", filters: {} });
  const loaded = (missing.state.view?.cards ?? []).map((card) => card.providerSceneId);
  return (
    <button
      type="button"
      onClick={() => {
        const selectAll = selectionActionsFor(loaded, new Set());
        missing.pressSelection("monitor", selectAll[0].resulting);
      }}
    >
      {`Monitor ${String(loaded.length)} scenes`}
    </button>
  );
}

describe("no server-side re-derivation runs before a bulk action", () => {
  it("enqueues the ids the loaded page carried, with no catalogue read in between", async () => {
    const user = userEvent.setup();
    render(withQueryClient(<Probe />));
    const send = await screen.findByRole("button", { name: "Monitor 2 scenes" });

    // The tab's own first read. Everything after the press is what this case counts.
    expect(callsTo("GET", MISSING)).toHaveLength(1);
    const before = hostCalls.length;

    await user.click(send);
    await waitFor(() => {
      expect(callsTo("POST", `${MISSING}/bulk-monitor`)).toHaveLength(1);
    });

    const afterThePress = hostCalls.slice(before);
    expect(afterThePress).toHaveLength(1);
    // The scenes the one loaded page answered with, and no page was read to find them.
    expect(afterThePress[0].body).toEqual({
      providerSceneIds: ["scene-a", "scene-b"],
      verb: "monitor",
    });
  });
});
