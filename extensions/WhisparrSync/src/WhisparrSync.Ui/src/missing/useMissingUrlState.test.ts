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
    shell.result.current[1]({ q: "a" });
  });
  act(() => {
    shell.result.current[1]({ q: "ab" });
  });

  expect(window.history.length).toBe(before);
  expect(shell.result.current[0].q).toBe("ab");
  expect(new URLSearchParams(window.location.search).get("wsmQ")).toBe("ab");
});

test("a second change in one gesture keeps what the first one changed", () => {
  const shell = renderHook(() => useMissingUrlState());

  act(() => {
    const [, change] = shell.result.current;
    change({ filters: { tag: "Outdoor" } });
    change({ page: 1, sort: "title-asc" });
  });

  expect(shell.result.current[0]).toMatchObject({
    filters: { tag: "Outdoor" },
    sort: "title-asc",
  });
});

test("a back-button navigation reaches a reader the same way a write does", () => {
  const shell = renderHook(() => useMissingUrlState());

  window.history.replaceState(null, "", "/studios/1?wsmQ=beach");
  act(() => {
    window.dispatchEvent(new PopStateEvent("popstate"));
  });

  expect(shell.result.current[0]).toMatchObject({ q: "beach", page: 1 });
});

test("the host's own location event reaches a reader too", () => {
  const shell = renderHook(() => useMissingUrlState());

  window.history.replaceState(null, "", "/studios/1?wsmPage=4");
  act(() => {
    window.dispatchEvent(new Event("cove-locationchange"));
  });

  expect(shell.result.current[0]).toMatchObject({ q: "", page: 4 });
});
