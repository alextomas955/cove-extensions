// @vitest-environment jsdom
import { expect, onTestFinished, test, vi } from "vitest";
import type { ComponentProps } from "react";
import { fireEvent, render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { choicePanel } from "./testChoicePanel";
import { ChoiceOverlay, type ChoiceNotice, type ChoiceRow } from "./ChoiceOverlay";
import { CoveLinksContext } from "./PlaceSentence";

const navigateToUrl = vi.hoisted(() => vi.fn((_url: string) => true));
vi.mock("@cove/runtime/components", () => ({ navigateToUrl }));

const GLYPH: ChoiceRow["icon"] = ({ className }) => <svg className={className} data-glyph="row" />;

const ROWS: ChoiceRow[] = [
  { key: "first", label: "First", icon: GLYPH, detail: null },
  { key: "second", label: "Second", icon: GLYPH, detail: null },
];

function draw({
  rows = ROWS,
  notice = null,
  whisparrUrl,
  anchor,
  tryAgain,
  chosen = () => undefined,
}: {
  rows?: readonly ChoiceRow[];
  notice?: ChoiceNotice | null;
  whisparrUrl?: string;
  anchor?: HTMLElement;
  tryAgain?: ComponentProps<typeof ChoiceOverlay>["tryAgain"];
  chosen?: (row: ChoiceRow | null) => void;
}) {
  render(
    <CoveLinksContext value={true}>
      <ChoiceOverlay<ChoiceRow>
        name="Whisparr, 2 selected"
        rows={rows}
        whisparrUrl={whisparrUrl}
        notice={notice}
        tryAgain={tryAgain}
        onChoose={chosen}
        anchor={anchor}
      />
    </CoveLinksContext>,
  );
}

function controlAt(rect: DOMRect): HTMLElement {
  const control = document.createElement("button");
  control.getBoundingClientRect = () => rect;
  return control;
}

function items(): HTMLElement[] {
  return screen.getAllByRole("menuitem");
}

test("draws a glyph and a name per row, and no way out beside the rows", () => {
  draw({});

  expect(items().map((item) => item.textContent)).toEqual(["First", "Second"]);
  expect(
    items().every((item) => item.querySelectorAll("svg").length === 1),
    "every row carries exactly one glyph",
  ).toBe(true);
});

test("announces the name it is given and heads the panel with the product's name only", () => {
  draw({});

  const menu = screen.getByRole("menu", { name: "Whisparr, 2 selected" });
  expect(menu.parentElement?.firstElementChild?.textContent).toBe("Whisparr");
});

test("states a problem in a box with nothing to choose, and its way out reads Close", () => {
  draw({
    rows: [],
    notice: {
      kind: "box",
      tone: "problem",
      text: { title: "Too many studios selected", body: "Select 1,000 or fewer." },
    },
  });

  expect(items().map((item) => item.textContent)).toEqual(["Close"]);
  const box = within(screen.getByRole("status")).getByRole("region", {
    name: "Too many studios selected",
  });
  expect(within(box).getByText("Select 1,000 or fewer.")).toBeTruthy();
});

// A menu with no item in it is not a menu, so the panel names itself instead.
test("a problem that can be asked again holds the only control, which has focus", async () => {
  const user = userEvent.setup();
  const onPress = vi.fn();
  draw({
    rows: [],
    notice: {
      kind: "box",
      tone: "problem",
      text: { title: "Cove could not reach Whisparr", body: "Check that Whisparr is running." },
    },
    tryAgain: { reason: null, onPress },
  });

  expect(screen.queryByRole("menu")).toBeNull();
  const panel = screen.getByRole("group", { name: "Whisparr, 2 selected" });
  const again = within(panel).getByRole("button", { name: "Try again" });
  expect(document.activeElement).toBe(again);

  await user.keyboard("{Enter}");
  expect(onPress).toHaveBeenCalledTimes(1);
});

// A `menu` role admits menu items, groups and separators only, and a screen reader may drop a
// status paragraph inside one.
test("states the notice in the panel, outside the menu role", () => {
  draw({ notice: { kind: "line", mark: "busy", sentence: "Waiting for Whisparr." } });

  const status = screen.getByRole("status");
  const menu = screen.getByRole("menu");
  expect(status.textContent).toBe("Waiting for Whisparr.");
  expect(menu.contains(status)).toBe(false);
  expect(status.parentElement).toBe(menu.parentElement);
});

test("answers the chosen row", async () => {
  const user = userEvent.setup();
  const answers: (ChoiceRow | null)[] = [];
  draw({ chosen: (row) => answers.push(row) });

  await user.click(screen.getByRole("menuitem", { name: "Second" }));

  expect(answers).toEqual([ROWS[1]]);
});

test("answers the absent value on Escape", async () => {
  const user = userEvent.setup();
  const answers: (ChoiceRow | null)[] = [];
  draw({ chosen: (row) => answers.push(row) });

  await user.keyboard("{Escape}");

  expect(answers).toEqual([null]);
});

test("an unavailable row says why in its name, is reached by the arrow keys and answers nothing", async () => {
  const user = userEvent.setup();
  const answers: (ChoiceRow | null)[] = [];
  draw({
    rows: [
      ROWS[0],
      {
        key: "off",
        label: "Unmonitor",
        icon: GLYPH,
        detail: null,
        reason: "Whisparr does not monitor this studio.",
      },
    ],
    chosen: (row) => answers.push(row),
  });

  const row = screen.getByRole("menuitem", {
    name: "Unmonitor. Whisparr does not monitor this studio.",
  });
  expect(row.getAttribute("aria-disabled")).toBe("true");

  await user.keyboard("{ArrowDown}");
  expect(document.activeElement).toBe(row);

  await user.click(row);
  expect(answers).toEqual([]);
});

test("a row's detail is its description, not part of its name", () => {
  draw({
    rows: [
      { key: "add", label: "Add", icon: GLYPH, detail: "Nothing is monitored or downloaded." },
    ],
  });

  expect(
    screen.getByRole("menuitem", {
      name: "Add",
      description: "Nothing is monitored or downloaded.",
    }),
  ).toBeDefined();
});

test("a row in a set of exclusive options carries the radio role and its state", () => {
  draw({
    rows: [
      { key: "a", label: "Monitor new releases", icon: GLYPH, detail: null, checked: true },
      { key: "b", label: "Monitor all scenes", icon: GLYPH, detail: null, checked: false },
      { key: "c", label: "Unmonitor", icon: GLYPH, detail: null },
    ],
  });

  expect(
    screen.getAllByRole("menuitemradio").map((row) => row.getAttribute("aria-checked")),
  ).toEqual(["true", "false"]);
  expect(items().map((item) => item.textContent)).toEqual(["Unmonitor"]);
});

test("a row that starts a group is set apart by a separator", () => {
  draw({ rows: [ROWS[0], { ...ROWS[1], startsGroup: true }] });

  const menu = screen.getByRole("menu");
  const [separator] = within(menu).getAllByRole("separator");
  expect(separator.previousElementSibling?.textContent).toBe("First");
  expect(separator.nextElementSibling?.textContent).toBe("Second");
});

test("a link opens its page in a new tab after a separator, and closes the panel", async () => {
  const user = userEvent.setup();
  const answers: (ChoiceRow | null)[] = [];
  draw({
    whisparrUrl: "http://whisparr:6969/studio/1",
    chosen: (row) => answers.push(row),
  });

  const link = screen.getByRole("menuitem", { name: "Open in Whisparr" });
  expect(link.getAttribute("href")).toBe("http://whisparr:6969/studio/1");
  expect(link.getAttribute("target")).toBe("_blank");
  expect(link.previousElementSibling?.tagName).toBe("HR");

  link.addEventListener("click", (event) => event.preventDefault());
  await user.click(link);
  expect(answers).toEqual([null]);
});

test("a row below the link is set apart from it, and the arrow keys reach it last", async () => {
  const user = userEvent.setup();
  const last = { key: "last", label: "Last", icon: GLYPH, detail: null };
  draw({
    rows: [...ROWS, { ...last, startsGroup: true, belowLink: true }],
    whisparrUrl: "http://whisparr:6969/studio/1",
  });

  const names = ["First", "Second", "Open in Whisparr", "Last"];
  expect(items().map((item) => item.textContent)).toEqual(names);
  expect(items()[3].previousElementSibling?.tagName).toBe("HR");
  await user.keyboard("{ArrowDown}{ArrowDown}{ArrowDown}");
  expect(document.activeElement).toBe(items()[3]);
});

test("a link that takes focus on a panel with no row is described by the reason for it", () => {
  draw({
    rows: [],
    whisparrUrl: "http://whisparr:6969/studio/1",
    notice: { kind: "line", mark: null, sentence: "Whisparr does not monitor this studio." },
  });

  const link = screen.getByRole("menuitem", {
    name: "Open in Whisparr",
    description: "Whisparr does not monitor this studio.",
  });
  expect(document.activeElement).toBe(link);
});

test.each([
  [true, [null]],
  [false, []],
])(
  "following the settings link in the notice closes the panel when the page changed: %s",
  async (pageChanged, expected) => {
    const user = userEvent.setup();
    navigateToUrl.mockReturnValueOnce(pageChanged);
    const answers: (ChoiceRow | null)[] = [];
    draw({
      rows: [],
      notice: {
        kind: "line",
        mark: "problem",
        sentence: "Whisparr is not connected. Connect it in Settings → Extensions → Whisparr Sync.",
      },
      chosen: (row) => answers.push(row),
    });

    await user.click(screen.getByRole("link", { name: "Settings → Extensions → Whisparr Sync" }));

    expect(navigateToUrl).toHaveBeenLastCalledWith("/settings/whisparr-sync");
    expect(answers).toEqual(expected);
  },
);

// jsdom lays nothing out, so the rows' height is stated. The viewport is jsdom's 1024 by 768.
test.each([
  { at: "the top", rect: new DOMRect(400, 40, 160, 32), placed: { top: "76px", bottom: "" } },
  { at: "the bottom", rect: new DOMRect(400, 700, 160, 32), placed: { top: "", bottom: "72px" } },
])("opens beside a control near $at of the window, on the side with room", ({ rect, placed }) => {
  const height = vi.spyOn(HTMLElement.prototype, "scrollHeight", "get").mockReturnValue(240);
  onTestFinished(() => height.mockRestore());
  draw({ anchor: controlAt(rect) });

  const panel = choicePanel();
  expect({ top: panel.style.top, bottom: panel.style.bottom }).toEqual(placed);
});

test("opens below a control with room under it, even where there is more room above", () => {
  const height = vi.spyOn(HTMLElement.prototype, "scrollHeight", "get").mockReturnValue(120);
  onTestFinished(() => height.mockRestore());
  draw({ anchor: controlAt(new DOMRect(400, 500, 160, 32)) });

  expect(choicePanel().style.top).toBe("536px");
});

test("the panel stays in the window when a resize moves its control below the fold", () => {
  const control = controlAt(new DOMRect(400, 700, 160, 32));
  const height = vi.spyOn(HTMLElement.prototype, "scrollHeight", "get").mockReturnValue(240);
  onTestFinished(() => height.mockRestore());
  draw({ anchor: control });

  control.getBoundingClientRect = () => new DOMRect(400, 1100, 160, 32);
  fireEvent(window, new Event("resize"));

  expect(choicePanel().style.bottom).toBe("8px");
});

test("the panel moves with the control that was pressed when the window gets narrower", () => {
  const control = controlAt(new DOMRect(800, 100, 90, 24));
  draw({ anchor: control });
  const panel = choicePanel();
  expect({ top: panel.style.top, right: panel.style.right }).toEqual({
    top: "128px",
    right: "134px",
  });
  vi.stubGlobal("innerWidth", 390);
  onTestFinished(() => {
    vi.unstubAllGlobals();
  });

  control.getBoundingClientRect = () => new DOMRect(200, 160, 90, 24);
  fireEvent(window, new Event("resize"));

  expect({ top: panel.style.top, right: panel.style.right }).toEqual({
    top: "188px",
    right: "94px",
  });
});
