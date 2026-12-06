// @vitest-environment jsdom
// A DOM is needed because what is under test is whether the notice reaches the screen, which the
// pure module cannot show. The host's authenticated fetch and its shared primitives stand in,
// because each resolves only inside a consuming bundle.
import { beforeEach, expect, test, vi } from "vitest";
import { act, createElement, type ReactNode } from "react";

import { onRoute, resetHost } from "../common/lib/testHost";
import { render } from "../common/lib/testRender";
import type { MissingPageView } from "../wire";

vi.mock("@cove/runtime/api", () => import("../common/lib/testHost"));

vi.mock("@cove-extensions/ui-shared", async () => {
  const { createElement: h } = await import("react");
  return {
    Spinner: () => h("span", null, "reading"),
    StatusText: ({ children }: { children?: ReactNode }) => h("span", null, children),
  };
});

vi.mock("./hostComponents", () => ({
  ConfirmDialog: () => null,
  DetailListPagination: () => null,
  useKeySequence: () => undefined,
  useMultiSelect: () => ({
    selectedIds: new Set<string>(),
    toggle: () => undefined,
    selectIds: () => undefined,
    selectNone: () => undefined,
  }),
}));

const { WhisparrMissingTab } = await import("./MissingTab");
const copy = await import("../common/ui/copy");

beforeEach(() => {
  resetHost();
});

function page(overrides: Partial<MissingPageView>): MissingPageView {
  return {
    cards: [],
    catalogueSize: 0,
    sizeIsLowerBound: false,
    instanceCatalogueCount: 0,
    providerCatalogueCount: null,
    page: 1,
    perPage: 40,
    lastPage: 1,
    rangeFrom: 0,
    rangeTo: 0,
    refusal: "none",
    facets: [],
    sorts: [],
    sortInForce: "DATE",
    providerName: "a source",
    ...overrides,
  };
}

async function tabOver(view: MissingPageView): Promise<HTMLElement> {
  onRoute("GET", "entity/studio/7/missing", view);
  window.history.replaceState({}, "", "/studios/7");
  const tab = await render(createElement(WhisparrMissingTab, { entityId: 7 }));
  // The generated client reads a reply across more microtask turns than one act flushes, and the
  // scripted reply has settled by the next task.
  await act(() => new Promise((resume) => setTimeout(resume, 0)));
  return tab;
}

// The selection bar keeps an empty live region for the refusal it may have to announce, so only
// the regions carrying words are sentences the reader is being told.
function sentences(tab: HTMLElement): string[] {
  return [...tab.querySelectorAll('[role="status"]')]
    .map((one) => one.textContent)
    .filter((one) => one !== "");
}

test("states both figures while Whisparr lists fewer than the source counts", async () => {
  const tab = await tabOver(
    page({
      instanceCatalogueCount: 340,
      providerCatalogueCount: 1205,
      catalogueSize: 12,
      rangeFrom: 1,
      rangeTo: 12,
    }),
  );

  expect(sentences(tab)).toContain(copy.catalogueStillArriving(340, 1205));
});

// The range above the grid is the other sentence the tab states, and it renders either way, so a
// tab that states it alone is one carrying no notice.
test("states nothing where the source answered no figure", async () => {
  const tab = await tabOver(
    page({
      instanceCatalogueCount: 340,
      providerCatalogueCount: null,
      catalogueSize: 12,
      rangeFrom: 1,
      rangeTo: 12,
    }),
  );

  expect(sentences(tab)).toEqual([copy.countLine(1, 12, 12, false)]);
});
