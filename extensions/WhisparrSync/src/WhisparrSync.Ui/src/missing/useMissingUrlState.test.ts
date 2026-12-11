// @vitest-environment jsdom
import { afterEach, beforeEach, expect, test } from "vitest";
import { act, cleanup, renderHook } from "@testing-library/react";

import { useMissingUrlState } from "./useMissingUrlState";

beforeEach(() => {
  window.history.replaceState(null, "", "/studios/1");
});

afterEach(cleanup);

test("a write rewrites the address and the view by replacement, so the back button leaves the tab", () => {
  const shell = renderHook(() => useMissingUrlState());

  const before = window.history.length;
  act(() => {
    shell.result.current[1]({ q: "a", page: 1, sort: null, filters: {} });
  });
  act(() => {
    shell.result.current[1]({ q: "ab", page: 1, sort: null, filters: {} });
  });

  expect(window.history.length).toBe(before);
  expect(shell.result.current[0].q).toBe("ab");
  expect(new URLSearchParams(window.location.search).get("wsmQ")).toBe("ab");
});

test("a back-button navigation reaches a reader the same way a write does", () => {
  const shell = renderHook(() => useMissingUrlState());

  window.history.replaceState(null, "", "/studios/1?wsmQ=beach");
  act(() => {
    window.dispatchEvent(new PopStateEvent("popstate"));
  });

  expect(shell.result.current[0]).toEqual({ q: "beach", page: 1, sort: null, filters: {} });
});

test("the host's own location event reaches a reader too", () => {
  const shell = renderHook(() => useMissingUrlState());

  window.history.replaceState(null, "", "/studios/1?wsmPage=4");
  act(() => {
    window.dispatchEvent(new Event("cove-locationchange"));
  });

  expect(shell.result.current[0]).toEqual({ q: "", page: 4, sort: null, filters: {} });
});
