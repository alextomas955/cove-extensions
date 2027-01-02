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

const pathSwitch = () => screen.getByRole("switch", { name: "Source-path destinations" });
const isOn = () => pathSwitch().getAttribute("aria-checked") === "true";

test("the cards stand in the order in which the server tries the rules", () => {
  renderSection({});

  expect(
    screen
      .getAllByRole("heading", { level: 3, name: / destinations?$/ })
      .map((heading) => heading.textContent),
  ).toEqual([
    "Unorganized destination",
    "Per-tag destinations",
    "Per-studio destinations",
    "Source-path destinations",
  ]);
});

test("a click on a card's title turns its switch", async () => {
  const { user } = renderSection({});

  await user.click(screen.getByText("Source-path destinations"));

  expect(isOn()).toBe(true);
});

test("the switch of the unorganized destination adds it and takes it away", async () => {
  const { user, options } = renderSection({});
  const toggle = screen.getByRole("switch", { name: "Unorganized destination" });

  await user.click(toggle);
  expect(options().unorganizedDestination).toEqual({ root: "", template: "" });
  expect(screen.getByRole("textbox", { name: "Folder template" })).toBeTruthy();

  await user.click(toggle);
  expect(options().unorganizedDestination).toBeNull();
  expect(screen.queryByRole("textbox", { name: "Folder template" })).toBeNull();
});

test("a rule's remove button names the rule's tag, and removes that rule", async () => {
  const dest = { root: "/media", template: "Sorted" };
  const { user, options } = renderSection({ tagDestinations: { "7": dest, "9": dest } });

  await user.click(screen.getByRole("button", { name: "Remove the rule for entity 9" }));

  expect(options().tagDestinations).toEqual({ "7": dest });
});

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

  for (const toggle of screen.getAllByRole("switch")) {
    expect(toggle.getAttribute("aria-checked")).toBe("false");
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
