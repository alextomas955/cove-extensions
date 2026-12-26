// @vitest-environment jsdom
import { afterEach, expect, test } from "vitest";
import { cleanup, render, screen } from "@testing-library/react";

import { FieldGroup, TextInput, Toggle } from "./fields";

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
