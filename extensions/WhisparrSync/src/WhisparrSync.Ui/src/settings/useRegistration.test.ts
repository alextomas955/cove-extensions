// @vitest-environment jsdom
import { afterEach, beforeEach, expect, test, vi } from "vitest";
import { act, cleanup, renderHook, waitFor } from "@testing-library/react";

import { onRoute, resetHost } from "../common/lib/testHost";
import { withQueryClient } from "../common/lib/testQueryClient";
import type { CallbackView } from "../wire";

vi.mock("@cove/runtime/api", () => import("../common/lib/testHost"));

const { useRegistration } = await import("./useRegistration");

const VIEW: CallbackView = {
  status: "registered",
  registeredAddress: "http://cove:5073/api/extensions/com.alextomas955.whisparrsync/callback",
  secretHeader: "X-Cove-Whisparr-Sync-Secret",
  secret: "6d1f3a9c88b24e07",
  lastEventSecretPosition: null,
  lastImportAtUtc: null,
  refusal: null,
  registrationIsSafe: true,
};

const written: string[] = [];

beforeEach(() => {
  resetHost();
  written.length = 0;
  Object.defineProperty(navigator, "clipboard", {
    configurable: true,
    value: {
      writeText: (text: string) => {
        written.push(text);
        return Promise.resolve();
      },
    },
  });
});

afterEach(cleanup);

test("Copy URL copies the address without the secret, and the header value is the secret", async () => {
  onRoute("GET", "callback/status", VIEW);
  const hook = renderHook(() => useRegistration(), {
    wrapper: ({ children }) => withQueryClient(children),
  });
  await waitFor(() => {
    expect(hook.result.current.view, "the callback status never arrived").not.toBeNull();
  });

  expect(hook.result.current.address).toBe(
    "http://cove:5073/api/extensions/com.alextomas955.whisparrsync/callback",
  );

  act(() => {
    hook.result.current.copy();
  });
  act(() => {
    hook.result.current.copySecret();
  });

  expect(written).toEqual([
    "http://cove:5073/api/extensions/com.alextomas955.whisparrsync/callback",
    "6d1f3a9c88b24e07",
  ]);
});
