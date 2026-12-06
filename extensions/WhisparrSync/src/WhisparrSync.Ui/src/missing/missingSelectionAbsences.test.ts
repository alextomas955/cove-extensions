// @vitest-environment jsdom
// Two things this surface deliberately does not do. The second needs a recorded transport,
// because what is under test is how many requests leave the browser between a press and the
// enqueue.
import { beforeEach, describe, expect, it, vi } from "vitest";
import { act, createElement } from "react";

import { hostCalls, onRoute, resetHost } from "../common/lib/testHost";
import { press, render } from "../common/lib/testRender";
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

// The generated client reads a reply across more microtask turns than one act flushes, and every
// scripted reply has settled by the next task.
async function settle(): Promise<void> {
  await act(() => new Promise((resume) => setTimeout(resume, 0)));
}

// The whole path a reader takes: tick every scene through Select all, then send that selection.
function Probe() {
  const missing = useMissing("studio", 7, { page: 1, sort: null, q: "", filters: {} });
  const loaded = (missing.state.view?.cards ?? []).map((card) => card.providerSceneId);
  return createElement("button", {
    type: "button",
    onClick: () => {
      const selectAll = selectionActionsFor(loaded, new Set());
      missing.monitorSelection(selectAll[0].resulting);
    },
  });
}

describe("no server-side re-derivation runs before a bulk action", () => {
  it("enqueues the ids the loaded page carried, with no catalogue read in between", async () => {
    const container = await render(createElement(Probe));
    await settle();

    // The tab's own first read. Everything after the press is what this case counts.
    expect(hostCalls.filter((request) => request.method === "GET")).toHaveLength(1);
    const before = hostCalls.length;

    await press(container.querySelector("button") ?? undefined);
    await settle();

    const afterThePress = hostCalls.slice(before);
    expect(afterThePress).toHaveLength(1);
    expect(afterThePress[0].method).toBe("POST");
    expect(afterThePress[0].route).toBe("entity/studio/7/missing/bulk-monitor");
    // The scenes the one loaded page answered with, and no page was read to find them.
    expect(afterThePress[0].body).toEqual({
      providerSceneIds: ["scene-a", "scene-b"],
      verb: "monitor",
    });
  });
});
