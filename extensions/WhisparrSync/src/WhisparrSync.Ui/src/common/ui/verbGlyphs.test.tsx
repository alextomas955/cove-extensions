// @vitest-environment jsdom
// The table is the one place a verb picks up a shape. Each surface that offers a verb asserts it
// draws the table's mark in its own suite, because a slice may not reach into a sibling slice.
import { afterEach, expect, test } from "vitest";
import { cleanup, render } from "@testing-library/react";

import { membersOf } from "../lib/totalTableLogic";
import { VERB_GLYPH } from "./verbGlyphs";

afterEach(cleanup);

const VERBS = membersOf(VERB_GLYPH);

// The glyph is hidden from the accessibility tree, so its `lucide-<name>` class is read directly.
function markIn(element: Element | null): string {
  const classes = element?.querySelector("svg")?.getAttribute("class") ?? "";
  return classes.split(" ").find((one) => one.startsWith("lucide-")) ?? "no mark";
}

// Two verbs on one surface drawn alike leaves the label as the only thing telling them apart.
test("no two verbs share a mark", () => {
  const { container } = render(
    <div>
      {VERBS.map((verb) => {
        const Glyph = VERB_GLYPH[verb];
        return (
          <span key={verb} data-verb={verb}>
            <Glyph className="h-4 w-4" />
          </span>
        );
      })}
    </div>,
  );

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
        <Monitor className="h-4 w-4" />
      </span>
      <span data-verb="unmonitor">
        <Unmonitor className="h-4 w-4" />
      </span>
    </div>,
  );

  const fillOf = (verb: string) =>
    container.querySelector(`[data-verb="${verb}"] svg`)?.getAttribute("fill");
  expect(fillOf("monitor")).toBe("currentColor");
  expect(fillOf("unmonitor")).toBe("none");
});
