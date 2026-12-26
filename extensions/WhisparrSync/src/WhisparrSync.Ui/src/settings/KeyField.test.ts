// @vitest-environment jsdom
import { afterEach, expect, test } from "vitest";
import { cleanup, render, within } from "@testing-library/react";

import { CONNECT_API_KEY, KEY_IS_SET } from "./settingsCopy";
import { section, NO_DRAFT, STORED } from "./testConnectionControls";

afterEach(cleanup);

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
