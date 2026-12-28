// @vitest-environment jsdom
import { test, expect } from "vitest";
import { createElement, useState } from "react";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { withQueryClient } from "@cove-extensions/ui-shared/testQueryClient";

import { DestinationRoutingSection } from "./DestinationRoutingSection";
import { someOptions } from "./testOptions";
import type { PathDestinationRule, RenamerOptions } from "./options";

const LIBRARY = { paths: ["/media"], loading: false, failed: false };
const RULE: PathDestinationRule = {
  pattern: "/data/incoming",
  dest: { root: "/media", template: "Sorted" },
  isRegex: false,
};

function renderSection(over: Partial<RenamerOptions>) {
  let current: RenamerOptions = { ...someOptions(), ...over };
  function Host() {
    const [options, setOptions] = useState(current);
    current = options;
    return createElement(DestinationRoutingSection, {
      options,
      set: (key, value) => setOptions((o) => ({ ...o, [key]: value })),
      library: LIBRARY,
    });
  }
  render(withQueryClient(createElement(Host)));
  return { user: userEvent.setup(), options: () => current };
}

const pathSwitch = () => screen.getByRole("switch", { name: "Enable Source-path destinations" });
const isOn = () => pathSwitch().getAttribute("aria-checked") === "true";

test("turning a set of rules off is stored, and keeps the rules", async () => {
  const { user, options } = renderSection({ pathDestinations: [RULE] });
  expect(isOn(), "saved rules show as on").toBe(true);

  await user.click(pathSwitch());

  expect(isOn()).toBe(false);
  expect(options()).toMatchObject({ routeByPath: false, pathDestinations: [RULE] });

  await user.click(pathSwitch());
  expect(options().routeByPath).toBe(true);
  expect(screen.getByDisplayValue("/data/incoming")).toBeTruthy();
});

test("a set without rules starts off, and a set turned off starts off although it has rules", () => {
  renderSection({ routeByPath: false, pathDestinations: [RULE] });

  for (const toggle of screen.getAllByRole("switch", { name: /^Enable / })) {
    expect(toggle.getAttribute("aria-checked"), toggle.getAttribute("aria-label") ?? "").toBe(
      "false",
    );
  }
});

test("removing the last rule leaves its switch on", async () => {
  const { user, options } = renderSection({ pathDestinations: [RULE] });

  await user.click(screen.getByRole("button", { name: /^Remove/ }));

  expect(options().pathDestinations).toEqual([]);
  expect(isOn()).toBe(true);
});

test("a backslash in a folder template gets a warning", () => {
  const template = String.raw`$studio\$year`;
  renderSection({ unorganizedDestination: { root: "", template } });

  expect(screen.getByText(/Use \/ between folders/)).toBeTruthy();
});
