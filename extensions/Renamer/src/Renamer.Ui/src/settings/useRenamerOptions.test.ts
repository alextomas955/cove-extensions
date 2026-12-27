// @vitest-environment jsdom
// What the options hook shows from one `GET /options`, and what it sends back. The endpoint decides
// whether a save is allowed, and a hook that ignored it would offer a Save the server refuses.
// Registers the interceptor that turns a failed request into an ApiError carrying its status.
import "../common/lib/wireErrors";

import { test, expect, vi, beforeEach, afterEach } from "vitest";
import { renderHook, act, cleanup, waitFor } from "@testing-library/react";

import { useRenamerOptions } from "./useRenamerOptions";
import { someOptions } from "./testOptions";
import { withQueryClient } from "@cove-extensions/ui-shared/testQueryClient";
import type { OptionsView, RenamerOptions } from "./options";
import { jsonResponse } from "../common/lib/testResponses";

// The stubbed endpoint's script, hoisted so the module factory below can reach it.
const endpoint = vi.hoisted(() => ({
  // What `GET /options` answers.
  view: null as OptionsView | null,
  // Every non-GET call, in order.
  sent: [] as { path: string; method: string; body: unknown }[],
  // Holds the next read, so a test can look at the panel while one is in flight. Cleared as that
  // read begins, so only the one read is held.
  holdNextRead: false,
  releaseRead: (): void => undefined,
  // The same for the next write.
  holdNextWrite: false,
  releaseWrite: (): void => undefined,
  // Refuses the next write, and is cleared as that one is answered, so a later one succeeds.
  failNextWrite: false,
}));

// The seam is the host's own fetch, which the generated client reaches through the adapter in
// ui-shared's extensionRequest, so what is scripted here is the request the hook really issues.
vi.mock("@cove/runtime/api", () => ({
  extensionFetch: async (path: string, init: RequestInit) => {
    if (String(init.method).toUpperCase() === "PUT") {
      if (endpoint.failNextWrite) {
        endpoint.failNextWrite = false;
        return jsonResponse({ detail: "the settings could not be stored" }, 503);
      }
      const body = JSON.parse(init.body as string) as RenamerOptions;
      endpoint.sent.push({ path, method: String(init.method), body });
      if (endpoint.holdNextWrite) {
        endpoint.holdNextWrite = false;
        await new Promise<void>((resolve) => {
          endpoint.releaseWrite = resolve;
        });
      }
      // The PUT replaces the whole document and answers with it, no longer unreadable.
      if (endpoint.view) endpoint.view = { ...endpoint.view, options: body, unreadable: false };
      return jsonResponse(endpoint.view);
    }

    // Taken before the hold, so a read answers with what was stored when it began.
    const view = structuredClone(endpoint.view);
    if (endpoint.holdNextRead) {
      endpoint.holdNextRead = false;
      await new Promise<void>((resolve) => {
        endpoint.releaseRead = resolve;
      });
    }
    return jsonResponse(view);
  },
}));

// Apply a synchronous change and return once React has committed it. `set` and `discard` are plain
// state writes, so the commit is all there is to wait for; anything a change starts is waited for by
// the condition it settles, not by a yield.
const commit = (change: () => void) => {
  act(change);
};

afterEach(cleanup);

// Mount the hook and hand back its latest return value.
async function mountHook() {
  const hook = renderHook(() => useRenamerOptions(), {
    wrapper: ({ children }) => withQueryClient(children),
  });

  // The query resolves through its client's own scheduler, so how many turns that takes is not this
  // test's to know.
  await waitFor(() => {
    expect(hook.result.current.loading, "the options never loaded").toBe(false);
  });

  return {
    get current() {
      return hook.result.current;
    },
    settled: (condition: string, holds: () => boolean) =>
      waitFor(() => {
        expect(holds(), `waited for ${condition}, which never became true`).toBe(true);
      }),
    // Presses Save and waits until the bar reports how that save ended.
    save: async (ending: "saved" | "failed") => {
      act(() => {
        hook.result.current.onSave();
      });
      await waitFor(() => {
        expect(hook.result.current.saveBar?.kind).toBe(ending);
      });
    },
  };
}

function answers(overrides: Partial<OptionsView> = {}) {
  endpoint.view = {
    options: someOptions(),
    pendingNameMigration: false,
    pendingDestinationMigration: false,
    unreadable: false,
    ...overrides,
  } satisfies OptionsView;
}

beforeEach(() => {
  endpoint.sent.length = 0;
  endpoint.holdNextRead = false;
  endpoint.holdNextWrite = false;
  endpoint.failNextWrite = false;
  answers();
});

test("an edit is sent back as the whole settings document", async () => {
  const hook = await mountHook();

  expect(hook.current.saveBar).toBeNull();
  commit(() => {
    hook.current.set("filenameTemplate", "$studio - $title");
  });
  expect(hook.current.dirty).toBe(true);
  expect(hook.current.saveBar).toEqual({ kind: "unsaved" });

  await hook.save("saved");

  expect(endpoint.sent).toHaveLength(1);
  expect(endpoint.sent[0].method).toBe("PUT");
  const sent = endpoint.sent[0].body as Record<string, unknown>;
  expect(sent.filenameTemplate).toBe("$studio - $title");
  // The whole document, not the edited member: the endpoint replaces what it is given.
  expect(Object.keys(sent)).toEqual(Object.keys(someOptions()));
  expect(hook.current.dirty).toBe(false);
});

