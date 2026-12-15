// @vitest-environment jsdom
// Absence is asserted as no element rather than as an empty one, because an empty notice still
// reads as a constraint in force.
import { afterEach, beforeEach, expect, test, vi } from "vitest";
import { cleanup, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { setupIncompleteReason, WAITING_FOR_WHISPARR } from "./copy";
import { DisabledControl } from "./DisabledControl";
import { RefusalNotice } from "./RefusalNotice";

const navigateToUrl = vi.hoisted(() => vi.fn((_url: string) => true));
vi.mock("@cove/runtime/components", () => ({ navigateToUrl }));

beforeEach(() => {
  navigateToUrl.mockClear();
});
afterEach(cleanup);

const REASON = WAITING_FOR_WHISPARR;

function screenWith(count: number) {
  const names = Array.from({ length: count }, (_, i) => `Control ${String(i + 1)}`);
  render(
    <div>
      <RefusalNotice reason={REASON} affectedControls={count} />
      {names.map((name) => (
        <DisabledControl key={name} name={name} reason={REASON} onClick={() => undefined} />
      ))}
    </div>,
  );
}

test.each([4, 2])("%i controls sharing one reason produce exactly one notice", (controls) => {
  screenWith(controls);

  expect(screen.getAllByRole("button")).toHaveLength(controls);
  expect(screen.getByRole("note").textContent).toContain(REASON);
  expect(screen.queryByRole("link")).toBeNull();
});

test("a screen with no affected control has no notice element", () => {
  screenWith(0);

  expect(screen.queryAllByRole("button")).toHaveLength(0);
  expect(screen.queryAllByRole("note")).toHaveLength(0);
});

test("draws the settings path inside the sentence as a link to the settings page", async () => {
  const user = userEvent.setup();
  render(<RefusalNotice reason={setupIncompleteReason("connection")} affectedControls={1} />);

  const link = screen.getByRole("link", { name: "Settings → Extensions → Whisparr Sync" });
  expect(link.getAttribute("href")).toBe("/settings/whisparr-sync");
  expect(screen.getByRole("note").textContent).toBe(
    "Whisparr Sync is not set up. This check failed: Whisparr connection. Settings → Extensions → Whisparr Sync says what to change.",
  );

  await user.click(link);

  expect(navigateToUrl.mock.calls).toEqual([["/settings/whisparr-sync"]]);
});

test("a modified press on the settings link leaves it to the browser", async () => {
  const user = userEvent.setup();
  render(<RefusalNotice reason={setupIncompleteReason("connection")} affectedControls={1} />);

  await user.keyboard("{Control>}");
  await user.click(screen.getByRole("link", { name: "Settings → Extensions → Whisparr Sync" }));
  await user.keyboard("{/Control}");

  expect(navigateToUrl).not.toHaveBeenCalled();
});
