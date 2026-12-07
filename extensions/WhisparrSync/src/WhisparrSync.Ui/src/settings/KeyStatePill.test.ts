// @vitest-environment jsdom
import { afterEach, expect, test } from "vitest";
import { createElement } from "react";

import { cleanup, render } from "@testing-library/react";
import { KEY_IS_SET, KEY_NOT_STORED } from "../common/ui/copy";
import {
  KEY_PILL_OFFSET_PX,
  KEY_PILL_WIDTH_PX,
  KeyStateField,
  KEY_FIELD_PADDING_RIGHT_PX,
} from "./KeyStatePill";

function field(storedKeyIsSet: boolean | null, value = "") {
  return createElement(KeyStateField, {
    id: "key",
    value,
    storedKeyIsSet,
    onChange: () => undefined,
  });
}

afterEach(cleanup);

test("a stored key is reported on the field itself, and no part of a key is drawn", () => {
  const typed = "e2ewriteonly7c41b9a6d2f80e35a1c4";
  const { container: host } = render(field(true, typed));

  const input = host.querySelector("input");
  expect(input?.type).toBe("password");

  // The innermost span carrying the wording: the pill holds a glyph, and the span positioning it
  // reports the same text.
  const pill = [...host.querySelectorAll("span")].filter(
    (span) => span.textContent === KEY_IS_SET && span.querySelector("span") === null,
  );
  expect(pill, "the field reported nothing about the stored key").toHaveLength(1);

  // A mark beside the word, as every other status pill the product draws carries one.
  expect(pill[0]?.querySelector("svg"), "the pill says it with a tint and a word alone").not.toBe(
    null,
  );

  expect(host.textContent).not.toContain(typed);
  expect(host.textContent).not.toContain(typed.slice(0, 4));
});

test("no stored key is its own state, not the absence of the pill", () => {
  const { container: host } = render(field(false));

  expect(host.textContent).toContain(KEY_NOT_STORED);
});

test("stored values that have not arrived claim nothing about the key", () => {
  const { container: host } = render(field(null));

  expect(host.textContent).toBe("");
});

test("the field's right padding clears the pill it carries", () => {
  const { container: host } = render(field(true));

  const input = host.querySelector("input");
  expect(input?.style.paddingRight).toBe(`${KEY_FIELD_PADDING_RIGHT_PX}px`);
  expect(KEY_FIELD_PADDING_RIGHT_PX).toBeGreaterThanOrEqual(KEY_PILL_WIDTH_PX + KEY_PILL_OFFSET_PX);
});

test("a press over the pill reaches the field under it", () => {
  const { container: host } = render(field(true));

  const pill = [...host.querySelectorAll("span")].find((span) => span.textContent === KEY_IS_SET);
  const positioned = pill?.closest(".absolute");
  expect(positioned, "the pill is not positioned over the field").not.toBeNull();
  expect(
    positioned?.classList.contains("pointer-events-none"),
    "the pill takes presses meant for the field",
  ).toBe(true);
});

test("the field refuses the credential a browser saved for this origin", () => {
  const { container: host } = render(field(true));
  const input = host.querySelector("input");

  // `off` is ignored on a password field, so the sign-in password gets filled in here and reads as
  // a typed key. Only `new-password` suppresses it.
  expect(input?.getAttribute("autocomplete")).toBe("new-password");
});
