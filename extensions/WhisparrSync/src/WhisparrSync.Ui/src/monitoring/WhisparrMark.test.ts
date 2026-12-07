// @vitest-environment jsdom
import { test, expect } from "vitest";
import { createElement, type ReactNode } from "react";
import { render as renderNode } from "../common/lib/testRender";

import { WhisparrMark } from "./WhisparrMark";

async function render(node: ReactNode) {
  const container = await renderNode(node);
  return {
    container,
    svg: container.querySelector("svg"),
  };
}

test("draws Whisparr's own mark", async () => {
  const rendered = await render(createElement(WhisparrMark, {}));

  expect(rendered.svg).not.toBeNull();
  expect(rendered.svg?.getAttribute("viewBox")).toBe("0 0 1200 1200");
  expect(rendered.container.querySelector("ellipse")?.getAttribute("fill")).toBe("#241c1f");
  expect(rendered.container.querySelector("path[transform]")?.getAttribute("transform")).toContain(
    "matrix(",
  );
});

test("the mark contributes no text, so the control keeps the only name it has", async () => {
  const rendered = await render(createElement(WhisparrMark, {}));

  expect(rendered.container.textContent).toBe("");
  expect(rendered.svg?.getAttribute("aria-hidden")).toBe("true");
  expect(rendered.svg?.getAttribute("focusable")).toBe("false");
});

test("the caller's class reaches the element, so the button decides the size", async () => {
  const rendered = await render(createElement(WhisparrMark, { className: "h-5 w-5" }));

  expect(rendered.svg?.getAttribute("class")).toBe("h-5 w-5");
});
