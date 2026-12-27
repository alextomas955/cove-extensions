// @vitest-environment jsdom
// The pane shows the preview for the options the user is on when two requests overlap. The test
// holds each answer, so it can give them in reverse order, which the debounce cannot prevent.
import { test, expect, vi, beforeEach } from "vitest";
import { renderHook, act } from "@testing-library/react";

import { useRenamePreview } from "./useRenamePreview";
import { type RenamerOptions } from "./options";
import { someOptions } from "./testOptions";
import type { PreviewSampleResult } from "../wire";
import { callsTo, onRoute } from "../common/lib/testHost";

const ROUTE = "preview-sample";

// The answer each request waits for, in the order the hook sent them.
const held: PromiseWithResolvers<PreviewSampleResult[]>[] = [];

const aborted = (request: number) => callsTo("POST", ROUTE)[request].signal?.aborted;

// Past the hook's debounce. A debounce is a timer, so the wait is a duration rather than a
// condition, and the clock is this test's, so a loaded runner cannot change the outcome. Lengthening
// the hook's debounce past this fails on the request count rather than silently.
const PAST_DEBOUNCE_MS = 400;

const runDebounceOut = () =>
  act(async () => {
    await vi.advanceTimersByTimeAsync(PAST_DEBOUNCE_MS);
  });

function sample(label: string): PreviewSampleResult[] {
  return [
    {
      sampleLabel: label,
      oldName: "raw.mkv",
      newName: `${label}.mkv`,
      folder: "Sorted",
      flags: [],
      droppedFields: [],
    },
  ];
}

// Gives or refuses an answer and waits until the hook has read it. An answer that the hook drops
// changes nothing on screen, so there is no render to wait for.
async function settle(outcome: () => void) {
  await act(async () => {
    outcome();
    await vi.advanceTimersByTimeAsync(1);
  });
}

// Mount the hook and hand back its latest return value and a way to change its inputs.
function mountHook(initial: RenamerOptions) {
  const hook = renderHook(
    ({ options, loading }: { options: RenamerOptions; loading: boolean }) =>
      useRenamePreview(options, loading),
    { initialProps: { options: initial, loading: false } },
  );

  return {
    get current() {
      return hook.result.current;
    },
    retarget: (options: RenamerOptions, loading = false) => {
      hook.rerender({ options, loading });
    },
  };
}

beforeEach(() => {
  vi.useFakeTimers();
  held.length = 0;
  onRoute("POST", ROUTE, () => {
    const answer = Promise.withResolvers<PreviewSampleResult[]>();
    held.push(answer);
    return answer.promise;
  });
});

test("an older preview response cannot repaint the pane over a newer one", async () => {
  const first = { ...someOptions(), filenameTemplate: "$title" };
  const second = { ...someOptions(), filenameTemplate: "$title - $studio" };

  const hook = mountHook(first);
  await runDebounceOut();
  expect(held, "the first POST was never issued").toHaveLength(1);

  // A second edit after the first POST is already in flight. Clearing the debounce timer can no longer
  // recall it, so both requests are open at once.
  hook.retarget(second);
  await runDebounceOut();
  expect(held, "the second POST was never issued").toHaveLength(2);

  await settle(() => {
    held[1].resolve(sample("second"));
  });
  expect(hook.current.preview?.[0].sampleLabel).toBe("second");

  // The older request answers last, which is the ordering the debounce cannot prevent.
  await settle(() => {
    held[0].resolve(sample("first"));
  });

  expect(hook.current.preview?.[0].sampleLabel, "the superseded response repainted the pane").toBe(
    "second",
  );
  expect(hook.current.previewError).toBe(false);
});

test("superseding a request aborts it, and its rejection is not reported as a failure", async () => {
  const first = { ...someOptions(), filenameTemplate: "$title" };
  const second = { ...someOptions(), filenameTemplate: "$title - $studio" };

  const hook = mountHook(first);
  await runDebounceOut();
  hook.retarget(second);
  await runDebounceOut();
  expect(held).toHaveLength(2);

  expect(aborted(0), "the superseded request was not aborted").toBe(true);
  expect(aborted(1)).toBe(false);

  // The host's fetch rejects an aborted request. Reporting that would be an error the hook caused
  // itself, while the request the user is waiting on is still on its way.
  await settle(() => {
    held[0].reject(new Error("aborted"));
  });
  expect(hook.current.previewError, "an abort was surfaced as a preview failure").toBe(false);

  await settle(() => {
    held[1].resolve(sample("second"));
  });
  expect(hook.current.preview?.[0].sampleLabel).toBe("second");
  expect(hook.current.previewError).toBe(false);
});

test("an abort of the request still in force is not reported as a failure", async () => {
  // Going back to loading aborts the in-flight request without issuing a newer one, so only the
  // abort tells the rejection from a real failure.
  const options = someOptions();
  const hook = mountHook(options);
  await runDebounceOut();
  expect(held).toHaveLength(1);

  hook.retarget(options, true);
  expect(aborted(0), "going back to loading left the request running").toBe(true);

  await settle(() => {
    held[0].reject(new Error("aborted"));
  });
  expect(hook.current.previewError, "an abort was surfaced as a preview failure").toBe(false);
  expect(held, "loading issued a request").toHaveLength(1);
});
