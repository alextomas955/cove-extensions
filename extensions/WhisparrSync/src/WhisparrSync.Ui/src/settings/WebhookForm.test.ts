// @vitest-environment jsdom
import { afterEach, expect, test } from "vitest";
import { createElement } from "react";

import { cleanup, render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import {
  WEBHOOK_ADDRESS_COPIED,
  WEBHOOK_MORE,
  WEBHOOK_REGISTER,
  WEBHOOK_REGISTER_AGAIN,
  WEBHOOK_SECRET_CLIPBOARD_NOT_REACHED,
} from "./settingsCopy";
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

function form(
  overrides: Partial<UseRegistration> = {},
  connectionReason: string | null = null,
  collapsed = false,
) {
  return createElement(WebhookForm, {
    registration: {
      view: REGISTERED,
      readFailed: false,
      address: REGISTERED.registeredAddress,
      editAddress: () => undefined,
      registering: false,
      registerFailed: false,
      refusal: null,
      register: () => undefined,
      copy: () => undefined,
      copySecret: () => undefined,
      copyResult: { status: "idle" },
      ...overrides,
    },
    connectionReason,
    collapsed,
    whisparrBase: "http://whisparr:6969",
  });
}

afterEach(cleanup);

test("a failed connection check takes the registration out, says why beside it, and leaves the address to copy", () => {
  const reason = "Unavailable until the Whisparr connection check passes.";
  render(form({}, reason));

  expect(
    screen
      .getByRole<HTMLButtonElement>("button", {
        name: /^Register again.*Unavailable until the Whisparr connection check passes\.$/,
      })
      .getAttribute("aria-disabled"),
  ).toBe("true");
  expect(screen.getAllByText(reason)).toHaveLength(1);
  expect(screen.getByRole<HTMLButtonElement>("button", { name: "Copy URL" }).disabled).toBe(false);
});

test("in the options card the address comes first and registering again is a secondary control after it", () => {
  const { container: host } = render(form());

  const field = within(host).getByRole("textbox", { name: "Webhook URL" });
  const again = within(host).getByRole("button", { name: WEBHOOK_REGISTER_AGAIN });
  expect(field.compareDocumentPosition(again) & Node.DOCUMENT_POSITION_FOLLOWING).not.toBe(0);
  expect(within(host).queryByRole("button", { name: WEBHOOK_REGISTER })).toBeNull();
});

test("each copy outcome is drawn beside the control that copied", () => {
  const rowOf = (name: string): HTMLElement => {
    const row = screen.getByRole("button", { name }).closest<HTMLElement>("div.flex");
    if (row === null) throw new Error(`no row holds ${name}`);
    return row;
  };

  render(form({ copyResult: { status: "copied", target: "secret" } }));
  expect(within(rowOf("Copy header value")).getByText(WEBHOOK_ADDRESS_COPIED)).toBeDefined();
  expect(within(rowOf("Copy URL")).queryByText(WEBHOOK_ADDRESS_COPIED)).toBeNull();
  cleanup();

  render(form({ copyResult: { status: "failed", target: "secret" } }));
  expect(
    within(rowOf("Copy header value")).getByText(WEBHOOK_SECRET_CLIPBOARD_NOT_REACHED),
  ).toBeDefined();
});

test("a callback address on localhost is described by a warning in place of its helper, and can still be registered", () => {
  const { container: host } = render(
    form({ address: "http://localhost:5073/api/extensions/whisparrsync/callback" }),
  );

  expect(
    within(host).getByRole("textbox", {
      name: "Webhook URL",
      description:
        "A Whisparr in a container cannot reach this URL. Replace localhost or 127.0.0.1 with this computer's IP address on your network, such as 192.168.1.10.",
    }),
  ).toBeDefined();
  expect(
    within(host).queryByText(
      "Change the URL only if Whisparr reaches Cove by a different name than your browser does. Leave the path as it is.",
    ),
  ).toBeNull();
  const register = within(host)
    .getAllByRole<HTMLButtonElement>("button")
    .find((button) => button.textContent.startsWith(WEBHOOK_REGISTER_AGAIN));
  expect(register?.getAttribute("aria-disabled")).toBeNull();
});

test("a callback address elsewhere is described by its helper", () => {
  render(form());

  expect(
    screen.getByRole("textbox", {
      name: "Webhook URL",
      description:
        "Change the URL only if Whisparr reaches Cove by a different name than your browser does. Leave the path as it is.",
    }),
  ).toBeDefined();
});

test("the header a webhook added by hand needs is shown with its value masked and a control to copy it", async () => {
  const copied: string[] = [];
  const { container: host } = render(
    form({ copy: () => copied.push("url"), copySecret: () => copied.push("secret") }),
  );

  expect(host.textContent).toContain(
    'To add the webhook yourself, add a Webhook connection in Whisparr\'s Settings → Connect (opens in a new tab). Paste the URL into "Webhook URL". Add this header under "Headers".',
  );
  expect(host.textContent).toContain("X-Cove-Whisparr-Sync-Secret••••••••");
  expect(host.textContent).not.toContain("6d1f3a9c88b24e07");

  await userEvent.click(within(host).getByRole("button", { name: "Copy header value" }));
  expect(copied).toEqual(["secret"]);
});

test("in the setup step the address is folded away unless it points at this machine", () => {
  const folded = render(form({}, null, true));
  const closed = folded.container.querySelector("details");
  expect(closed?.open).toBe(false);
  expect(within(folded.container).getByText(WEBHOOK_MORE)).toBeTruthy();
  cleanup();

  const local = render(
    form({ address: "http://localhost:5073/api/extensions/whisparrsync/callback" }, null, true),
  );
  expect(local.container.querySelector("details")?.open).toBe(true);
  cleanup();

  // Whisparr's refusal is fixed in the address, so the field is opened to it.
  const refused = render(form({ refusal: "Connection refused (192.168.1.20:5000)" }, null, true));
  expect(refused.container.querySelector("details")?.open).toBe(true);
  expect(within(refused.container).getByRole("button", { name: WEBHOOK_REGISTER })).toBeDefined();
});
