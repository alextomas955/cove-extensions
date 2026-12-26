// @vitest-environment jsdom
import { afterEach, beforeEach, expect, test } from "vitest";
import { createElement } from "react";

import { cleanup, render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import {
  WEBHOOK_ADDRESS_COPIED,
  WEBHOOK_CLIPBOARD_NOT_REACHED,
  WEBHOOK_SECRET_CLIPBOARD_NOT_REACHED,
} from "./settingsCopy";
import { callbackView } from "../common/lib/testAnswers";
import type { UseRegistration } from "./useRegistration";
import { WebhookForm } from "./WebhookForm";

const REGISTERED = callbackView({
  registeredAddress: "http://cove:5073/api/extensions/com.alextomas955.whisparrsync/callback",
  secretHeader: "X-Cove-Whisparr-Sync-Secret",
  secret: "6d1f3a9c88b24e07",
  lastEventSecretPosition: "outOfBand",
  lastImportAtUtc: "2026-12-12T09:20:00Z",
});

// The form as the Import webhook row draws it.
function form(overrides: Partial<UseRegistration> = {}, connectionReason: string | null = null) {
  return createElement(WebhookForm, {
    registration: {
      view: REGISTERED,
      readFailed: false,
      address: null,
      editAddress: () => undefined,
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

const written: string[] = [];

beforeEach(() => {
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

function rowOf(name: string): HTMLElement {
  const row = screen.getByRole("button", { name }).closest<HTMLElement>("div.flex");
  if (row === null) throw new Error(`no row holds ${name}`);
  return row;
}

const press = (name: string) => userEvent.click(screen.getByRole("button", { name }));

test("Copy URL copies the address without the secret, and the header value is the secret", async () => {
  render(form());
  await openByHand();

  await press("Copy URL");
  await press("Copy header value");

  expect(written).toEqual([
    "http://cove:5073/api/extensions/com.alextomas955.whisparrsync/callback",
    "6d1f3a9c88b24e07",
  ]);
});

test("a copy says so beside the control that copied, until the URL is edited", async () => {
  render(form());
  await openByHand();

  await press("Copy header value");
  expect(within(rowOf("Copy header value")).getByText(WEBHOOK_ADDRESS_COPIED)).toBeDefined();
  expect(within(rowOf("Copy URL")).queryByText(WEBHOOK_ADDRESS_COPIED)).toBeNull();

  await userEvent.type(screen.getByLabelText("Webhook URL"), "x");
  expect(screen.queryByText(WEBHOOK_ADDRESS_COPIED)).toBeNull();
});

// A Cove reached over plain http on a LAN name is not a secure context, and there the browser
// exposes no clipboard property at all.
test("with no clipboard a copy reports the failure beside its control, and shows the secret", async () => {
  Reflect.deleteProperty(navigator, "clipboard");
  render(form());
  await openByHand();

  await press("Copy URL");
  expect(within(rowOf("Copy URL")).getByText(WEBHOOK_CLIPBOARD_NOT_REACHED)).toBeDefined();
  expect(screen.queryByText(REGISTERED.secret)).toBeNull();

  await press("Copy header value");
  expect(
    within(rowOf("Copy header value")).getByText(WEBHOOK_SECRET_CLIPBOARD_NOT_REACHED),
  ).toBeDefined();
  // The answer asks the reader to select the value, so the value has to be there to select.
  expect(within(rowOf("Copy header value")).getByText(REGISTERED.secret)).toBeDefined();
});

test("an edited URL gives way to the address of a new registration", async () => {
  const { rerender } = render(form());
  await openByHand();
  const url = () => screen.getByLabelText<HTMLInputElement>("Webhook URL").value;
  await userEvent.type(screen.getByLabelText("Webhook URL"), "x");
  expect(url()).toBe(`${REGISTERED.registeredAddress}x`);

  rerender(form({ view: { ...REGISTERED, registeredAddress: "http://moved:5073/callback" } }));

  expect(url()).toBe("http://moved:5073/callback");
});

test("the header a webhook added by hand needs is shown with its value masked and a control to copy it", async () => {
  const { container: host } = render(form());
  await openByHand();

  expect(host.textContent).toContain(
    'Add a Webhook connection in Whisparr\'s Settings → Connect (opens in a new tab). Paste the URL into "Webhook URL". Add this header under "Headers".',
  );
  expect(host.textContent).toContain("X-Cove-Whisparr-Sync-Secret••••••••");
  expect(host.textContent).not.toContain("6d1f3a9c88b24e07");
});
