// @vitest-environment jsdom
import { expect, test } from "vitest";
import { renderHook, waitFor } from "@testing-library/react";

import { callsTo, onRoute } from "../../common/lib/testHost";
import { callbackView, SETUP_READY } from "../../common/lib/testAnswers";
import { withQueryClient } from "@cove-extensions/ui-shared/testQueryClient";
import { useRegistration } from "./useRegistration";
import { useSetupCheck } from "../setup/useSetupCheck";

// Opening the page reads both at once, and the setup reading may record its finding after the
// status was read.
test("the webhook status is read again when the first setup reading arrives after it", async () => {
  onRoute("GET", "callback/status", callbackView());
  onRoute("GET", "setup", SETUP_READY);
  const hook = renderHook(() => ({ registration: useRegistration(), setup: useSetupCheck() }), {
    wrapper: ({ children }) => withQueryClient(children),
  });

  await waitFor(() => {
    expect(callsTo("GET", "callback/status")).toHaveLength(2);
  });
  expect(hook.result.current.registration.view).not.toBeNull();
});
