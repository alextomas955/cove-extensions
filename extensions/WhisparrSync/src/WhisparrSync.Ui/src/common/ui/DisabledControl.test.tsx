// @vitest-environment jsdom
// A button with no aria-label takes its accessible name from its contents in document order: the
// name first, then the off-screen reason.
import { afterEach, expect, test } from "vitest";
import { cleanup, render, screen } from "@testing-library/react";

import { visibleText } from "../lib/visibleText";
import { WAITING_FOR_WHISPARR } from "./copy";
import { DisabledControl } from "./DisabledControl";

afterEach(cleanup);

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

test("a name suffix is announced after the name and before the reason, and not drawn on screen", () => {
  render(
    <DisabledControl
      name={NAME}
      nameSuffix="/data/scenes"
      reason={REASON}
      onClick={() => undefined}
    />,
  );

  const button = screen.getByRole("button", { name: `${NAME} /data/scenes ${REASON}` });
  expect(visibleText(button)).toBe(NAME);
});
