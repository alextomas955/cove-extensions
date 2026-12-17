// @vitest-environment jsdom
import { afterEach, expect, test } from "vitest";
import { createElement } from "react";

import { cleanup, render, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import {
  CONNECT_ADDRESS,
  CONNECT_API_KEY,
  CONNECT_TESTING,
  CONNECT_WEB_ADDRESS,
  CONNECT_WEB_ADDRESS_HELPER,
  KEY_IS_SET,
  KEY_WILL_BE_REMOVED_ON_SAVE,
  NEW_KEY_WILL_BE_SAVED,
} from "./settingsCopy";
import type { WhisparrSyncConnectionSettingsView, WhisparrSyncSettingsView } from "../wire";
import { ConnectionSection } from "./ConnectionSection";
import type { TransientTest } from "./connectLogic";
import type { SettingsDraft } from "./settingsDraftLogic";

const STORED: WhisparrSyncConnectionSettingsView = {
  address: "http://whisparr:6969",
  keyIsSet: true,
  recordedVersion: null,
  versionVerifiedAtUtc: null,
  lastReachableAtUtc: null,
};

function settingsWith(connection: WhisparrSyncConnectionSettingsView): WhisparrSyncSettingsView {
  return { upgradeBehavior: "add", webAddress: "", linkAfterScan: false, connection };
}

const NO_DRAFT: SettingsDraft = {
  address: "http://whisparr:6969",
  apiKey: "",
  keyCleared: false,
  webAddress: "",
  upgradeBehavior: "add",
  linkAfterScan: false,
};

function section(overrides: {
  stored?: WhisparrSyncConnectionSettingsView;
  draft?: SettingsDraft;
  test?: TransientTest;
  onWebAddressChange?: (next: string) => void;
}) {
  return createElement(ConnectionSection, {
    settings: settingsWith(overrides.stored ?? STORED),
    draft: overrides.draft ?? NO_DRAFT,
    test: overrides.test ?? { phase: "none" },
    onAddressChange: () => undefined,
    onKeyChange: () => undefined,
    onClearStoredKey: () => undefined,
    onWebAddressChange: overrides.onWebAddressChange ?? (() => undefined),
    onTest: () => undefined,
  });
}

afterEach(cleanup);

test("every field label in the section is an uppercase mono micro-label", () => {
  const { container: host } = render(section({}));

  for (const text of [CONNECT_ADDRESS, CONNECT_API_KEY, CONNECT_WEB_ADDRESS]) {
    const label = [...host.querySelectorAll("label, span")].find(
      (element) => element.textContent === text,
    );
    expect(label, `the section draws no label reading ${text}`).toBeDefined();
    expect([...(label?.classList ?? [])], `${text} is not drawn as a mono micro-label`).toEqual(
      expect.arrayContaining(["uppercase", "font-mono", "text-xs", "tracking-wide"]),
    );
  }
});

test("typing in the web address field hands the caller what was typed", async () => {
  const user = userEvent.setup();
  const typed: string[] = [];
  const { container: host } = render(
    section({
      onWebAddressChange: (next) => {
        typed.push(next);
      },
    }),
  );

  await user.type(within(host).getByLabelText(CONNECT_WEB_ADDRESS), "h");

  expect(typed).toEqual(["h"]);
});

test.each([
  [CONNECT_ADDRESS, "Where Cove itself reaches Whisparr, including the port."],
  [CONNECT_WEB_ADDRESS, CONNECT_WEB_ADDRESS_HELPER],
])("the field named %s is described by its helper text", (name, description) => {
  const { container: host } = render(section({}));

  const field = within(host).getByRole("textbox", { name });
  expect(within(host).queryByRole("textbox", { description })).toBe(field);
});

test("a connected test names the version Whisparr reported, and nothing else", () => {
  const { container: host } = render(
    section({
      test: {
        phase: "answered",
        address: "http://whisparr:6969",
        result: {
          kind: "connected",
          version: "5.0.0.1450",
          branch: "develop",
          otherApplication: null,
          address: "http://whisparr:6969",
          missingSetting: null,
        },
      },
    }),
  );

  const line = [...host.querySelectorAll("span")].find((span) =>
    span.textContent.startsWith("Connected to"),
  );
  expect(line?.textContent).toBe("Connected to Whisparr 5.0.0.1450");
});

test("a pressed control reads as busy and cannot be pressed again", () => {
  const { container: host } = render(
    section({ test: { phase: "running", address: "http://whisparr:6969" } }),
  );

  const busy = host.querySelector('[aria-busy="true"]');
  expect(
    busy,
    "nothing on the page was announced busy while the test was in flight",
  ).not.toBeNull();

  const pressed = busy?.querySelector("button");
  expect(pressed?.textContent).toContain(CONNECT_TESTING);
  expect(pressed?.disabled, "the control could be pressed a second time while in flight").toBe(
    true,
  );
});

test("the key pill reports that a key is set without disclosing any of it", () => {
  const { container: set } = render(section({ stored: STORED }));

  const pill = [...set.querySelectorAll("span")].filter(
    (span) =>
      span.textContent === KEY_IS_SET &&
      // The innermost span carrying the wording: the pill holds a glyph, and the span positioning
      // it reports the same text.
      span.querySelector("span") === null,
  );
  expect(pill, "the key field reported nothing about the stored key").toHaveLength(1);

  // A mark beside the word, as every other status pill the product draws carries one.
  expect(pill[0]?.querySelector("svg"), "the pill says it with a tint and a word alone").not.toBe(
    null,
  );

  // The response carries no key; SettingsProjectionTests asserts that. So a leak here could only
  // come from the field's own draft.
  const typed = "e2ewriteonly7c41b9a6d2f80e35a1c4";
  const { container: withDraft } = render(section({ draft: { ...NO_DRAFT, apiKey: typed } }));

  expect(within(withDraft).getByLabelText<HTMLInputElement>(CONNECT_API_KEY).type).toBe("password");
  expect(withDraft.textContent).not.toContain(typed);
  expect(withDraft.textContent).not.toContain(typed.slice(0, 4));
});

test("a press over the key pill reaches the field under it", () => {
  const { container: host } = render(section({}));

  const pill = [...host.querySelectorAll("span")].find((span) => span.textContent === KEY_IS_SET);
  const positioned = pill?.closest(".absolute");
  expect(positioned, "the pill is not positioned over the field").not.toBeNull();
  expect(
    positioned?.classList.contains("pointer-events-none"),
    "the pill takes presses meant for the field",
  ).toBe(true);
});

test("the key field refuses the credential a browser saved for this origin", () => {
  const { container: host } = render(section({}));

  // `off` is ignored on a password field, so the sign-in password gets filled in here and reads as
  // a typed key. Only `new-password` suppresses it.
  expect(within(host).getByLabelText(CONNECT_API_KEY).getAttribute("autocomplete")).toBe(
    "new-password",
  );
});

test("what the next save will do to the key is stated apart from what is stored", () => {
  const { container: typed } = render(section({ draft: { ...NO_DRAFT, apiKey: "typed" } }));
  const { container: cleared } = render(section({ draft: { ...NO_DRAFT, keyCleared: true } }));

  // The stored state stays on the field whichever the draft holds; the intent is the extra line.
  expect(typed.textContent).toContain(KEY_IS_SET);
  expect(typed.textContent).toContain(NEW_KEY_WILL_BE_SAVED);

  expect(cleared.textContent).toContain(KEY_WILL_BE_REMOVED_ON_SAVE);
  expect(cleared.textContent).not.toContain(NEW_KEY_WILL_BE_SAVED);
});
