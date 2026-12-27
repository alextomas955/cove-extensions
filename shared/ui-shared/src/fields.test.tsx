// @vitest-environment jsdom
import { afterEach, expect, test } from "vitest";
import { cleanup, render, screen } from "@testing-library/react";

import { FieldGroup, NumberInput, TextInput, Toggle } from "./fields";

afterEach(cleanup);

test("a switch's helper text is its accessible description", () => {
  render(
    <Toggle
      label="Rename on import"
      helper="Applies to files Cove imports from now on."
      checked={false}
      onChange={() => undefined}
    />,
  );

  const toggle = screen.getByRole("switch", { name: "Rename on import" });
  expect(
    screen.queryByRole("switch", { description: "Applies to files Cove imports from now on." }),
  ).toBe(toggle);
});

test("a field group's helper text is its accessible description", () => {
  render(
    <FieldGroup label="Ignore genders" helper="Removed before the max-count cap.">
      <button type="button">Female</button>
    </FieldGroup>,
  );

  const group = screen.getByRole("group", { name: "Ignore genders" });
  expect(screen.queryByRole("group", { description: "Removed before the max-count cap." })).toBe(
    group,
  );
});

test("an input marked invalid reports it to assistive technology", () => {
  render(<TextInput ariaLabel="Address" value="" onChange={() => undefined} invalid />);

  expect(screen.getByRole("textbox", { name: "Address" }).getAttribute("aria-invalid")).toBe(
    "true",
  );
});

test.each([
  ["a number field shows the value it holds", 7, undefined, "7"],
  ["a number field shows a zero it holds", 0, undefined, "0"],
  ["a zero that does not mean unset is shown", 0, false, "0"],
  ["a zero that means unset shows nothing, so the placeholder reads", 0, true, ""],
  ["a value whose zero would mean unset is still shown", 7, true, "7"],
  ["a field shows nothing for a value that is not a number", Number.NaN, undefined, ""],
  ["a field shows nothing for one that is not a number either way", Number.NaN, true, ""],
] as const)("%s", (_name, value, blankWhenZero, shown) => {
  render(<NumberInput value={value} blankWhenZero={blankWhenZero} onChange={() => undefined} />);

  expect(screen.getByRole<HTMLInputElement>("spinbutton").value).toBe(shown);
});
