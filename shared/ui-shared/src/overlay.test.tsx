// @vitest-environment jsdom
// The overlay hook on bare panels, so nothing but the hook decides what a key does.
import { test, expect, vi, afterEach } from "vitest";
import { useRef, useState } from "react";
import { act, render, screen, cleanup, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { TagListInput } from "./chips";
import { presentOverlay, useOverlayKeys } from "./overlay";

afterEach(cleanup);

// --- Menu mode ---

function Menu(
  props: Readonly<{
    rows: readonly { name: string; disabled?: boolean; unavailable?: boolean }[];
  }>,
) {
  const ref = useRef<HTMLDivElement>(null);
  useOverlayKeys(ref, { nav: "menu", onClose: () => undefined });
  return (
    <div ref={ref} role="menu">
      {props.rows.map((row) => (
        <button
          key={row.name}
          type="button"
          role="menuitem"
          disabled={row.disabled}
          aria-disabled={row.unavailable}
        >
          {row.name}
        </button>
      ))}
    </div>
  );
}

const named = (name: string) => screen.getByRole("menuitem", { name });

test("the arrow keys walk the rows and wrap from either end", async () => {
  const user = userEvent.setup();
  render(<Menu rows={[{ name: "First" }, { name: "Middle" }, { name: "Last" }]} />);

  // Opening focuses the first row.
  expect(document.activeElement).toBe(named("First"));

  await user.keyboard("{ArrowDown}{ArrowDown}");
  expect(document.activeElement).toBe(named("Last"));
  await user.keyboard("{ArrowDown}");
  expect(document.activeElement).toBe(named("First"));
  await user.keyboard("{ArrowUp}");
  expect(document.activeElement).toBe(named("Last"));
});

// A press that stops on the disabled row leaves the focus there for good, because a disabled button
// ignores focus() and the next press then reads the same index back.
test("the arrow keys pass a disabled row to reach the one after it", async () => {
  const user = userEvent.setup();
  render(
    <Menu rows={[{ name: "First" }, { name: "Dimmed", disabled: true }, { name: "After" }]} />,
  );

  await user.keyboard("{ArrowDown}");

  expect(document.activeElement).toBe(named("After"));
});

test("the arrow keys wrap past a disabled last row", async () => {
  const user = userEvent.setup();
  render(
    <Menu
      rows={[
        { name: "First" },
        { name: "Second", disabled: true },
        { name: "Third" },
        { name: "Last", disabled: true },
      ]}
    />,
  );

  await user.keyboard("{ArrowDown}");
  expect(document.activeElement).toBe(named("Third"));

  await user.keyboard("{ArrowDown}");
  expect(document.activeElement).toBe(named("First"));
});

test("with every row disabled an arrow press moves nothing and raises nothing", async () => {
  const user = userEvent.setup();
  render(
    <Menu
      rows={[
        { name: "First", disabled: true },
        { name: "Last", disabled: true },
      ]}
    />,
  );
  const before = document.activeElement;

  await user.keyboard("{ArrowDown}");

  expect(document.activeElement).toBe(before);
});

// A row that is unavailable but not disabled carries its reason, which a reader hears only on focus.
test("the arrow keys stop on an unavailable row", async () => {
  const user = userEvent.setup();
  render(
    <Menu
      rows={[{ name: "First" }, { name: "Unavailable", unavailable: true }, { name: "After" }]}
    />,
  );

  await user.keyboard("{ArrowDown}");

  expect(document.activeElement).toBe(named("Unavailable"));
});

// Focus outside the row list is the state a settled press leaves: the pressed row disables, the
// browser moves focus to the document, and the rows re-enable. Both directions must enter the list
// from there.
test("an arrow press with the focus outside the rows enters the list at its own end", async () => {
  const user = userEvent.setup();
  render(<Menu rows={[{ name: "First" }, { name: "Middle" }, { name: "Last" }]} />);

  act(() => {
    named("First").blur();
  });
  expect(document.activeElement).toBe(document.body);
  await user.keyboard("{ArrowUp}");
  expect(document.activeElement).toBe(named("Last"));

  act(() => {
    named("Last").blur();
  });
  await user.keyboard("{ArrowDown}");
  expect(document.activeElement).toBe(named("First"));
});

test("Escape closes the menu once, and no handler on the page underneath sees it", async () => {
  const user = userEvent.setup();
  const onClose = vi.fn();
  const hostSaw: string[] = [];
  const hostHandler = (event: KeyboardEvent) => {
    hostSaw.push(event.key);
  };
  document.addEventListener("keydown", hostHandler);

  function ClosingMenu() {
    const ref = useRef<HTMLDivElement>(null);
    useOverlayKeys(ref, { nav: "menu", onClose });
    return (
      <div ref={ref} role="menu">
        <button type="button" role="menuitem">
          Only
        </button>
      </div>
    );
  }

  try {
    render(<ClosingMenu />);

    await user.keyboard("{Escape}");

    expect(onClose).toHaveBeenCalledTimes(1);
    expect(hostSaw).toEqual([]);
  } finally {
    document.removeEventListener("keydown", hostHandler);
  }
});

function OpenMenu(props: Readonly<{ onClose: () => void }>) {
  const ref = useRef<HTMLDivElement>(null);
  useOverlayKeys(ref, { nav: "menu", restoreFocus: true, onClose: props.onClose });
  return (
    <div ref={ref} role="menu">
      <button type="button" role="menuitem">
        First
      </button>
      <button type="button" role="menuitem">
        Last
      </button>
    </div>
  );
}

function MenuButton() {
  const [open, setOpen] = useState(false);
  return (
    <>
      <button type="button">Before the opener</button>
      <button
        type="button"
        onClick={() => {
          setOpen(true);
        }}
      >
        Opener
      </button>
      <button type="button">After the opener</button>
      {open ? (
        <OpenMenu
          onClose={() => {
            setOpen(false);
          }}
        />
      ) : null}
    </>
  );
}

test.each([
  ["Tab", "{Tab}", "After the opener"],
  ["Shift+Tab", "{Shift>}{Tab}{/Shift}", "Before the opener"],
])("%s closes the menu and moves on from its opener", async (_name, keys, landsOn) => {
  const user = userEvent.setup();
  render(<MenuButton />);
  await user.click(screen.getByRole("button", { name: "Opener" }));
  expect(document.activeElement).toBe(named("First"));

  await user.keyboard(keys);

  expect(screen.queryByRole("menu")).toBeNull();
  expect(document.activeElement).toBe(screen.getByRole("button", { name: landsOn }));
});

function MenuUnderANotice(props: Readonly<{ onClose: () => void }>) {
  const ref = useRef<HTMLDivElement>(null);
  useOverlayKeys(ref, { nav: "menu", onClose: props.onClose });
  return (
    <div ref={ref}>
      <a href="/settings">Settings</a>
      <div role="menu">
        <button type="button" role="menuitem">
          First
        </button>
        <button type="button" role="menuitem">
          Last
        </button>
      </div>
    </div>
  );
}

test("Tab reaches a link above the rows before it closes the menu", async () => {
  const user = userEvent.setup();
  const onClose = vi.fn();
  render(<MenuUnderANotice onClose={onClose} />);
  const link = screen.getByRole("link", { name: "Settings" });

  await user.keyboard("{ArrowDown}{Shift>}{Tab}{/Shift}");
  expect(document.activeElement).toBe(link);

  await user.keyboard("{Tab}");
  expect(document.activeElement).toBe(named("First"));
  expect(onClose).not.toHaveBeenCalled();

  await user.keyboard("{Tab}");
  expect(onClose).toHaveBeenCalledTimes(1);
});

// --- Dialog mode ---

function Panel(props: Readonly<{ enabled: boolean; onClose: () => void }>) {
  const ref = useRef<HTMLDivElement>(null);
  useOverlayKeys(ref, {
    nav: "dialog",
    onClose: props.onClose,
    enabled: props.enabled,
    closeOnOutsideClick: false,
  });
  return (
    <div ref={ref}>
      <button type="button">First</button>
      <button type="button">Middle</button>
      <button type="button">Last</button>
    </div>
  );
}

function mount() {
  const opener = document.createElement("button");
  document.body.append(opener);
  opener.focus();

  const onClose = vi.fn();
  const view = render(<Panel enabled onClose={onClose} />);

  // A host-page key handler, reading each key the panel left for it. Registered after the panel so
  // it runs second: for `nav: "dialog"` the hook listens on the document in the bubble phase, so a
  // listener registered before the overlay opened would see the key ahead of it.
  const unhandledAtHostPage = vi.fn();
  const listener = (e: KeyboardEvent) => {
    if (!e.defaultPrevented) unhandledAtHostPage(e.key);
  };
  document.addEventListener("keydown", listener);

  return {
    opener,
    onClose,
    unhandledAtHostPage,
    named: (label: string) => screen.getByRole("button", { name: label }),
    setEnabled: (enabled: boolean) => {
      view.rerender(<Panel enabled={enabled} onClose={onClose} />);
    },
    // Returns what holds focus once the panel is gone, read before the opener is removed.
    unmount: () => {
      view.unmount();
      const focused = document.activeElement;
      document.removeEventListener("keydown", listener);
      opener.remove();
      return focused;
    },
  };
}

test("opening focuses the first control, and closing hands focus back to the opener", () => {
  const view = mount();
  expect(document.activeElement).toBe(view.named("First"));

  expect(view.unmount()).toBe(view.opener);
});

test("Tab from the last control wraps to the first, and Shift+Tab from the first wraps to the last", async () => {
  const user = userEvent.setup();
  const view = mount();

  view.named("Last").focus();
  await user.tab();
  expect(document.activeElement).toBe(view.named("First"));

  await user.tab({ shift: true });
  expect(document.activeElement).toBe(view.named("Last"));

  view.unmount();
});

test("Tab between two controls inside the panel is left to the browser", async () => {
  const user = userEvent.setup();
  const view = mount();

  view.named("Middle").focus();
  await user.tab();

  // The browser's own move, which runs only because the trap left the key alone.
  expect(document.activeElement).toBe(view.named("Last"));

  view.unmount();
});

// A dialog whose last button starts an action that disables it, as the dry run's rename button does.
// The disabled field at the start is one the trap must not wrap to.
function PanelThatDisablesItsLastButton() {
  const ref = useRef<HTMLDivElement>(null);
  const [running, setRunning] = useState(false);
  useOverlayKeys(ref, { nav: "dialog", onClose: () => undefined, closeOnOutsideClick: false });
  return (
    <>
      <button type="button">Page before</button>
      <div ref={ref}>
        <input aria-label="Unavailable field" disabled />
        <button type="button">First</button>
        <button type="button">Middle</button>
        <button
          type="button"
          disabled={running}
          onClick={() => {
            setRunning(true);
          }}
        >
          Run
        </button>
      </div>
      <button type="button">Page after</button>
    </>
  );
}

test.each([
  ["Tab", false, "First"],
  ["Shift+Tab", true, "Middle"],
])(
  "%s returns to the dialog after the focused button is disabled",
  async (_key, shift, landsOn) => {
    const user = userEvent.setup();
    render(<PanelThatDisablesItsLastButton />);
    await user.click(screen.getByRole("button", { name: "Run" }));
    // The focus leaves a disabled control on the next animation frame.
    await waitFor(() => {
      expect(document.activeElement).toBe(document.body);
    });

    await user.tab({ shift });

    expect(document.activeElement).toBe(screen.getByRole("button", { name: landsOn }));
  },
);

test("the trap skips a disabled field at the end it wraps to", async () => {
  const user = userEvent.setup();
  render(<PanelThatDisablesItsLastButton />);
  // Opening focuses the first control that can take focus.
  expect(document.activeElement).toBe(screen.getByRole("button", { name: "First" }));

  await user.tab({ shift: true });

  expect(document.activeElement).toBe(screen.getByRole("button", { name: "Run" }));
});

test("Escape closes, and is marked handled so the host page leaves it alone", async () => {
  const user = userEvent.setup();
  const view = mount();

  await user.keyboard("{Escape}");

  expect(view.onClose).toHaveBeenCalledTimes(1);
  expect(view.unhandledAtHostPage).not.toHaveBeenCalled();

  view.unmount();
});

test("while suspended Escape closes nothing, and the Tab trap keeps running", async () => {
  const user = userEvent.setup();
  const view = mount();
  view.setEnabled(false);

  await user.keyboard("{Escape}");
  expect(view.onClose, "a suspended panel closed").not.toHaveBeenCalled();
  // The key the suspended panel left unhandled, which is the positive control for the assertion
  // above: without it, an Escape that never reached the panel at all would read the same.
  expect(view.unhandledAtHostPage).toHaveBeenCalledWith("Escape");

  view.named("Last").focus();
  await user.tab();
  expect(document.activeElement).toBe(view.named("First"));

  view.unmount();
});

test("Escape closes again as soon as the panel is re-enabled", async () => {
  const user = userEvent.setup();
  const view = mount();
  view.setEnabled(false);
  view.setEnabled(true);

  await user.keyboard("{Escape}");

  expect(view.onClose).toHaveBeenCalledTimes(1);

  view.unmount();
});

// A dialog holding a control with an Escape of its own. `TagListInput` is the one in this package:
// Escape there puts its suggestion list away without closing anything around it.
function PanelWithCombobox(props: Readonly<{ onClose: () => void }>) {
  const ref = useRef<HTMLDivElement>(null);
  const [values, setValues] = useState<string[]>([]);
  useOverlayKeys(ref, { nav: "dialog", onClose: props.onClose, closeOnOutsideClick: false });
  return (
    <div ref={ref}>
      <TagListInput
        values={values}
        onChange={setValues}
        suggestions={["title", "studio"]}
        ariaLabel="Tokens"
      />
    </div>
  );
}

test("an Escape a control inside the dialog handled does not also close the dialog", async () => {
  const user = userEvent.setup();
  const onClose = vi.fn();
  render(<PanelWithCombobox onClose={onClose} />);

  await user.type(screen.getByRole("combobox", { name: "Tokens" }), "ti");
  expect(screen.getAllByRole("option")).toHaveLength(1);

  await user.keyboard("{Escape}");

  expect(screen.queryAllByRole("option"), "the list did not take the Escape").toEqual([]);
  expect(onClose, "one Escape both closed the list and closed the dialog").not.toHaveBeenCalled();

  // With nothing left inside to handle it, the next Escape is the dialog's. Without this the
  // assertion above would also hold for a dialog that stopped closing on Escape altogether.
  await user.keyboard("{Escape}");
  expect(onClose).toHaveBeenCalledTimes(1);
});

// --- An overlay a bulk-action handler presents ---

function Chooser(props: Readonly<{ onClose: () => void }>) {
  const ref = useRef<HTMLDivElement>(null);
  useOverlayKeys(ref, { nav: "menu", restoreFocus: true, onClose: props.onClose });
  return (
    <div ref={ref} role="menu">
      <button type="button" role="menuitem">
        Choice
      </button>
    </div>
  );
}

// Cove's selection bar disables the button that ran the handler until the handler settles.
test("focus goes back to the selection-bar button once Cove enables it again", async () => {
  const user = userEvent.setup();
  const selectionBarButton = document.createElement("button");
  document.body.append(selectionBarButton);
  selectionBarButton.focus();

  try {
    let answer: Promise<unknown> = Promise.resolve();
    await act(async () => {
      answer = presentOverlay((finish) => (
        <Chooser
          onClose={() => {
            finish(null);
          }}
        />
      ));
      selectionBarButton.disabled = true;
      await Promise.resolve();
    });
    expect(document.activeElement).toBe(screen.getByRole("menuitem", { name: "Choice" }));

    await user.keyboard("{Escape}");
    await answer;
    expect(document.activeElement).toBe(document.body);

    await act(async () => {
      selectionBarButton.disabled = false;
      await Promise.resolve();
    });

    expect(document.activeElement).toBe(selectionBarButton);
  } finally {
    selectionBarButton.remove();
  }
});
