import { beforeEach, expect, test, vi } from "vitest";

const extensionFetch = vi.hoisted(() =>
  vi.fn<(path: string, init: RequestInit) => Promise<Response>>(),
);
vi.mock("@cove/runtime/api", () => ({ extensionFetch }));

import {
  ApiError,
  createClientConfig,
  errorText,
  hostErrorInterceptor,
  isRefusal,
} from "./extensionRequest";

const { fetch: fetchThroughHost } = createClientConfig({});

const intercept = hostErrorInterceptor();

beforeEach(() => {
  extensionFetch.mockReset();
  extensionFetch.mockResolvedValue(new Response("{}"));
});

test("a request reaches the host as a path with its query, with no origin and no body", async () => {
  await fetchThroughHost(new Request("https://cove.example/api/extensions/sample/rows?page=2"));

  expect(extensionFetch).toHaveBeenCalledOnce();
  const [path, init] = extensionFetch.mock.calls[0];
  expect(path).toBe("/api/extensions/sample/rows?page=2");
  expect(init.method).toBe("GET");
  // The browser refuses a GET that has even an empty body.
  expect(init.body).toBeUndefined();
});

test("a body and its headers survive being taken off the Request", async () => {
  await fetchThroughHost(
    new Request("https://cove.example/api/extensions/sample/options", {
      method: "PUT",
      headers: { "Content-Type": "application/json" },
      body: '{"template":"$title"}',
    }),
  );

  const [, init] = extensionFetch.mock.calls[0];
  expect(init.method).toBe("PUT");
  expect(init.body).toBe('{"template":"$title"}');
  expect(new Headers(init.headers).get("Content-Type")).toBe("application/json");
});

test.each([
  ["a problem body reads as its detail", 409, { title: "Conflict", detail: "Busy." }, "409 Busy."],
  // Cove's authorization refuses a request before the extension is reached, and writes plain JSON
  // with no RFC 9457 member.
  [
    "a refusal the host wrote reads as its message",
    401,
    { code: "UNAUTHORIZED", message: "Authentication required." },
    "401 Authentication required.",
  ],
  [
    "any other body reads as what the route sent",
    502,
    "upstream exploded",
    "502 upstream exploded",
  ],
])("%s", (_name, status, thrown, shown) => {
  const err = intercept(thrown, new Response(null, { status }));

  expect(err).toBeInstanceOf(ApiError);
  expect(errorText(err)).toBe(shown);
});

test.each([
  ["a 4xx is a refusal", 403, true],
  ["a server that failed while working is not a refusal", 500, false],
])("%s", (_name, status, refusal) => {
  expect(isRefusal(intercept("", new Response(null, { status })))).toBe(refusal);
});

test("a 2xx reply the client could not read is not an answer the server gave", () => {
  const err = intercept(new SyntaxError("Unexpected end of JSON input"), new Response("{"));

  expect(err).not.toBeInstanceOf(ApiError);
  expect(isRefusal(err)).toBe(false);
  expect(errorText(err)).toBe("the server's reply could not be read: Unexpected end of JSON input");
});

test("a request that never reached the server carries no status", () => {
  const dropped = new TypeError("Failed to fetch");

  expect(intercept(dropped, undefined)).toBe(dropped);
  expect(isRefusal(dropped)).toBe(false);
});
