// @vitest-environment jsdom
import { afterEach, expect, test } from "vitest";
import { cleanup, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { useState } from "react";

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
  ["a number field shows the value it holds", 7, "7"],
  ["a number field shows nothing for a zero, so the placeholder reads", 0, ""],
  ["a number field shows nothing for a value that is not a number", Number.NaN, ""],
] as const)("%s", (_name, value, shown) => {
  render(<NumberInput value={value} onChange={() => undefined} />);

  expect(screen.getByRole<HTMLInputElement>("spinbutton").value).toBe(shown);
});

test("a number typed into a cleared field has no zero in front of it", async () => {
  const user = userEvent.setup();
  const reported: number[] = [];
  function Held() {
    const [value, setValue] = useState(255);
    return (
      <NumberInput
        value={value}
        min={1}
        onChange={(next) => {
          reported.push(next);
          setValue(next);
        }}
      />
    );
  }
  render(<Held />);
  const field = screen.getByRole<HTMLInputElement>("spinbutton");

  await user.clear(field);
  expect(field.value).toBe("");
  await user.type(field, "200");

  expect(field.value).toBe("200");
  expect(reported.at(-1)).toBe(200);
});
