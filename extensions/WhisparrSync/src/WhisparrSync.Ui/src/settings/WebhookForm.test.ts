// @vitest-environment jsdom
import { afterEach, expect, test } from "vitest";
import { createElement } from "react";

import { cleanup, render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { WEBHOOK_ADDRESS_COPIED, WEBHOOK_SECRET_CLIPBOARD_NOT_REACHED } from "./settingsCopy";
import type { CallbackView } from "../wire";
import type { UseRegistration } from "./useRegistration";
import { WebhookForm } from "./WebhookForm";

const REGISTERED: CallbackView = {
  status: "registered",
  secretHeader: "X-Cove-Whisparr-Sync-Secret",
  secret: "6d1f3a9c88b24e07",
  registeredAddress: "http://cove:5073/api/extensions/whisparrsync/callback",
  lastEventSecretPosition: "outOfBand",
  lastImportAtUtc: "2026-12-12T09:20:00Z",
  refusal: null,
  registrationIsSafe: true,
  coveAddress: "http://cove:5073",
  unreached: [],
};

// The form as the Import webhook row draws it.
function form(overrides: Partial<UseRegistration> = {}, connectionReason: string | null = null) {
  return createElement(WebhookForm, {
    registration: {
      view: REGISTERED,
      readFailed: false,
      address: null,
      editAddress: () => undefined,
      discardAddress: () => undefined,
      url: REGISTERED.registeredAddress,
      editUrl: () => undefined,
      registering: false,
      connecting: false,
      registerFailed: false,
      refusal: null,
      unreached: [],
      reached: null,
      connect: () => undefined,
      tryAddress: () => undefined,
      copy: () => undefined,
      copySecret: () => undefined,
      copyResult: { status: "idle" },
      ...overrides,
    },
    connectionReason,
    mode: "connection",
    whisparrBase: "http://whisparr:6969",
  });
}

afterEach(cleanup);

const openByHand = () =>
  userEvent.click(screen.getByRole("button", { name: "Add the webhook in Whisparr yourself" }));

test("a failed connection check makes Try this address unavailable, says why beside it, and leaves the URL to copy", async () => {
  const reason = "Unavailable until the Whisparr connection check passes.";
  render(form({}, reason));
  await openByHand();

  expect(
    screen
      .getByRole<HTMLButtonElement>("button", {
        name: /^Try this address.*Unavailable until the Whisparr connection check passes\.$/,
      })
      .getAttribute("aria-disabled"),
  ).toBe("true");
  expect(screen.getAllByText(reason)).toHaveLength(1);
  expect(screen.getByRole<HTMLButtonElement>("button", { name: "Copy URL" }).disabled).toBe(false);
});

test("each copy outcome is drawn beside the control that copied", async () => {
  const rowOf = (name: string): HTMLElement => {
    const row = screen.getByRole("button", { name }).closest<HTMLElement>("div.flex");
    if (row === null) throw new Error(`no row holds ${name}`);
    return row;
  };

  render(form({ copyResult: { status: "copied", target: "secret" } }));
  await openByHand();
  expect(within(rowOf("Copy header value")).getByText(WEBHOOK_ADDRESS_COPIED)).toBeDefined();
  expect(within(rowOf("Copy URL")).queryByText(WEBHOOK_ADDRESS_COPIED)).toBeNull();
  cleanup();

  render(form({ copyResult: { status: "failed", target: "secret" } }));
  await openByHand();
  expect(
    within(rowOf("Copy header value")).getByText(WEBHOOK_SECRET_CLIPBOARD_NOT_REACHED),
  ).toBeDefined();
  // The answer asks the reader to select the value, so the value has to be there to select.
  expect(within(rowOf("Copy header value")).getByText(REGISTERED.secret)).toBeDefined();
});

test("the header a webhook added by hand needs is shown with its value masked and a control to copy it", async () => {
  const copied: string[] = [];
  const { container: host } = render(
    form({ copy: () => copied.push("url"), copySecret: () => copied.push("secret") }),
  );
  await openByHand();

  expect(host.textContent).toContain(
    'Add a Webhook connection in Whisparr\'s Settings → Connect (opens in a new tab). Paste the URL into "Webhook URL". Add this header under "Headers".',
  );
  expect(host.textContent).toContain("X-Cove-Whisparr-Sync-Secret••••••••");
  expect(host.textContent).not.toContain("6d1f3a9c88b24e07");

  await userEvent.click(within(host).getByRole("button", { name: "Copy header value" }));
  expect(copied).toEqual(["secret"]);
});
