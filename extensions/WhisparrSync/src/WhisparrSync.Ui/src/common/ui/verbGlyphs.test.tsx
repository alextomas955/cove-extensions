// @vitest-environment jsdom
// The table is the one place a verb picks up a shape. Each surface that offers a verb asserts it
// draws the table's mark in its own suite, because a slice may not reach into a sibling slice.
import { afterEach, expect, test } from "vitest";
import { cleanup, render } from "@testing-library/react";

import { VERB_GLYPH, type WhisparrVerb } from "./verbGlyphs";

afterEach(cleanup);

const VERBS = Object.keys(VERB_GLYPH) as WhisparrVerb[];

// The glyph is hidden from the accessibility tree, so its `lucide-<name>` class is read directly.
function markIn(element: Element | null): string {
  const classes = element?.querySelector("svg")?.getAttribute("class") ?? "";
  return classes.split(" ").find((one) => one.startsWith("lucide-")) ?? "no mark";
}

// Two verbs on one surface drawn alike leaves the label as the only thing telling them apart. The
// pairs that do share a mark are the same gesture at a different scope, and never meet on a surface.
test("every verb has a mark to draw and the verbs a surface offers are told apart by them", () => {
  const { container } = render(
    <div>
      {VERBS.map((verb) => {
        const Glyph = VERB_GLYPH[verb];
        return (
          <span key={verb} data-verb={verb}>
            <Glyph />
          </span>
        );
      })}
    </div>,
  );

  for (const verb of VERBS) {
    expect(markIn(container.querySelector(`[data-verb="${verb}"]`)), verb).not.toBe("no mark");
  }

  const marks = VERBS.map((verb) => markIn(container.querySelector(`[data-verb="${verb}"]`)));
  const shared = marks.filter((mark, index) => marks.indexOf(mark) !== index);

  expect(shared, `two verbs share ${shared.join(", ")}`).toEqual([]);
});

// The Monitored state draws its bookmark filled, so the verb that makes an entity Monitored does
// too, and the outline Unmonitor mark is told apart from it at row size.
test("Monitor draws a filled mark and Unmonitor an outline one", () => {
  const Monitor = VERB_GLYPH.monitor;
  const Unmonitor = VERB_GLYPH.unmonitor;
  const { container } = render(
    <div>
      <span data-verb="monitor">
        <Monitor />
      </span>
      <span data-verb="unmonitor">
        <Unmonitor />
      </span>
    </div>,
  );

  const fillOf = (verb: string) =>
    container.querySelector(`[data-verb="${verb}"] svg`)?.getAttribute("fill");
  expect(fillOf("monitor")).toBe("currentColor");
  expect(fillOf("unmonitor")).toBe("none");
});
