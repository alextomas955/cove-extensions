// @vitest-environment jsdom
import { afterEach, expect, test, vi } from "vitest";
import { cleanup, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { WAITING_FOR_WHISPARR } from "./copy";
import { DisabledControl } from "./DisabledControl";

afterEach(cleanup);

const NAME = "Monitor";
const REASON = WAITING_FOR_WHISPARR;

test("an available control announces only its own name and has no title", () => {
  const { container } = render(
    <DisabledControl name={NAME} reason={null} onClick={() => undefined} />,
  );

  const button = screen.getByRole("button", { name: NAME });
  expect(button.getAttribute("aria-disabled")).toBeNull();
  expect(container.querySelector("[title]")).toBeNull();
});

test("an unavailable control is named and titled with its name then its reason, and draws only the name", () => {
  render(<DisabledControl name={NAME} reason={REASON} onClick={() => undefined} />);

  const button = screen.getByRole("button", { name: `${NAME}. ${REASON}` });
  expect(button.getAttribute("aria-disabled")).toBe("true");
  expect(button.getAttribute("title")).toBe(`${NAME}. ${REASON}`);
  expect(button.textContent).toBe(NAME);
});

test("a name that ends in an ellipsis takes no full stop before the reason", () => {
  render(<DisabledControl name="Adding…" reason={REASON} onClick={() => undefined} />);

  const button = screen.getByRole("button", { name: `Adding… ${REASON}` });
  expect(button.getAttribute("title")).toBe(`Adding… ${REASON}`);
});

test("an unavailable control keeps focus and ignores the press", async () => {
  const user = userEvent.setup();
  const onClick = vi.fn();
  render(<DisabledControl name={NAME} reason={REASON} onClick={onClick} />);

  await user.tab();
  expect(document.activeElement).toBe(screen.getByRole("button"));
  await user.keyboard("{Enter}");
  await user.click(screen.getByRole("button"));

  expect(onClick).not.toHaveBeenCalled();
});

test("an available control hands itself to the press", async () => {
  const user = userEvent.setup();
  const onClick = vi.fn();
  render(<DisabledControl name={NAME} reason={null} onClick={onClick} />);
  const button = screen.getByRole("button");

  await user.click(button);

  expect(onClick.mock.calls).toEqual([[button]]);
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

  const button = screen.getByRole("button", { name: `${NAME} /data/scenes. ${REASON}` });
  expect(button.textContent).toBe(NAME);
});

test("a control drawn as its glyph alone states its whole name as its title", () => {
  render(
    <DisabledControl
      name={NAME}
      nameSuffix="a scene"
      glyph={() => <svg />}
      glyphOnly
      reason={null}
      onClick={() => undefined}
    />,
  );

  const button = screen.getByRole("button", { name: `${NAME} a scene` });
  expect(button.getAttribute("title")).toBe(`${NAME} a scene`);
  expect(button.textContent).toBe("");
});

test("a shown reason is drawn beside the control and announced only through its name", () => {
  const { container } = render(
    <DisabledControl name={NAME} reason={REASON} showReason onClick={() => undefined} />,
  );

  expect(container.textContent).toContain(REASON);
  expect(screen.getByText(REASON).closest("[aria-hidden='true']")).not.toBeNull();
});

test("a shown reason gives way to the spinner while the control is busy", () => {
  const { container } = render(
    <DisabledControl name={NAME} reason={REASON} showReason busy onClick={() => undefined} />,
  );

  expect(screen.queryByText(REASON)).toBeNull();
  expect(container.querySelector("button svg")).not.toBeNull();
});
