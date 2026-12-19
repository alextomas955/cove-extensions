// @vitest-environment jsdom
// The real `Toggle` renders here, not a stand-in: whether a press does nothing rests on the
// attribute the primitive sets. A `<button>` is a labelable element, so the wrapping label's text
// in order is the switch's accessible name.
import { afterEach, expect, test } from "vitest";
import { cleanup, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { visibleText } from "../lib/visibleText";
import { WAITING_FOR_WHISPARR } from "./copy";
import { DisabledToggle } from "./DisabledToggle";

afterEach(cleanup);

const LABEL = "Monitor";
const REASON = WAITING_FOR_WHISPARR;
const HELPER = "Monitoring a scene downloads nothing by itself.";

function toggle(reason: string | null, calls: boolean[], helper?: string) {
  return render(
    <DisabledToggle
      label={LABEL}
      checked={false}
      reason={reason}
      helper={helper}
      onChange={(checked) => {
        calls.push(checked);
      }}
    />,
  );
}

function titles(container: HTMLElement): (string | null)[] {
  return [...container.querySelectorAll("[title]")].map((node) => node.getAttribute("title"));
}

test("a switch with a reason in force cannot be flipped and reports nothing", async () => {
  const user = userEvent.setup();
  const calls: boolean[] = [];
  toggle(REASON, calls);

  const control = screen.getByRole("switch");
  await user.click(control);

  expect(calls).toEqual([]);
  expect(control.getAttribute("aria-checked")).toBe("false");
});

test("the switch is named by its own label and then by the reason", () => {
  const { container } = toggle(REASON, []);

  expect(screen.getByRole("switch", { name: `${LABEL} ${REASON}` })).toBeDefined();
  const label = container.querySelector("label");
  expect(label === null ? null : visibleText(label)).toBe(LABEL);
  expect(titles(container)).toEqual([REASON]);
});

test("a switch with no reason flips and reports the new state once", async () => {
  const user = userEvent.setup();
  const calls: boolean[] = [];
  const { container } = toggle(null, calls);

  await user.click(screen.getByRole("switch", { name: LABEL }));

  expect(calls).toEqual([true]);
  expect(titles(container)).toEqual([]);
});

test("a reason in force is the only thing a pointer reads, even beside a helper", () => {
  const { container } = toggle(REASON, [], HELPER);

  // A pointer reads the nearest titled ancestor, so a second title anywhere under the reason
  // would win over it and the reader would never see why the switch is unavailable.
  expect(titles(container)).toEqual([REASON]);
  expect(screen.getByText(HELPER)).toBeDefined();
});

test("an available switch still explains itself on hover", () => {
  const { container } = toggle(null, [], HELPER);

  expect(titles(container)).toEqual([HELPER]);
});
