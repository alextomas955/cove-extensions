// @vitest-environment jsdom
// The test holds each answer, so that it can give two in reverse order.
import { test, expect, vi, beforeEach } from "vitest";
import { renderHook, act } from "@testing-library/react";

import { useRenamePreview } from "./useRenamePreview";
import { type RenamerOptions } from "./options";
import { someOptions } from "./testOptions";
import type { PreviewSampleResult } from "../wire";
import { callsTo, onRoute } from "../common/lib/testHost";

const ROUTE = "preview-sample";

// In the order the hook sent the requests.
const held: PromiseWithResolvers<PreviewSampleResult[]>[] = [];

const aborted = (request: number) => callsTo("POST", ROUTE)[request].signal?.aborted;

// Longer than the hook's debounce. If the debounce grows past it, the request counts fail.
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

// An answer that the hook drops changes nothing on screen, so there is no render to wait for.
async function settle(outcome: () => void) {
  await act(async () => {
    outcome();
    await vi.advanceTimersByTimeAsync(1);
  });
}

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

  // The first request is already sent, so the debounce can no longer stop it.
  hook.retarget(second);
  await runDebounceOut();
  expect(held, "the second POST was never issued").toHaveLength(2);

  await settle(() => {
    held[1].resolve(sample("second"));
  });
  expect(hook.current.preview?.[0].sampleLabel).toBe("second");

  // The older request answers last.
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

  // Cove's fetch rejects an aborted request, which is not a failure.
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
  // Loading again aborts the request and sends no new one.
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