test.each([
  ["pendingNameMigration" as const, "name" as const],
  ["pendingDestinationMigration" as const, "destination" as const],
])("an edit over a blob awaiting %s is never sent", async (pending, migration) => {
  answers({ [pending]: true });
  const hook = await mountHook();

  commit(() => {
    hook.current.set("filenameTemplate", "$studio - $title");
  });

  // Dirty is the usual reason Save lights up, so the refusal has to survive an edit, and the bar
  // has to carry which conversion is outstanding rather than reading as an ordinary unsaved edit.
  expect(hook.current.dirty).toBe(true);
  expect(hook.current.saveBar).toEqual({ kind: "blocked", migration });

  commit(() => {
    hook.current.onSave();
  });

  expect(hook.current.saving).toBe(false);
  expect(endpoint.sent, "a save was sent while a conversion was outstanding").toEqual([]);
  // Unchanged: a save that never went out reports neither an outcome nor a failure.
  expect(hook.current.saveBar).toEqual({ kind: "blocked", migration });
});

test("an unreadable stored blob offers a save although nothing is edited", async () => {
  // Nothing is dirty - the endpoint answered with the defaults - but the bad blob is still stored, and
  // a save is what replaces it.
  answers({ unreadable: true });
  const hook = await mountHook();

  expect(hook.current.dirty).toBe(false);
  expect(hook.current.recoveredFromBadBlob).toBe(true);
  expect(hook.current.saveBar).toEqual({ kind: "recovered" });

  await hook.save("saved");

  expect(endpoint.sent).toHaveLength(1);
  expect(hook.current.recoveredFromBadBlob).toBe(false);
});

test("discard restores what the endpoint answered with", async () => {
  const hook = await mountHook();

  commit(() => {
    hook.current.set("filenameTemplate", "$studio");
  });
  commit(() => {
    hook.current.discard();
  });

  expect(hook.current.options?.filenameTemplate).toBe(someOptions().filenameTemplate);
  expect(hook.current.dirty).toBe(false);
});

test("a read that began before the save does not put the older document back", async () => {
  const hook = await mountHook();
  const edited = "$studio - $title";

  commit(() => {
    hook.current.set("filenameTemplate", edited);
  });
  endpoint.holdNextRead = true;
  let reread: Promise<void> = Promise.resolve();
  commit(() => {
    reread = hook.current.load();
  });
  await hook.settled("the read to reach the endpoint", () => !endpoint.holdNextRead);

  await hook.save("saved");
  await act(async () => {
    endpoint.releaseRead();
    await reread;
    // The query tells the hook on a later turn.
    await new Promise((resolve) => setTimeout(resolve));
  });

  expect(hook.current.options?.filenameTemplate).toBe(edited);
});

test("discard after a save that failed leaves no message about changes that are gone", async () => {
  // Discard takes the edit off screen. A sentence about it that outlives it describes a state the
  // user can no longer see, and the save bar has no other condition to hide on.
  const hook = await mountHook();

  commit(() => {
    hook.current.set("filenameTemplate", "$studio - $title");
  });
  endpoint.failNextWrite = true;
  await hook.save("failed");

  commit(() => {
    hook.current.discard();
  });
  await hook.settled("the message to go", () => hook.current.saveBar === null);

  expect(hook.current.dirty).toBe(false);
  expect(hook.current.options?.filenameTemplate).toBe(someOptions().filenameTemplate);
});

test("an edit made while the save is in flight survives it", async () => {
  // Only the save bar's own two buttons go disabled for a save, so every field stays editable
  // across it. An edit made in that window is newer than the document being written, and the save
  // must not take it down with the draft it does clear.
  const hook = await mountHook();

  commit(() => {
    hook.current.set("filenameTemplate", "$studio - $title");
  });

  endpoint.holdNextWrite = true;
  commit(() => {
    hook.current.onSave();
  });
  await hook.settled("the save to reach the endpoint", () => !endpoint.holdNextWrite);

  const typedDuringSave = "$studio - $date - $title";
  commit(() => {
    hook.current.set("filenameTemplate", typedDuringSave);
  });

  endpoint.releaseWrite();
  await hook.settled("the save to end", () => !hook.current.saving);

  // The write carried the document as it stood when Save was pressed.
  expect((endpoint.sent[0].body as RenamerOptions).filenameTemplate).toBe("$studio - $title");
  expect(
    hook.current.options?.filenameTemplate,
    "the save discarded the edit typed while it was in flight",
  ).toBe(typedDuringSave);
  expect(
    hook.current.dirty,
    "the surviving edit reads as saved, so nothing offers to save it",
  ).toBe(true);
  expect(hook.current.saveBar).toEqual({ kind: "unsaved" });
});
