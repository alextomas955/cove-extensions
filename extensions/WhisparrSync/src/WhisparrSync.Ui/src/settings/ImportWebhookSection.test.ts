// @vitest-environment jsdom
import { afterEach, expect, test } from "vitest";
import { createElement } from "react";

import { cleanup, render, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import {
  CALLBACK_NOT_CHECKED_YET,
  WEBHOOK_ADDRESS,
  WEBHOOK_READING_THE_STATUS,
  WEBHOOK_REGISTER,
  WEBHOOK_STATUS_NOT_READ,
} from "./settingsCopy";
import type { CallbackView } from "../wire";
import { ImportWebhookSection } from "./ImportWebhookSection";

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

const NOT_CHECKED: CallbackView = { ...REGISTERED, status: "notCheckedYet" };

function section(overrides: {
  address?: string;
  view?: CallbackView | null;
  readFailed?: boolean;
  sharedReason?: string;
}) {
  return createElement(ImportWebhookSection, {
    view: overrides.view === undefined ? REGISTERED : overrides.view,
    readFailed: overrides.readFailed ?? false,
    address: overrides.address ?? REGISTERED.registeredAddress,
    registering: false,
    registerError: null,
    copyResult: { status: "idle" },
    now: Date.parse("2026-12-12T09:30:00Z"),
    sharedReason: overrides.sharedReason ?? null,
    connectionReason: null,
    onAddressChange: () => undefined,
    onCopy: () => undefined,
    onCopySecret: () => undefined,
    onRegister: () => undefined,
  });
}

afterEach(cleanup);

test("the callback address label is an uppercase mono micro-label", () => {
  const { container: host } = render(section({}));

  const label = [...host.querySelectorAll("label")].find(
    (element) => element.textContent === WEBHOOK_ADDRESS,
  );
  expect(label, "the section draws no label for the callback address").toBeDefined();
  expect([...(label?.classList ?? [])]).toEqual(
    expect.arrayContaining(["uppercase", "font-mono", "text-xs", "tracking-wide"]),
  );
});

test("the section offers one accent control, and it is the one that registers", () => {
  const { container: host } = render(section({}));

  const buttons = within(host).getAllByRole<HTMLButtonElement>("button");
  expect(buttons.length, "the section offers nothing to press").toBeGreaterThan(1);
  const accent = buttons.filter((button) => button.className.split(" ").includes("bg-accent"));
  expect(accent, "the section draws more than one accent control").toHaveLength(1);
  expect(
    accent[0].textContent.startsWith(WEBHOOK_REGISTER),
    "the section's accent control is something other than the registration",
  ).toBe(true);
});

test("a hairline closes the address off from the controls that hand it over", () => {
  const { container: host } = render(section({}));

  const register = within(host)
    .getAllByRole<HTMLButtonElement>("button")
    .find((button) => button.textContent.startsWith(WEBHOOK_REGISTER));
  const divided = register?.closest(".border-t");
  expect(divided, "the controls are separated from the address by spacing alone").not.toBeNull();
  expect([...(divided?.classList ?? [])]).toEqual(
    expect.arrayContaining(["border-t", "border-border"]),
  );
});

test("the status tells reading, checked, never checked and unreadable apart", () => {
  const { container: reading } = render(section({ view: null }));
  const { container: checked } = render(section({}));
  const { container: never } = render(section({ view: NOT_CHECKED }));
  const { container: failed } = render(section({ view: null, readFailed: true }));

  const sentences = [reading, checked, never, failed].map((host) => host.textContent);
  expect(sentences[0]).toContain(WEBHOOK_READING_THE_STATUS);
  expect(sentences[1]).toContain("Registered. Last import: 10 min ago.");
  expect(sentences[2]).toContain(CALLBACK_NOT_CHECKED_YET);
  expect(sentences[3]).toContain(WEBHOOK_STATUS_NOT_READ);
  expect(new Set(sentences).size, "two of the four read the same").toBe(4);
});

test("the shared reason takes the registration out without repeating itself beside it", () => {
  const reason = "Cove could not read the stored connection.";
  const { container: host } = render(section({ sharedReason: reason }));

  const refused = within(host)
    .getAllByRole<HTMLButtonElement>("button")
    .filter((button) => button.disabled);
  expect(refused.length, "nothing was refused while the store was unreadable").toBeGreaterThan(0);
  for (const button of refused) {
    expect(
      button.textContent.endsWith(reason),
      "a refusal ends with something other than its reason",
    ).toBe(true);
    expect(button.textContent, "a refused control is its reason and nothing else").not.toBe(reason);
  }
  const stated = host.textContent.split(reason).length - 1;
  expect(stated, "the section states the shared reason somewhere other than on a control").toBe(
    refused.length,
  );
});

test("a callback address on localhost is warned about and can still be registered", () => {
  const { container: host } = render(
    section({ address: "http://localhost:5073/api/extensions/whisparrsync/callback" }),
  );

  expect(within(host).getByRole("note").textContent).toBe(
    "This address points at this machine. A Whisparr in a container cannot reach it there. Use the name Whisparr reaches Cove at, such as host.docker.internal.",
  );
  const register = within(host)
    .getAllByRole<HTMLButtonElement>("button")
    .find((button) => button.textContent.startsWith(WEBHOOK_REGISTER));
  expect(register?.disabled).toBe(false);
});

test("the header a webhook added by hand needs is shown with its value and a control to copy it", async () => {
  const copied: string[] = [];
  const { container: host } = render(
    createElement(ImportWebhookSection, {
      view: REGISTERED,
      readFailed: false,
      address: REGISTERED.registeredAddress,
      registering: false,
      registerError: null,
      copyResult: { status: "idle" },
      now: Date.parse("2026-12-12T09:30:00Z"),
      sharedReason: null,
      connectionReason: null,
      onAddressChange: () => undefined,
      onCopy: () => copied.push("url"),
      onCopySecret: () => copied.push("secret"),
      onRegister: () => undefined,
    }),
  );

  expect(host.textContent).toContain(
    "To add the webhook in Whisparr yourself, paste the URL into Webhook URL. Under Headers, add this header too.",
  );
  expect(host.textContent).toContain("X-Cove-Whisparr-Sync-Secret");
  expect(host.textContent).toContain("6d1f3a9c88b24e07");

  await userEvent.click(within(host).getByRole("button", { name: "Copy header value" }));
  expect(copied).toEqual(["secret"]);
});
