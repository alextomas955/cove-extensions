// @vitest-environment jsdom
import { test, expect, beforeEach } from "vitest";
import { renderHook, act, waitFor } from "@testing-library/react";

import { useRenamerOptions } from "./useRenamerOptions";
import { optionsView, serveOptions, someOptions } from "./testOptions";
import { withQueryClient } from "@cove-extensions/ui-shared/testQueryClient";
import type { OptionsView, RenamerOptions } from "./options";
import { callsTo, errorAnswer, onRoute } from "../common/lib/testHost";

const commit = (change: () => void) => {
  act(change);
};

async function mountHook() {
  const hook = renderHook(() => useRenamerOptions(), {
    wrapper: ({ children }) => withQueryClient(children),
  });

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
  // The server replaces the whole document.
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

  // An edit must not unlock the save.
  expect(hook.current.dirty).toBe(true);
  expect(hook.current.saveBar).toEqual({ kind: "blocked", migration });

  commit(() => {
    hook.current.onSave();
  });

  expect(hook.current.saving).toBe(false);
  expect(callsTo("PUT", "options"), "a save was sent while a conversion was outstanding").toEqual(
    [],
  );
  expect(hook.current.saveBar).toEqual({ kind: "blocked", migration });
});

test("an unreadable stored blob offers a save although nothing is edited", async () => {
  // Nothing is edited, but a save replaces the unreadable document.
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
  // The fields stay editable during a save.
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
