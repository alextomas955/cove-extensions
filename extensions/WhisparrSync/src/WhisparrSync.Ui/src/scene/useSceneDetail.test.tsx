// @vitest-environment jsdom
import type { ReactElement } from "react";
import { expect, onTestFinished, test, vi } from "vitest";
import { act, render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { callsTo, errorAnswer, onRoute } from "../common/lib/testHost";
import { onCardsChanged } from "../common/lib/cardsChanged";
import { withQueryClient } from "@cove-extensions/ui-shared/testQueryClient";
import { jobStatus, refusal, sceneActionResult } from "../common/lib/testAnswers";
import { createSetupQueryClient } from "../common/lib/testSetup";
import * as copy from "../common/ui/copy";
import { whisparrSyncGetSceneDetailQueryKey, type SceneActionResult } from "../wire";
import { WhisparrSceneTab } from "./WhisparrSceneTab";
import {
  view,
  LINK_RESULT,
  FILE_WARNING,
  RUN_BUDGET,
  control,
  mount,
  NOT_REACHED,
} from "./testSceneTab";

// The read made as the run ends still finds no file, because Whisparr has not yet run its import.
async function linkBeforeWhisparrImports(): Promise<number> {
  let runEndedAt = 0;
  onRoute("POST", "scene/1/link-file", { jobId: "job-1", refusal: "none" });
  onRoute("GET", "job-status/job-1", () => {
    runEndedAt = Date.now();
    return jobStatus("completed", { summary: LINK_RESULT });
  });
  await mount(view({ coveFileNotInWhisparr: true }));
  expect(screen.getByText(FILE_WARNING)).toBeTruthy();

  await userEvent.setup().click(control("Link my file"));

  expect(await screen.findByText(LINK_RESULT)).toBeTruthy();
  await waitFor(() => expect(callsTo("GET", "scene/1")).toHaveLength(2));
  expect(screen.getByText(FILE_WARNING)).toBeTruthy();
  return runEndedAt;
}

test("a run whose result cannot be read says so, and the scene is read again", async () => {
  onRoute("POST", "scene/1/link-file", { jobId: "job-1", refusal: "none" });
  onRoute("GET", "job-status/job-1", errorAnswer(404));
  await mount(view({ coveFileNotInWhisparr: true }));
  onRoute("GET", "scene/1", view());

  await userEvent.setup().click(control("Link my file"));

  await waitFor(() => expect(screen.queryByText(FILE_WARNING)).toBeNull());
  expect(screen.getAllByRole("status").map((line) => line.textContent)).toContain(
    "Cove could not read the job's result. Check Settings → Operations → Jobs.",
  );
});

test("a file Whisparr lacks is warned of, linked, and read again until Whisparr records it", async () => {
  vi.useFakeTimers({ shouldAdvanceTime: true });
  await linkBeforeWhisparrImports();

  onRoute("GET", "scene/1", view());
  await act(() => vi.advanceTimersByTimeAsync(2_000));

  await waitFor(() => expect(screen.queryByText(FILE_WARNING)).toBeNull());
  expect(screen.queryByRole("button", { name: "Link my file" })).toBeNull();
  expect(screen.getByText(LINK_RESULT)).toBeTruthy();

  const reads = callsTo("GET", "scene/1").length;
  await act(() => vi.advanceTimersByTimeAsync(30_000));
  expect(callsTo("GET", "scene/1")).toHaveLength(reads);
});

test("a tab over a Whisparr that is too old shows the scene once Whisparr is updated", async () => {
  vi.useFakeTimers({ shouldAdvanceTime: true });
  await mount(view({ refusal: "whisparrTooOld", state: "statusUnknown" }));
  expect(
    screen.getByRole("region", { name: "Whisparr is too old for Whisparr Sync" }),
  ).toBeTruthy();

  // Whisparr is down while it is updated.
  onRoute("GET", "scene/1", view({ refusal: "didNotReachWhisparr", state: "statusUnknown" }));
  await act(() => vi.advanceTimersByTimeAsync(5_000));
  expect(await screen.findByRole("region", { name: NOT_REACHED })).toBeTruthy();

  onRoute("GET", "scene/1", view());
  await act(() => vi.advanceTimersByTimeAsync(10_000));

  await waitFor(() => expect(screen.queryByRole("region")).toBeNull());
  expect(callsTo("GET", "scene/1")).toHaveLength(3);
});

test("a read that does not reach Whisparr while it imports is followed by one that finds the file", async () => {
  vi.useFakeTimers({ shouldAdvanceTime: true });
  await linkBeforeWhisparrImports();

  onRoute(
    "GET",
    "scene/1",
    view({
      refusal: "didNotReachWhisparr",
      state: "statusUnknown",
      coveFileNotInWhisparr: false,
    }),
  );
  await act(() => vi.advanceTimersByTimeAsync(2_000));
  expect(await screen.findByRole("region", { name: NOT_REACHED })).toBeTruthy();

  onRoute("GET", "scene/1", view());
  await act(() => vi.advanceTimersByTimeAsync(2_000));

  expect(await screen.findByText(LINK_RESULT)).toBeTruthy();
  expect(screen.queryByText(FILE_WARNING)).toBeNull();
});

test("a file Whisparr never records is read again for two minutes after the run, then left", async () => {
  vi.useFakeTimers({ shouldAdvanceTime: true });
  const runEndedAt = await linkBeforeWhisparrImports();
  let lastReadAfterMs = 0;
  onRoute("GET", "scene/1", () => {
    lastReadAfterMs = Date.now() - runEndedAt;
    return view({ coveFileNotInWhisparr: true });
  });

  await act(() => vi.advanceTimersByTimeAsync(180_000));

  // The reads are two seconds apart, so the last one inside the two minutes falls in this span.
  expect(lastReadAfterMs).toBeGreaterThan(118_000);
  expect(lastReadAfterMs).toBeLessThanOrEqual(120_000);
  expect(screen.getByText(FILE_WARNING)).toBeTruthy();
});

test("the scene is read again after an Exclude with no answer, which can have unmonitored it", async () => {
  const user = userEvent.setup();
  onRoute("POST", "scene/1/exclude", () => Promise.reject(new Error("nothing answered")));
  await mount(view());

  onRoute("GET", "scene/1", view({ state: "unmonitored" }));
  await user.click(control("Exclude"));

  expect(await screen.findByRole("button", { name: "Monitor" })).toBeTruthy();
});

// Cove keeps the tab across a navigation between two video pages.
test("a press on one video states nothing on another, and its answer has the first one read again", async () => {
  const user = userEvent.setup();
  const settled = Promise.withResolvers<SceneActionResult>();
  onRoute("POST", "scene/1/exclude", () => settled.promise);
  onRoute("GET", "scene/1", view({ state: "unmonitored" }));
  onRoute("GET", "scene/2", view({ state: "unmonitored" }));
  const client = createSetupQueryClient();
  const { rerender } = render(withQueryClient(<WhisparrSceneTab entityId={1} />, client));
  await user.click(await screen.findByRole("button", { name: copy.VERB_LABEL.exclude }));

  rerender(withQueryClient(<WhisparrSceneTab entityId={2} />, client));
  await waitFor(() =>
    expect(control(copy.VERB_LABEL.exclude).getAttribute("aria-disabled")).toBeNull(),
  );

  const changed: unknown[] = [];
  onTestFinished(onCardsChanged((_kind, coveIds) => changed.push(coveIds)));
  settled.resolve(sceneActionResult({ refusal: refusal("instanceRefused") }));
  await waitFor(() => expect(changed).toEqual([[1]]));

  const isInvalidated = (coveId: number) =>
    client.getQueryState(whisparrSyncGetSceneDetailQueryKey({ path: { coveId } }))?.isInvalidated;
  expect(isInvalidated(1)).toBe(true);
  expect(isInvalidated(2)).toBe(false);
  expect(screen.queryByText(copy.WHISPARR_REFUSED_THE_READ)).toBeNull();
  expect(control(copy.VERB_LABEL.exclude).getAttribute("aria-disabled")).toBeNull();
});

test.each([
  ["another video", (page: ReactElement) => page],
  ["a page with no Whisparr tab", () => <p>Studios</p>],
])(
  "a link job that ends after the reader went to %s has its video read again, and is told on the next visit",
  async (_to, next) => {
    const user = userEvent.setup();
    onRoute("POST", "scene/1/link-file", { jobId: "job-1", refusal: "none" });
    onRoute("GET", "job-status/job-1", jobStatus("running"));
    onRoute("GET", "scene/1", view({ coveFileNotInWhisparr: true }));
    onRoute("GET", "scene/2", view({ state: "excluded" }));
    const client = createSetupQueryClient();
    const { rerender } = render(withQueryClient(<WhisparrSceneTab entityId={1} />, client));
    await user.click(await screen.findByRole("button", { name: "Link my file" }));
    await screen.findByRole("button", { name: /^Linking your file/ });
    const changed: unknown[] = [];
    onTestFinished(onCardsChanged((_kind, coveIds) => changed.push(coveIds)));

    rerender(withQueryClient(next(<WhisparrSceneTab entityId={2} />), client));
    onRoute("GET", "job-status/job-1", jobStatus("completed", { summary: LINK_RESULT }));

    await waitFor(() => expect(changed).toEqual([[1]]), RUN_BUDGET);
    onRoute("GET", "scene/1", view());
    rerender(withQueryClient(<WhisparrSceneTab entityId={1} />, client));
    await waitFor(() => expect(screen.queryByText(FILE_WARNING)).toBeNull());
    expect(callsTo("GET", "scene/1")).toHaveLength(2);
    expect(screen.getByText(LINK_RESULT)).toBeTruthy();
  },
);

test("a reader who comes back to a video sees what the tab reads there, and no result of the earlier press", async () => {
  const user = userEvent.setup();
  onRoute("POST", "scene/1/link-file", { jobId: "job-1", refusal: "none" });
  onRoute("GET", "job-status/job-1", jobStatus("completed", { summary: LINK_RESULT }));
  onRoute("GET", "scene/1", view({ coveFileNotInWhisparr: true }));
  onRoute("GET", "scene/2", view({ state: "excluded" }));
  const client = createSetupQueryClient();
  const { rerender } = render(withQueryClient(<WhisparrSceneTab entityId={1} />, client));
  await user.click(await screen.findByRole("button", { name: "Link my file" }));
  expect(await screen.findByText(LINK_RESULT)).toBeTruthy();

  rerender(withQueryClient(<WhisparrSceneTab entityId={2} />, client));
  await screen.findByRole("button", { name: "Remove exclusion" });
  rerender(withQueryClient(<WhisparrSceneTab entityId={1} />, client));

  expect(await screen.findByRole("button", { name: "Link my file" })).toBeTruthy();
  expect(screen.queryByText(LINK_RESULT)).toBeNull();
});
