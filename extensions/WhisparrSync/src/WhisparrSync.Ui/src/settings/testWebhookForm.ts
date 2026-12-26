/** The controls of the import webhook as the Import webhook row draws them. */
import { createElement } from "react";
import { screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { callbackView } from "../common/lib/testAnswers";
import type { UseRegistration } from "./useRegistration";
import { WebhookForm } from "./WebhookForm";

export const REGISTERED = callbackView({
  registeredAddress: "http://cove:5073/api/extensions/com.alextomas955.whisparrsync/callback",
  secretHeader: "X-Cove-Whisparr-Sync-Secret",
  secret: "6d1f3a9c88b24e07",
  lastEventSecretPosition: "outOfBand",
  lastImportAtUtc: "2026-12-12T09:20:00Z",
});

// The form as the Import webhook row draws it.
export function form(
  overrides: Partial<UseRegistration> = {},
  connectionReason: string | null = null,
) {
  return createElement(WebhookForm, {
    registration: {
      view: REGISTERED,
      readFailed: false,
      address: null,
      editAddress: () => undefined,
      typedUrl: null,
      editUrl: () => undefined,
      discardAddress: () => undefined,
      press: { kind: "atRest" },
      answer: null,
      reached: null,
      connect: () => undefined,
      tryAddress: () => undefined,
      ...overrides,
    },
    connectionReason,
    mode: "connection",
    whisparrBase: "http://whisparr:6969",
  });
}

export const openByHand = () =>
  userEvent.click(screen.getByRole("button", { name: "Add the webhook in Whisparr yourself" }));
