// @vitest-environment jsdom
import { afterEach, beforeEach, expect, test, vi } from "vitest";
import type { QueryClient } from "@tanstack/react-query";
import { act, cleanup, renderHook, waitFor } from "@testing-library/react";

import { callsTo, onRoute, resetHost, TRUNCATED_ANSWER } from "../../common/lib/testHost";
import { callbackView, SETUP_READY } from "../../common/lib/testAnswers";
import { withQueryClient } from "../../common/lib/testQueryClient";
import { createSetupQueryClient } from "../../common/lib/testSetup";

vi.mock("@cove/runtime/api", () => import("../../common/lib/testHost"));

const { useRegistration } = await import("./useRegistration");
const { useSetupCheck } = await import("../setup/useSetupCheck");

beforeEach(resetHost);
afterEach(cleanup);

// The webhook beside the setup reading, as the page mounts them.
function mount(client?: QueryClient) {
  return renderHook(() => ({ registration: useRegistration(), setup: useSetupCheck() }), {
    wrapper: ({ children }) => withQueryClient(children, client),
  });
}

// A setup reading records the webhook status it found, so the status is read again when a new
// reading arrives. The reading already held when the hook mounted asks for nothing more.
test("the webhook status is read again when Check again takes a new setup reading", async () => {
  onRoute("GET", "callback/status", callbackView());
  onRoute("GET", "setup", SETUP_READY);
  onRoute("POST", "setup/check", { ...SETUP_READY, checkedAtUtc: "2026-12-01T10:00:00Z" });
  const client = createSetupQueryClient(SETUP_READY);
  const hook = mount(client);
  await waitFor(() => {
    expect(hook.result.current.registration.view).not.toBeNull();
    expect(hook.result.current.setup.view).not.toBeNull();
  });
  expect(callsTo("GET", "callback/status")).toHaveLength(1);

  act(() => {
    hook.result.current.setup.checkAgain();
  });

  await waitFor(() => {
    expect(callsTo("GET", "callback/status")).toHaveLength(2);
  });
});

// Opening the page reads both at once, and the setup reading may record its finding after the
// status was read.
test("the webhook status is read again when the first setup reading arrives after it", async () => {
  onRoute("GET", "callback/status", callbackView());
  onRoute("GET", "setup", SETUP_READY);
  const hook = mount();

  await waitFor(() => {
    expect(callsTo("GET", "callback/status")).toHaveLength(2);
  });
  expect(hook.result.current.registration.view).not.toBeNull();
});

test("a registration whose reply could not be read is a failed registration", async () => {
  onRoute("GET", "callback/status", callbackView());
  onRoute("POST", "callback/register", TRUNCATED_ANSWER);
  const hook = mount(createSetupQueryClient());
  await waitFor(() => {
    expect(hook.result.current.registration.view).not.toBeNull();
  });

  act(() => {
    hook.result.current.registration.connect();
  });

  await waitFor(() => {
    expect(hook.result.current.registration.press.kind).toBe("unanswered");
  });
});
