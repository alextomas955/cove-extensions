// @vitest-environment jsdom
// Absence is asserted as no element rather than as an empty one, because an empty notice still
// reads as a constraint in force.
import { afterEach, expect, test, vi } from "vitest";
import type { ReactNode } from "react";
import { cleanup, render, screen } from "@testing-library/react";

import { WAITING_FOR_WHISPARR } from "./copy";

afterEach(cleanup);

// The shared primitives stand in because their `react` import resolves only inside a consuming
// bundle.
vi.mock("@cove-extensions/ui-shared", () => ({
  Button: (props: { children?: ReactNode; disabled?: boolean; onClick?: () => void }) => (
    <button type="button" disabled={props.disabled} onClick={props.onClick}>
      {props.children}
    </button>
  ),
  StatusText: (props: { children?: ReactNode }) => <span>{props.children}</span>,
}));

const { RefusalNotice } = await import("./RefusalNotice");
const { DisabledControl } = await import("./DisabledControl");

const REASON = WAITING_FOR_WHISPARR;

function screenWith(count: number) {
  const names = Array.from({ length: count }, (_, i) => `Control ${String(i + 1)}`);
  render(
    <div>
      <RefusalNotice reason={REASON} affectedControls={count} />
      {names.map((name) => (
        <DisabledControl
          key={name}
          name={name}
          reason={REASON}
          disabled
          onClick={() => undefined}
        />
      ))}
    </div>,
  );
}

test.each([4, 2])("%i controls sharing one reason produce exactly one notice", (controls) => {
  screenWith(controls);

  expect(screen.getAllByRole("button")).toHaveLength(controls);
  expect(screen.getByRole("note").textContent).toContain(REASON);
});

test("a screen with no affected control has no notice element", () => {
  screenWith(0);

  expect(screen.queryAllByRole("button")).toHaveLength(0);
  expect(screen.queryAllByRole("note")).toHaveLength(0);
});
