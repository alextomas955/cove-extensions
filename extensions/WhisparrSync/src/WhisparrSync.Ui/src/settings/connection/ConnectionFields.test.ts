// @vitest-environment jsdom
import { expect, test } from "vitest";
import { render, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import {
  CONNECT_ADDRESS,
  CONNECT_API_KEY,
  CONNECT_WEB_ADDRESS_HELPER,
  KEY_IS_SET,
  KEY_WILL_BE_REMOVED_ON_SAVE,
} from "./connectionCopy";
import { CONNECT_WEB_ADDRESS } from "../settingsCopy";
import { CONNECTED } from "../../common/lib/testAnswers";
import { NO_DRAFT, section, SENT, STORED } from "./testConnectionControls";

test.each([
  [CONNECT_ADDRESS, "The address Cove uses to reach Whisparr."],
  [CONNECT_WEB_ADDRESS, CONNECT_WEB_ADDRESS_HELPER],
])("the field named %s is described by its helper text", (name, description) => {
  const { container: host } = render(section({}));

  const field = within(host).getByRole("textbox", { name });
  expect(
    within(host).queryByRole("textbox", { description: (text) => text.startsWith(description) }),
  ).toBe(field);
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

test("a container name with no web address says what to enter, until something is entered", () => {
  const warning =
    "Your browser probably cannot open http://whisparr:6969. Enter an address it can open, such as http://localhost:6969.";
  const { container: host, rerender } = render(section({}));
  const field = () => within(host).getByRole("textbox", { name: CONNECT_WEB_ADDRESS });

  expect(within(host).getByRole("note").textContent).toBe(warning);
  expect(
    within(host).queryByRole("textbox", { description: (text) => text.endsWith(warning) }),
  ).toBe(field());

  rerender(section({ draft: { ...NO_DRAFT, webAddress: "h" } }));
  expect(within(host).queryByRole("note")).toBeNull();
  expect(field()).toBeDefined();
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
    answer: "Cove could not reach Whisparr at http://whisparr:6969.",
  },
  {
    kind: "notConfigured" as const,
    blamed: CONNECT_ADDRESS,
    other: CONNECT_API_KEY,
    answer: "Enter the full Whisparr address, with http:// or https://.",
  },
  {
    kind: "versionNotManaged" as const,
    blamed: CONNECT_ADDRESS,
    other: CONNECT_API_KEY,
    answer: "That address is Whisparr 2.2.0.231, but Whisparr Sync needs v5.",
  },
])(
  "a $kind test marks the field it blames and points it at the answer",
  ({ kind, blamed, other, answer }) => {
    const { container: host } = render(
      section({
        testPress: {
          kind: "answered",
          sent: SENT,
          answer: { ...CONNECTED, kind, version: "2.2.0.231" },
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
      testPress: {
        kind: "answered",
        sent: SENT,
        answer: { ...CONNECTED, kind: "keyRejected", version: null },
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

test("a key marked for removal leaves the field empty, described by what the save does to it", () => {
  const { container: host } = render(section({ draft: { ...NO_DRAFT, keyCleared: true } }));

  expect(host.textContent).not.toContain(KEY_IS_SET);
  expect(host.textContent).not.toContain("Leave blank to keep the stored key.");
  const key = within(host).getByLabelText(CONNECT_API_KEY);
  expect(document.getElementById(key.getAttribute("aria-describedby") ?? "")?.textContent).toBe(
    KEY_WILL_BE_REMOVED_ON_SAVE,
  );
  expect(within(host).getByRole("button", { name: "Keep stored key" })).toBeDefined();
});

test("a typed key leaves the stored one stated, and no removal", () => {
  const { container: host } = render(section({ draft: { ...NO_DRAFT, apiKey: "typed" } }));

  expect(host.textContent).toContain(KEY_IS_SET);
  expect(host.textContent).not.toContain(KEY_WILL_BE_REMOVED_ON_SAVE);
});
