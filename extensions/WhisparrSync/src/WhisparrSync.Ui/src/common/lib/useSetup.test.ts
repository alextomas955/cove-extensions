// @vitest-environment jsdom
import { afterEach, beforeEach, expect, test, vi } from "vitest";
import { act, cleanup, renderHook, waitFor } from "@testing-library/react";

import { errorAnswer, neverAnswers, onRoute, resetHost } from "./testHost";
import { permissionDenial, SETUP_READY, setupIncomplete } from "./testAnswers";
import { createTestQueryClient, withQueryClient } from "./testQueryClient";
import { createSetupQueryClient } from "./testSetup";
import {
  whisparrSyncAddScene,
  whisparrSyncGetAccessQueryKey,
  whisparrSyncGetSetupCheckQueryKey,
  type SetupCheckView,
} from "../../wire";

vi.mock("@cove/runtime/api", () => import("./testHost"));

const { useRereadSetupOnRefusal, useSetup } = await import("./useSetup");

const queryKey = whisparrSyncGetSetupCheckQueryKey();

beforeEach(resetHost);
afterEach(cleanup);

function mount() {
  const client = createTestQueryClient();
  const { result } = renderHook(() => useSetup(), {
    wrapper: ({ children }) => withQueryClient(children, client),
  });
  return { client, setup: result };
}

test.each([
  ["unread", errorAnswer(500)],
  ["notPermitted", errorAnswer(403, permissionDenial("videos.read"))],
] as const)(
  "a first read that ended as %s stands while the setup is asked again, until an answer replaces it",
  async (kind, failure) => {
    onRoute("GET", "setup", failure);
    const { client, setup } = mount();
    await waitFor(() => {
      expect(setup.current.state.kind).toBe(kind);
    });
    const failed = setup.current.state;
    const answer = Promise.withResolvers<SetupCheckView>();
    onRoute("GET", "setup", () => answer.promise);

    act(() => {
      void client.invalidateQueries({ queryKey });
    });
    await waitFor(() => {
      expect(setup.current.query.isFetching).toBe(true);
    });
    expect(setup.current.state).toEqual(failed);

    answer.resolve(SETUP_READY);
    await waitFor(() => {
      expect(setup.current.state.kind).toBe("ready");
    });
  },
);

// A save of a new connection drops the reading of the one before it.
test("a setup dropped after a failed read is being checked again", async () => {
  onRoute("GET", "setup", errorAnswer(500));
  const { client, setup } = mount();
  await waitFor(() => {
    expect(setup.current.state.kind).toBe("unread");
  });
  onRoute("GET", "setup", neverAnswers);

  act(() => {
    void client.resetQueries({ queryKey });
  });

  await waitFor(() => {
    expect(setup.current.state.kind).toBe("checking");
  });
});

test.each([
  ["the setup", errorAnswer(409, setupIncomplete("File renaming")), { setup: true, access: false }],
  [
    "a permission",
    errorAnswer(403, permissionDenial("extensions.configure")),
    { setup: false, access: true },
  ],
])("a press refused for %s has that alone read again", async (_by, refusal, readAgain) => {
  onRoute("POST", "scene/1/add", refusal);
  const client = createSetupQueryClient();
  const { result: reread } = renderHook(() => useRereadSetupOnRefusal(), {
    wrapper: ({ children }) => withQueryClient(children, client),
  });

  await whisparrSyncAddScene({ path: { coveId: 1 }, throwOnError: true }).catch(reread.current);

  const isStale = (key: readonly unknown[]) => client.getQueryState(key)?.isInvalidated;
  expect({
    setup: isStale(whisparrSyncGetSetupCheckQueryKey()),
    access: isStale(whisparrSyncGetAccessQueryKey()),
  }).toEqual(readAgain);
});
