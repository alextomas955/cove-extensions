// @vitest-environment jsdom
import { test, expect, vi, beforeEach, afterEach } from "vitest";

const host = vi.hoisted(() => {
  // The setup file has already loaded the client over the scripted Cove. This suite loads it again
  // over the mock below.
  vi.resetModules();
  return {
    calls: [] as { path: string; init: RequestInit }[],
    reply: null as Response | null,
  };
});

vi.mock("@cove/runtime/api", () => ({
  extensionFetch: (path: string, init: RequestInit) => {
    host.calls.push({ path, init });
    return Promise.resolve(host.reply ?? new Response("{}", { status: 200 }));
  },
}));

const { renamerGetLibraryRenameResult, renamerSaveOptions } = await import("../../wire/sdk.gen");
const { ApiError } = await import("@cove-extensions/ui-shared/extensionRequest");
await import("./wireErrors");

beforeEach(() => {
  host.calls.length = 0;
  host.reply = null;
});

afterEach(() => {
  vi.useRealTimers();
});

test("a request reaches the host as a same-origin path, with no origin in front of it", async () => {
  host.reply = new Response(JSON.stringify({ renamed: 1 }), {
    status: 200,
    headers: { "Content-Type": "application/json" },
  });

  await renamerGetLibraryRenameResult({ path: { runId: "r1" } });

  expect(host.calls).toHaveLength(1);
  expect(host.calls[0].path).toBe(
    "/api/extensions/com.alextomas955.renamer/last-library-rename/r1",
  );
  expect(host.calls[0].init.method).toBe("GET");
});

test("a body survives being taken off the Request the client built", async () => {
  host.reply = new Response(null, { status: 204 });

  await renamerSaveOptions({ body: { filenameTemplate: "$title" } });

  expect(host.calls).toHaveLength(1);
  expect(host.calls[0].init.method).toBe("PUT");
  expect(host.calls[0].init.body).toBe(JSON.stringify({ filenameTemplate: "$title" }));
});

test("a failed request arrives as an ApiError carrying the status the body does not", async () => {
  host.reply = new Response("scan superseded", { status: 404, statusText: "Not Found" });

  const err = await renamerGetLibraryRenameResult({ path: { runId: "gone" } }).then(
    () => null,
    (e: unknown) => e,
  );

  expect(err, "a 404 resolved instead of throwing").toBeInstanceOf(ApiError);
  expect((err as InstanceType<typeof ApiError>).status).toBe(404);
  expect((err as InstanceType<typeof ApiError>).body).toContain("superseded");
});
