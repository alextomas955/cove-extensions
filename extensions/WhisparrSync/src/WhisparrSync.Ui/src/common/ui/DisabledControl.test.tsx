// @vitest-environment jsdom
// A button with no aria-label takes its accessible name from its contents in document order: the
// name first, then the off-screen reason.
import { afterEach, expect, test, vi } from "vitest";
import type { ReactNode } from "react";
import { cleanup, render, screen } from "@testing-library/react";

import { visibleText } from "../lib/visibleText";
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
}));

const { DisabledControl } = await import("./DisabledControl");

const NAME = "Monitor";
const REASON = WAITING_FOR_WHISPARR;

test("the reason is not drawn on screen beside every control", () => {
  render(<DisabledControl name={NAME} reason={REASON} onClick={() => undefined} />);

  const carrier = screen.getByText(REASON);
  expect(carrier.style.position).toBe("absolute");
  expect(carrier.style.width).toBe("1px");
});

test("an enabled control announces only its own name", () => {
  const { container } = render(
    <DisabledControl name={NAME} reason={null} onClick={() => undefined} />,
  );

  const button = screen.getByRole("button", { name: NAME });
  expect(button).toHaveProperty("disabled", false);
  expect(container.querySelector("[title]")).toBeNull();
});

test("a control with an empty reason still announces its own name", () => {
  render(<DisabledControl name={NAME} reason="" onClick={() => undefined} />);

  expect(screen.getByRole("button", { name: new RegExp(`^${NAME}`) })).toBeDefined();
});

test("the name is what is drawn on screen and the reason alone is what hovers", () => {
  render(<DisabledControl name={NAME} reason={REASON} onClick={() => undefined} />);

  const button = screen.getByRole("button", { name: `${NAME} ${REASON}` });
  expect(button).toHaveProperty("disabled", true);
  expect(visibleText(button)).toBe(NAME);
  expect(screen.getByTitle(REASON)).toBeDefined();
});
