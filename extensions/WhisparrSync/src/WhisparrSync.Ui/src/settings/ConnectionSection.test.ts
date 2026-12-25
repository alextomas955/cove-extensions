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
} from "./settingsCopy";
import type { WhisparrSyncConnectionSettingsView, WhisparrSyncSettingsView } from "../wire";
import { ConnectionControls } from "./ConnectionSection";
import type { TransientTest } from "./connectLogic";
import type { SettingsDraft } from "./settingsDraftLogic";

const STORED: WhisparrSyncConnectionSettingsView = {
  address: "http://whisparr:6969",
  keyIsSet: true,
  recordedVersion: null,
  lastReachableAtUtc: null,
};

function settingsWith(connection: WhisparrSyncConnectionSettingsView): WhisparrSyncSettingsView {
  return {
    upgradeBehavior: "add",
    webAddress: "",
    linkAfterScan: false,
    performersInWhisparr: "inScenesYouOwn",
    connection,
  };
}

const NO_DRAFT: SettingsDraft = {
  address: "http://whisparr:6969",
  apiKey: "",
  keyCleared: false,
  webAddress: "",
  upgradeBehavior: "add",
  linkAfterScan: false,
  performersInWhisparr: "inScenesYouOwn",
};

function section(overrides: {
  stored?: WhisparrSyncConnectionSettingsView;
  draft?: SettingsDraft;
  test?: TransientTest;
  onWebAddressChange?: (next: string) => void;
}) {
  return createElement(ConnectionControls, {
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
  [CONNECT_ADDRESS, "The address Cove uses to reach Whisparr."],
  [CONNECT_WEB_ADDRESS, CONNECT_WEB_ADDRESS_HELPER],
])("the field named %s is described by its helper text", (name, description) => {
  const { container: host } = render(section({}));

  const field = within(host).getByRole("textbox", { name });
  expect(within(host).queryByRole("textbox", { description })).toBe(field);
});

test("leaving the address field with a container name in it opens the web address field", async () => {
  const user = userEvent.setup();
  const stored = { ...STORED, address: "" };
  const typed = (address: string) => section({ stored, draft: { ...NO_DRAFT, address } });
  const { container: host, rerender } = render(typed("http://192.168.1.10:6969"));
  const field = () => within(host).queryByRole("textbox", { name: CONNECT_WEB_ADDRESS });
  expect(field()).toBeNull();

  await user.click(within(host).getByRole("textbox", { name: CONNECT_ADDRESS }));
  rerender(typed("http://whisparr:6969"));
  expect(field()).toBeNull();
  await user.tab();

  expect(field()).not.toBeNull();
});

test("a web address with no scheme is marked and described by what it needs", () => {
  const { container: host } = render(
    section({ draft: { ...NO_DRAFT, webAddress: "whisparr.lan" } }),
  );

  const field = within(host).getByRole("textbox", { name: CONNECT_WEB_ADDRESS });
  expect(field.getAttribute("aria-invalid")).toBe("true");
  expect(
    within(host).queryByRole("textbox", {
      description: (text) =>
        text.endsWith("Enter the full Whisparr web address, with http:// or https://."),
    }),
  ).toBe(field);
});

test("a connected test names the version Whisparr reported, and nothing else", () => {
  const { container: host } = render(
    section({
      test: {
        phase: "answered",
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
  expect(line?.textContent).toBe("Connected to Whisparr 5.0.0.1450.");
});

test.each([
  {
    kind: "keyRejected" as const,
    blamed: CONNECT_API_KEY,
    other: CONNECT_ADDRESS,
    answer: "Whisparr refused the API key.",
  },
  {
    kind: "unreachable" as const,
    blamed: CONNECT_ADDRESS,
    other: CONNECT_API_KEY,
    answer: "Whisparr did not answer at http://whisparr:6969.",
  },
])(
  "a $kind test marks the field it blames and points it at the answer",
  ({ kind, blamed, other, answer }) => {
    const { container: host } = render(
      section({
        test: {
          phase: "answered",
          result: {
            kind,
            version: null,
            branch: null,
            otherApplication: null,
            address: "http://whisparr:6969",
            missingSetting: null,
          },
        },
      }),
    );

    const field = within(host).getByLabelText(blamed);
    expect(field.getAttribute("aria-invalid")).toBe("true");
    const described = (field.getAttribute("aria-describedby") ?? "")
      .split(" ")
      .map((id) => document.getElementById(id)?.textContent ?? "");
    expect(described.filter((text) => text.startsWith(answer))).toHaveLength(1);
    expect(within(host).getByLabelText(other).getAttribute("aria-invalid")).not.toBe("true");
  },
);

test("after a refused key the key field says where the key is, and draws no stored-key pill", () => {
  const { container: host } = render(
    section({
      test: {
        phase: "answered",
        result: {
          kind: "keyRejected",
          version: null,
          branch: null,
          otherApplication: null,
          address: "http://whisparr:6969",
          missingSetting: null,
        },
      },
    }),
  );

  const field = within(host).getByLabelText(CONNECT_API_KEY);
  const described = (field.getAttribute("aria-describedby") ?? "")
    .split(" ")
    .map((id) => document.getElementById(id)?.textContent ?? "");
  expect(described).toEqual([
    "Enter the API key from Whisparr's Settings → General.",
    "Whisparr refused the API key.",
  ]);
  expect([...host.querySelectorAll("span")].some((span) => span.textContent === KEY_IS_SET)).toBe(
    false,
  );
});

test("an edited address asks for the key again, and draws no stored-key pill", () => {
  const { container: host } = render(
    section({ draft: { ...NO_DRAFT, address: "http://192.168.1.20:6969" } }),
  );

  expect(host.textContent).toContain("A new address needs the API key again.");
  expect(host.textContent).not.toContain(KEY_IS_SET);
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
  expect(
    pressed?.getAttribute("aria-disabled"),
    "the control could be pressed a second time while in flight",
  ).toBe("true");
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

test("only a key the next save removes is stated apart from what is stored", () => {
  const { container: typed } = render(section({ draft: { ...NO_DRAFT, apiKey: "typed" } }));
  const { container: cleared } = render(section({ draft: { ...NO_DRAFT, keyCleared: true } }));

  // The stored state stays on the field whichever the draft holds; the removal is the extra line.
  expect(typed.textContent).toContain(KEY_IS_SET);
  expect(typed.textContent).not.toContain(KEY_WILL_BE_REMOVED_ON_SAVE);

  expect(cleared.textContent).toContain(KEY_IS_SET);
  expect(cleared.textContent).toContain(KEY_WILL_BE_REMOVED_ON_SAVE);
});
