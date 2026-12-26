// @vitest-environment jsdom
import { afterEach, beforeEach, expect, test } from "vitest";
import { cleanup, render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import {
  WEBHOOK_ADDRESS_COPIED,
  WEBHOOK_CLIPBOARD_NOT_REACHED,
  WEBHOOK_SECRET_CLIPBOARD_NOT_REACHED,
} from "./settingsCopy";
import { openByHand, form, REGISTERED } from "./testWebhookForm";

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

test("the header a webhook added by hand needs is shown with its value masked and a control to copy it", async () => {
  const { container: host } = render(form());
  await openByHand();

  expect(host.textContent).toContain(
    'Add a Webhook connection in Whisparr\'s Settings → Connect (opens in a new tab). Paste the URL into "Webhook URL". Add this header under "Headers".',
  );
  expect(host.textContent).toContain("X-Cove-Whisparr-Sync-Secret••••••••");
  expect(host.textContent).not.toContain("6d1f3a9c88b24e07");
});
