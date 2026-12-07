// @vitest-environment jsdom
// `history.replaceState` fires no `popstate` and this hook dispatches no host location event, so
// a second instance would never learn that the first one wrote. The two instances here stand for
// the toolbar and the tab shell.
import { afterEach, beforeEach, expect, test } from "vitest";
import { act, cleanup, renderHook } from "@testing-library/react";

import { MISSING_URL_KEYS } from "./missingUrlLogic";
import { useMissingUrlState } from "./useMissingUrlState";

function mount() {
  let renders = 0;
  const hook = renderHook(() => {
    renders += 1;
    return useMissingUrlState();
  });
  return { ...hook, renders: () => renders };
}

beforeEach(() => {
  window.history.replaceState(null, "", "/studios/1");
});

afterEach(cleanup);

test("a write through one instance reaches a second one mounted beside it", () => {
  const toolbar = mount();
  const shell = mount();

  expect(shell.result.current[0]).toEqual({ q: "", page: 1, sort: null, filters: {} });

  act(() => {
    toolbar.result.current[1]({
      q: "beach",
      page: 3,
      sort: "date_desc",
      filters: { year: "2019" },
    });
  });

  expect(shell.result.current[0]).toEqual({
    q: "beach",
    page: 3,
    sort: "date_desc",
    filters: { year: "2019" },
  });
  expect(toolbar.result.current[0]).toEqual(shell.result.current[0]);
  expect(new URLSearchParams(window.location.search).get(MISSING_URL_KEYS.page)).toBe("3");
});

test("a write replaces rather than pushes, so the back button leaves the tab", () => {
  const toolbar = mount();

  const before = window.history.length;
  act(() => {
    toolbar.result.current[1]({ q: "a", page: 1, sort: null, filters: {} });
  });
  act(() => {
    toolbar.result.current[1]({ q: "ab", page: 1, sort: null, filters: {} });
  });

  expect(window.history.length).toBe(before);
});

test("an unmounted instance is no longer written to", () => {
  const staying = mount();
  const leaving = mount();

  const before = leaving.renders();
  leaving.unmount();
  act(() => {
    staying.result.current[1]({ q: "beach", page: 1, sort: null, filters: {} });
  });

  expect(leaving.renders()).toBe(before);
  expect(staying.result.current[0].q).toBe("beach");
});

test("a back-button navigation reaches a reader the same way a write does", () => {
  const shell = mount();

  window.history.replaceState(null, "", `/studios/1?${MISSING_URL_KEYS.q}=beach`);
  act(() => {
    window.dispatchEvent(new PopStateEvent("popstate"));
  });

  expect(shell.result.current[0]).toEqual({ q: "beach", page: 1, sort: null, filters: {} });
});

test("the host's own location event reaches a reader too", () => {
  const shell = mount();

  window.history.replaceState(null, "", `/studios/1?${MISSING_URL_KEYS.page}=4`);
  act(() => {
    window.dispatchEvent(new Event("cove-locationchange"));
  });

  expect(shell.result.current[0]).toEqual({ q: "", page: 4, sort: null, filters: {} });
});
