// @vitest-environment jsdom
// What the options hook shows from one `GET /options`, and what it sends back. The endpoint decides
// whether a save is allowed, and a hook that ignored it would offer a Save the server refuses.
import { test, expect, beforeEach } from "vitest";
import { renderHook, act, waitFor } from "@testing-library/react";

import { useRenamerOptions } from "./useRenamerOptions";
import { optionsView, serveOptions, someOptions } from "./testOptions";
import { withQueryClient } from "@cove-extensions/ui-shared/testQueryClient";
import type { OptionsView, RenamerOptions } from "./options";
import { callsTo, errorAnswer, onRoute } from "../common/lib/testHost";

// Apply a synchronous change and return once React has committed it. `set` and `discard` are plain
// state writes, so the commit is all there is to wait for; anything a change starts is waited for by
// the condition it settles, not by a yield.
const commit = (change: () => void) => {
  act(change);
};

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

beforeEach(() => {
  serveOptions();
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

  expect(callsTo("PUT", "options")).toHaveLength(1);
  const sent = callsTo("PUT", "options")[0].body as Record<string, unknown>;
  expect(sent.filenameTemplate).toBe("$studio - $title");
  // The whole document, not the edited member: the endpoint replaces what it is given.
  expect(Object.keys(sent)).toEqual(Object.keys(someOptions()));
  expect(hook.current.dirty).toBe(false);
});

test.each([
  ["pendingNameMigration" as const, "name" as const],
  ["pendingDestinationMigration" as const, "destination" as const],
])("an edit over a blob awaiting %s is never sent", async (pending, migration) => {
  serveOptions(optionsView({ [pending]: true }));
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
  expect(callsTo("PUT", "options"), "a save was sent while a conversion was outstanding").toEqual(
    [],
  );
  // Unchanged: a save that never went out reports neither an outcome nor a failure.
  expect(hook.current.saveBar).toEqual({ kind: "blocked", migration });
});

test("an unreadable stored blob offers a save although nothing is edited", async () => {
  // Nothing is dirty - the endpoint answered with the defaults - but the bad blob is still stored, and
  // a save is what replaces it.
  serveOptions(optionsView({ unreadable: true }));
  const hook = await mountHook();

  expect(hook.current.dirty).toBe(false);
  expect(hook.current.recoveredFromBadBlob).toBe(true);
  expect(hook.current.saveBar).toEqual({ kind: "recovered" });

  await hook.save("saved");

  expect(callsTo("PUT", "options")).toHaveLength(1);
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
  const heldRead = Promise.withResolvers<OptionsView>();
  onRoute("GET", "options", () => heldRead.promise);
  const readsBefore = callsTo("GET", "options").length;
  let reread: Promise<void> = Promise.resolve();
  commit(() => {
    reread = hook.current.load();
  });
  await hook.settled(
    "the read to reach the endpoint",
    () => callsTo("GET", "options").length > readsBefore,
  );

  await hook.save("saved");
  await act(async () => {
    heldRead.resolve(optionsView());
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
  onRoute("PUT", "options", errorAnswer(503));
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

  const heldWrite = Promise.withResolvers<undefined>();
  onRoute("PUT", "options", async ({ body }) => {
    await heldWrite.promise;
    return optionsView({ options: body as RenamerOptions });
  });
  commit(() => {
    hook.current.onSave();
  });
  await hook.settled(
    "the save to reach the endpoint",
    () => callsTo("PUT", "options").length === 1,
  );

  const typedDuringSave = "$studio - $date - $title";
  commit(() => {
    hook.current.set("filenameTemplate", typedDuringSave);
  });

  heldWrite.resolve(undefined);
  await hook.settled("the save to end", () => !hook.current.saving);

  // The write carried the document as it stood when Save was pressed.
  expect((callsTo("PUT", "options")[0].body as RenamerOptions).filenameTemplate).toBe(
    "$studio - $title",
  );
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
