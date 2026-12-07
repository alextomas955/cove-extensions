// @vitest-environment jsdom
import { afterEach, expect, test, vi } from "vitest";
import { createElement, type ReactNode } from "react";
import { cleanup, render as renderNode, within } from "@testing-library/react";

import type { UpgradeBehavior } from "../wire";
import {
  UPGRADE_DROPS_THE_SUPERSEDED_FILE,
  UPGRADE_FIELD,
  UPGRADE_KEEPS_BOTH_FILES,
} from "../common/ui/copy";

vi.mock("@cove-extensions/ui-shared", async () => {
  const { createElement: h } = await import("react");
  return {
    Field: (props: {
      label: string;
      labelStyle?: string;
      children: (controlId: string) => ReactNode;
    }) =>
      h(
        "label",
        { htmlFor: "control", "data-label-style": props.labelStyle },
        props.label,
        props.children("control"),
      ),
    Select: (props: {
      value: string;
      disabled?: boolean;
      id?: string;
      options: readonly { value: string; label: string }[];
    }) =>
      h(
        "select",
        { id: props.id, value: props.value, disabled: props.disabled, onChange: () => undefined },
        props.options.map((option) =>
          h("option", { key: option.value, value: option.value }, option.label),
        ),
      ),
    SectionCard: (props: { title?: string; description?: string; children: ReactNode }) =>
      h("section", null, props.title, props.description, props.children),
    StatusText: (props: { children: ReactNode }) => h("span", null, props.children),
  };
});

const { ImportBehaviorSection } = await import("./ImportBehaviorSection");

function section(overrides: { behavior?: UpgradeBehavior | null; sharedReason?: string | null }) {
  return createElement(ImportBehaviorSection, {
    behavior: overrides.behavior === undefined ? "add" : overrides.behavior,
    sharedReason: overrides.sharedReason ?? null,
    onChange: () => undefined,
  });
}

afterEach(cleanup);

test("both choices are offered, whichever one is stored", () => {
  const { container: host } = renderNode(section({ behavior: "add" }));

  const offered = within(host)
    .getAllByRole<HTMLOptionElement>("option")
    .map((option) => option.value);
  expect(offered).toEqual(["add", "replace"]);
});

// The stub renders the label style rather than the class, because the section's claim is which
// style it asks the shared field for. What that style draws is pinned where the field is drawn.
test("the field takes the page's mono micro-label", () => {
  const { container: host } = renderNode(section({ behavior: "add" }));

  expect(host.querySelector("label")?.getAttribute("data-label-style")).toBe("mono");
});

test("the consequence shown is the chosen one's, and the two do not read the same", () => {
  const { container: keeping } = renderNode(section({ behavior: "add" }));
  const { container: replacing } = renderNode(section({ behavior: "replace" }));

  expect(keeping.textContent).toContain(UPGRADE_KEEPS_BOTH_FILES);
  expect(keeping.textContent).not.toContain(UPGRADE_DROPS_THE_SUPERSEDED_FILE);
  expect(replacing.textContent).toContain(UPGRADE_DROPS_THE_SUPERSEDED_FILE);
  expect(replacing.textContent).not.toContain(UPGRADE_KEEPS_BOTH_FILES);
});

test("the control cannot be used before the stored value has arrived", () => {
  const { container: unread } = renderNode(section({ behavior: null }));
  const { container: read } = renderNode(section({ behavior: "add" }));

  expect(within(unread).getByRole<HTMLSelectElement>("combobox").disabled).toBe(true);
  // The control: without this, the check above would pass for a select that is never enabled.
  expect(within(read).getByRole<HTMLSelectElement>("combobox").disabled).toBe(false);
});

test("the shared reason takes the control out, and the control says so once", () => {
  const reason = "Cove could not read the stored connection.";
  const { container: host } = renderNode(section({ sharedReason: reason }));

  expect(within(host).getByRole<HTMLSelectElement>("combobox").disabled).toBe(true);
  const named = host.querySelector("label")?.textContent ?? "";
  expect(named.startsWith(UPGRADE_FIELD), "the control does not open with its own name").toBe(true);
  expect(named.endsWith(reason), "the control does not close with its reason").toBe(true);
  expect(host.textContent.split(reason).length - 1, "the reason is stated more than once").toBe(1);
});
