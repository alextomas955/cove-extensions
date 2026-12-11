// @vitest-environment jsdom
import { afterEach, expect, test } from "vitest";
import { createElement } from "react";
import { cleanup, render as renderNode, within } from "@testing-library/react";

import type { UpgradeBehavior } from "../wire";
import {
  UPGRADE_DROPS_THE_SUPERSEDED_FILE,
  UPGRADE_FIELD,
  UPGRADE_KEEPS_BOTH_FILES,
} from "./settingsCopy";
import { ImportBehaviorSection } from "./ImportBehaviorSection";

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

test("the field takes the page's mono micro-label", () => {
  const { container: host } = renderNode(section({ behavior: "add" }));

  expect(host.querySelector("label")?.classList.contains("font-mono")).toBe(true);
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

  const control = within(host).getByRole<HTMLSelectElement>("combobox", {
    name: UPGRADE_FIELD,
    description: reason,
  });
  expect(control.disabled).toBe(true);
  expect(host.textContent.split(reason).length - 1, "the reason is stated more than once").toBe(1);
});
