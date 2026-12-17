// @vitest-environment jsdom
// The overlay hook is the real one, because the properties under test are this menu's use of it:
// roving focus finds rows only through their role, Escape reaches the caller's close, and the
// trigger must not count as a click outside. The hook's own keyboard model is tested in the shared
// package.
import { test, expect, afterEach } from "vitest";
import { useRef, useState } from "react";
import { act, cleanup, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { EntityMonitorMenu } from "./EntityMonitorMenu";
import {
  monitorMenu,
  type MonitorMenu,
  type MonitorMenuItem,
  type SelectableKind,
} from "./monitorMenuLogic";
import { SCOPE_ALL_SCENES, SCOPE_FUTURE_SCENES } from "../common/ui/copy";
import type { EntityMonitoringView } from "../wire";

afterEach(cleanup);

function viewOf(
  overrides: Partial<EntityMonitoringView> & { kind?: SelectableKind },
): EntityMonitoringView & { kind: SelectableKind } {
  return {
    kind: "studio",
    present: false,
    monitored: false,
    refusal: "none",
    scope: null,
    source: null,
    ...overrides,
  };
}

// A real trigger beside the menu, because two of the properties under test are about events that
// start on it and the menu is handed a ref to it.
function Harness({
  menu,
  notice,
  onSelect = () => undefined,
  onClose = () => undefined,
}: Readonly<{
  menu: MonitorMenu;
  notice?: string;
  onSelect?: (item: MonitorMenuItem) => void;
  onClose?: () => void;
}>) {
  const triggerRef = useRef<HTMLButtonElement>(null);
  return (
    <>
      <button ref={triggerRef} type="button">
        trigger
      </button>
      <EntityMonitorMenu
        menu={menu}
        label="Monitor in Whisparr"
        triggerRef={triggerRef}
        notice={notice}
        onSelect={onSelect}
        onClose={onClose}
      />
    </>
  );
}

// Every row in document order, both roles together.
function rows(): HTMLButtonElement[] {
  return [...screen.getByRole("menu").querySelectorAll<HTMLButtonElement>('[role^="menuitem"]')];
}

test("every row carries a menu role, and the scope pair carries the radio role and its state", () => {
  render(
    <Harness menu={monitorMenu(viewOf({ monitored: true, scope: "futureScenes" }), false, null)} />,
  );

  const radios = screen.getAllByRole("menuitemradio");
  expect(rows().slice(0, 2)).toEqual(radios);
  expect(radios.map((row) => row.getAttribute("aria-checked"))).toEqual(["true", "false"]);
});

// Nothing is monitored yet, so a marked row would claim a scope Whisparr does not hold.
test("marks no radio on an entity Whisparr does not monitor", () => {
  render(<Harness menu={monitorMenu(viewOf({}), false, null)} />);

  expect(
    screen.getAllByRole("menuitemradio").map((row) => row.getAttribute("aria-checked")),
  ).toEqual(["false", "false"]);
});

test("marks no radio at all when the read reported no scope", () => {
  render(<Harness menu={monitorMenu(viewOf({ monitored: true, scope: null }), false, null)} />);

  expect(screen.getAllByRole("menuitemradio", { checked: false })).toHaveLength(2);
  expect(screen.queryAllByRole("menuitemradio", { checked: true })).toEqual([]);
});

test("marks the reported scope", () => {
  render(
    <Harness menu={monitorMenu(viewOf({ monitored: true, scope: "allScenes" }), false, null)} />,
  );

  expect(screen.getByRole("menuitemradio", { checked: true }).textContent).toBe(SCOPE_ALL_SCENES);
});

test("the panel leaves the page's own container, which clips what it holds", () => {
  const { container } = render(<Harness menu={monitorMenu(viewOf({}), false, null)} />);

  const panel = screen.getByRole("menu", { name: "Monitor in Whisparr" });
  // In the document and positioned against the viewport, so an ancestor hiding its overflow cannot
  // cut the panel off. The placement is on the container the panel and the notice share.
  expect(container.contains(panel)).toBe(false);
  expect(panel.parentElement?.classList.contains("fixed")).toBe(true);
});

test("the first scope option is the narrower one", () => {
  render(<Harness menu={monitorMenu(viewOf({}), false, null)} />);

  expect(screen.getByRole("menuitemradio", { name: SCOPE_FUTURE_SCENES })).toBe(rows()[0]);
  expect(screen.getByRole("menuitemradio", { name: SCOPE_ALL_SCENES })).toBe(rows()[1]);
});

test("every row draws one glyph and its own name, and no paragraph anywhere", () => {
  render(<Harness menu={monitorMenu(viewOf({ monitored: true }), false, null)} />);

  for (const row of rows()) {
    expect(row.querySelectorAll("svg"), row.textContent).toHaveLength(1);
  }
  expect(screen.getByRole("menu").querySelectorAll("p")).toHaveLength(0);
});

test("arrow keys walk the rows, so the menu is reachable with no pointer", async () => {
  const user = userEvent.setup();
  render(<Harness menu={monitorMenu(viewOf({ monitored: true }), false, null)} />);

  const all = rows();
  expect(all.length).toBeGreaterThan(2);
  // The hook focuses the first row as the menu opens.
  expect(document.activeElement).toBe(all[0]);

  await user.keyboard("{ArrowDown}");
  expect(document.activeElement).toBe(all[1]);
  await user.keyboard("{ArrowDown}");
  expect(document.activeElement).toBe(all[2]);
  await user.keyboard("{ArrowUp}");
  expect(document.activeElement).toBe(all[1]);
});

test("Escape closes the menu through the caller's close, and focus returns to the trigger", async () => {
  const user = userEvent.setup();
  function Opened() {
    const triggerRef = useRef<HTMLButtonElement>(null);
    const [open, setOpen] = useState(false);
    return (
      <>
        <button
          ref={triggerRef}
          type="button"
          onClick={() => {
            setOpen(true);
          }}
        >
          trigger
        </button>
        {open ? (
          <EntityMonitorMenu
            menu={monitorMenu(viewOf({}), false, null)}
            label="Monitor in Whisparr"
            triggerRef={triggerRef}
            onSelect={() => undefined}
            onClose={() => {
              setOpen(false);
            }}
          />
        ) : null}
      </>
    );
  }
  render(<Opened />);

  await user.click(screen.getByRole("button", { name: "trigger" }));
  expect(document.activeElement).toBe(rows()[0]);
  await user.keyboard("{Escape}");

  expect(screen.queryByRole("menu")).toBeNull();
  expect(document.activeElement).toBe(screen.getByRole("button", { name: "trigger" }));
});

test("a press on the trigger while the menu is open does not count as a click outside", async () => {
  const user = userEvent.setup();
  let closes = 0;
  render(
    <Harness
      menu={monitorMenu(viewOf({}), false, null)}
      onClose={() => {
        closes += 1;
      }}
    />,
  );

  await user.click(screen.getByRole("button", { name: "trigger" }));
  expect(closes, "the trigger closed the menu, so its own handler would reopen it").toBe(0);

  // A press anywhere else still closes it, so the exclusion is not the whole rule being off.
  await user.click(document.body);
  expect(closes).toBe(1);
});

test("choosing a row hands the caller the item, and the menu decides nothing itself", async () => {
  const user = userEvent.setup();
  const chosen: string[] = [];
  render(
    <Harness
      menu={monitorMenu(viewOf({}), false, null)}
      onSelect={(item) => {
        chosen.push(item.item === "scope" ? item.scope : item.item);
      }}
    />,
  );

  await user.click(screen.getByRole("menuitemradio", { name: SCOPE_ALL_SCENES }));
  expect(chosen).toEqual(["allScenes"]);
});

test("an action already on its way disables every row and says what is being waited for", () => {
  render(<Harness menu={monitorMenu(viewOf({ monitored: true }), true, null)} />);

  const all = rows();
  expect(all.length).toBeGreaterThan(0);
  expect(all.every((row) => row.disabled)).toBe(true);
  expect(all.every((row) => (row.getAttribute("title") ?? "").includes(", "))).toBe(true);
});

// The room below the control bounds the overlay. A window short enough to leave almost none of it
// would bound the panel to a few pixels while the notice keeps its own height, pushing the notice
// past the bound. The floor is asserted as a lower bound, so raising it does not fail this case.
test("the room the overlay is given never falls below a readable floor", () => {
  const wasInnerHeight = window.innerHeight;
  try {
    render(
      <Harness
        menu={monitorMenu(viewOf({ monitored: true }), false, null)}
        notice="The instance declined the verb."
      />,
    );

    Object.defineProperty(window, "innerHeight", {
      value: 120,
      configurable: true,
      writable: true,
    });
    act(() => {
      window.dispatchEvent(new Event("resize"));
    });

    const container = screen.getByRole("menu").parentElement;
    const bound = Number.parseFloat(container?.style.maxHeight ?? "");
    // jsdom measures every rectangle as zero, so the control sits at the very top of this window and
    // the unfloored room is the whole 120 less the offset and the gutter.
    expect(bound).toBeGreaterThan(108);
    expect(bound).toBeGreaterThanOrEqual(160);
  } finally {
    Object.defineProperty(window, "innerHeight", {
      value: wasInnerHeight,
      configurable: true,
      writable: true,
    });
  }
});

test("the room below the trigger bounds the container, and the notice cannot be squeezed out of it", () => {
  render(
    <Harness
      menu={monitorMenu(viewOf({ monitored: true }), false, null)}
      notice="The instance declined the verb."
    />,
  );

  const panel = screen.getByRole("menu");
  const container = panel.parentElement;
  const notice = screen.getByRole("status");

  // The panel scrolls rather than clipping. A class assertion is weak on its own; the check-classes
  // gate carries the rest of the claim by rejecting a class the host does not emit.
  expect(panel.classList.contains("overflow-y-auto")).toBe(true);
  expect(panel.classList.contains("overflow-hidden")).toBe(false);

  // jsdom reports every element rectangle as zeroes, so the height the notice keeps out of the room
  // is not measurable. What is measurable is which element carries the bound and which of the two
  // children the column may shrink: the panel may, the notice may not.
  expect(container?.style.maxHeight).not.toBe("");
  expect(panel.style.maxHeight).toBe("");
  expect(container?.classList.contains("flex")).toBe(true);
  expect(container?.classList.contains("flex-col")).toBe(true);
  expect(panel.classList.contains("min-h-0")).toBe(true);
  expect(notice.classList.contains("shrink-0")).toBe(true);
  expect(notice.parentElement).toBe(container);
});
