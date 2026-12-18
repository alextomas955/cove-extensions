// @vitest-environment jsdom
import { afterEach, expect, test } from "vitest";
import { createElement } from "react";

import { cleanup, render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { WEBHOOK_MORE, WEBHOOK_REGISTER } from "./settingsCopy";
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
      registerError: null,
      register: () => undefined,
      copy: () => undefined,
      copySecret: () => undefined,
      copyResult: { status: "idle" },
      ...overrides,
    },
    connectionReason,
    collapsed,
  });
}

afterEach(cleanup);

test("a failed connection check takes the registration out and leaves the address to copy", () => {
  render(form({}, "Unavailable until the Whisparr connection check passes."));

  expect(
    screen.getByRole<HTMLButtonElement>("button", {
      name: /^Register in Whisparr.*Unavailable until the Whisparr connection check passes\.$/,
    }).disabled,
  ).toBe(true);
  expect(screen.getByRole<HTMLButtonElement>("button", { name: "Copy URL" }).disabled).toBe(false);
});

test("a callback address on localhost is described by a warning in place of its helper, and can still be registered", () => {
  const { container: host } = render(
    form({ address: "http://localhost:5073/api/extensions/whisparrsync/callback" }),
  );

  expect(
    within(host).getByRole("textbox", {
      name: "Callback address",
      description:
        "A Whisparr in a container cannot reach this address. Enter the name Whisparr reaches Cove at, such as host.docker.internal.",
    }),
  ).toBeDefined();
  expect(
    within(host).queryByText(
      "Change the address only if Whisparr reaches Cove somewhere other than you do. Leave the path as it is.",
    ),
  ).toBeNull();
  const register = within(host)
    .getAllByRole<HTMLButtonElement>("button")
    .find((button) => button.textContent.startsWith(WEBHOOK_REGISTER));
  expect(register?.disabled).toBe(false);
});

test("a callback address elsewhere is described by its helper", () => {
  render(form());

  expect(
    screen.getByRole("textbox", {
      name: "Callback address",
      description:
        "Change the address only if Whisparr reaches Cove somewhere other than you do. Leave the path as it is.",
    }),
  ).toBeDefined();
});

test("the header a webhook added by hand needs is shown with its value and a control to copy it", async () => {
  const copied: string[] = [];
  const { container: host } = render(
    form({ copy: () => copied.push("url"), copySecret: () => copied.push("secret") }),
  );

  expect(host.textContent).toContain(
    "To add the webhook in Whisparr yourself, paste the URL into Webhook URL. Under Headers, add this header too.",
  );
  expect(host.textContent).toContain("X-Cove-Whisparr-Sync-Secret");
  expect(host.textContent).toContain("6d1f3a9c88b24e07");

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
});
