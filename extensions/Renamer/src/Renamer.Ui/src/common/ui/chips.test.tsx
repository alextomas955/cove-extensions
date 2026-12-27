// @vitest-environment jsdom
import { test, expect, vi, afterEach } from "vitest";
import { createElement, useRef, useState } from "react";
import { render, screen, cleanup } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { useOverlayKeys } from "@cove-extensions/ui-shared";

import { ChipMultiSelect, SegmentedReplace, TagListInput } from "./chips";

const SUGGESTIONS = ["title", "studio", "performers", "resolution"];

afterEach(cleanup);

// TagListInput driven as a combobox: what the box reads, which chips exist and what the list offers
// after each way of committing a value.

function TagListHost(props: {
  onLiveChange?: (raw: string) => void;
  onReject?: (candidate: string) => boolean;
}) {
  const [values, setValues] = useState<string[]>([]);
  return createElement(TagListInput, {
    values,
    onChange: setValues,
    suggestions: SUGGESTIONS,
    ariaLabel: "Tokens",
    placeholder: "Add a token",
    onLiveChange: props.onLiveChange,
    onReject: props.onReject,
  });
}

const box = () => screen.getByRole<HTMLInputElement>("combobox", { name: "Tokens" });
const offered = () => screen.queryAllByRole("option").map((o) => o.textContent.trim());
// The chips, read off the buttons that remove them, which is the only place a chip's value is
// exposed to a screen reader as well as on screen.
const chips = () =>
  screen
    .queryAllByRole("button", { name: /^Remove / })
    .map((b) => (b.getAttribute("aria-label") ?? "").slice("Remove ".length));

test("free text committed with Enter empties the box and offers the whole list again", async () => {
  const user = userEvent.setup();
  render(createElement(TagListHost));

  await user.type(box(), "tit{Enter}");

  expect(chips()).toEqual(["tit"]);
  expect(box().value).toBe("");
  expect(offered()).toEqual(SUGGESTIONS);
});

test("Escape hides the list and typing on brings it back with no click away and back", async () => {
  const user = userEvent.setup();
  render(createElement(TagListHost));

  await user.type(box(), "tit");
  expect(offered()).toEqual(["title"]);

  await user.keyboard("{Escape}");
  expect(offered()).toEqual([]);

  await user.keyboard("l");
  expect(offered()).toEqual(["title"]);
});

test("a value committed by leaving the field offers the whole list on the next visit", async () => {
  const user = userEvent.setup();
  render(createElement(TagListHost));

  await user.type(box(), "tit");
  await user.tab();

  expect(chips()).toEqual(["tit"]);

  await user.click(box());
  expect(offered()).toEqual(SUGGESTIONS);
});

test("arrowing to a suggestion and pressing Enter adds that suggestion and empties the box", async () => {
  const user = userEvent.setup();
  render(createElement(TagListHost));

  await user.type(box(), "stu{ArrowDown}{Enter}");

  expect(chips()).toEqual(["studio"]);
  expect(box().value).toBe("");
});

test("the sidecar advisory is told the box is empty once free text commits", async () => {
  const user = userEvent.setup();
  const onLiveChange = vi.fn<(raw: string) => void>();
  render(createElement(TagListHost, { onLiveChange }));

  await user.type(box(), "tit{Enter}");

  expect(onLiveChange.mock.calls.at(-1)?.[0]).toBe("");
});

test("Enter on spaces alone adds nothing and leaves what was typed on screen", async () => {
  const user = userEvent.setup();
  render(createElement(TagListHost));

  await user.type(box(), "   {Enter}");

  expect(chips()).toEqual([]);
  expect(box().value).toBe("   ");

  // The same Enter on a real token, which is what says the refusal above was the component's
  // choice rather than a key that never reached it.
  await user.clear(box());
  await user.type(box(), "title{Enter}");
  expect(chips()).toEqual(["title"]);
});

test("Enter on a rejected entry adds nothing and leaves the text there to correct", async () => {
  const user = userEvent.setup();
  render(createElement(TagListHost, { onReject: (candidate) => candidate === "nope" }));

  await user.type(box(), "nope{Enter}");

  expect(chips()).toEqual([]);
  expect(box().value).toBe("nope");

  await user.clear(box());
  await user.type(box(), "fine{Enter}");
  expect(chips()).toEqual(["fine"]);
});

test("a token already picked is not accepted again in a different case", async () => {
  const user = userEvent.setup();
  render(createElement(TagListHost));

  await user.type(box(), "studio{Enter}");
  expect(chips()).toEqual(["studio"]);

  // The rename engine resolves a token case-insensitively, so this is the token already on screen.
  await user.type(box(), "Studio{Enter}");

  expect(chips()).toEqual(["studio"]);
});

test("a token already picked is not offered again in a different case", async () => {
  const user = userEvent.setup();
  render(createElement(TagListHost));

  await user.type(box(), "STUDIO{Enter}");

  expect(offered()).toEqual(["title", "performers", "resolution"]);
});

test("clicking a suggestion adds that option and not the half-typed query", async () => {
  const user = userEvent.setup();
  render(createElement(TagListHost));

  await user.type(box(), "stu");
  expect(offered()).toEqual(["studio"]);

  await user.click(screen.getByRole("option", { name: "studio" }));

  // Exactly one chip, and the option's own spelling: "stu" alongside it would be the query
  // committed by a blur the click caused.
  expect(chips()).toEqual(["studio"]);
  expect(box().value).toBe("");
});

function DialogWithTagList(props: Readonly<{ onClose: () => void }>) {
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

test("the Escape that hides the suggestion list does not also close the dialog around it", async () => {
  const user = userEvent.setup();
  const onClose = vi.fn();
  render(<DialogWithTagList onClose={onClose} />);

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

// When SegmentedReplace has its input on screen. "Replace with" is a mode the user picks, so it
// survives an empty field; a value emptied from outside the control puts the field away.

function SegmentedHost(props: Readonly<{ initial: string }>) {
  const [value, setValue] = useState(props.initial);
  return (
    <div>
      <button
        type="button"
        onClick={() => {
          setValue("");
        }}
      >
        Reset from outside
      </button>
      <SegmentedReplace
        value={value}
        onChange={setValue}
        stripLabel="Strip"
        replaceLabel="Replace with"
        ariaLabel="Replacement"
      />
    </div>
  );
}

const replacement = () => screen.queryByRole<HTMLInputElement>("textbox", { name: "Replacement" });
// `pressed` is part of the query, so a mode that is on screen but not announced as chosen is not
// found at all: the call below is the assertion, and it throws when no such button exists.
const chosen = (label: string) => screen.getByRole("button", { name: label, pressed: true });

test("a stored replacement opens in replace mode with the field showing it", () => {
  render(<SegmentedHost initial="_" />);

  chosen("Replace with");
  expect(replacement()?.value).toBe("_");
});

test("choosing Replace with on an empty value reveals the field to type into", async () => {
  const user = userEvent.setup();
  render(<SegmentedHost initial="" />);
  expect(replacement()).toBeNull();

  await user.click(screen.getByRole("button", { name: "Replace with" }));

  expect(replacement()).not.toBeNull();
  chosen("Replace with");
});

test("emptying the field while typing leaves it on screen", async () => {
  const user = userEvent.setup();
  render(<SegmentedHost initial="ab" />);

  await user.clear(replacement()!);

  // Collapsing here would take the caret out of a field the user is still in.
  expect(replacement()?.value).toBe("");
  chosen("Replace with");
});

test("choosing Strip clears the value and puts the field away", async () => {
  const user = userEvent.setup();
  render(<SegmentedHost initial="_" />);

  await user.click(screen.getByRole("button", { name: "Strip" }));

  expect(replacement()).toBeNull();
  chosen("Strip");
});

test("a value emptied from outside the control returns it to strip mode", async () => {
  const user = userEvent.setup();
  render(<SegmentedHost initial="_" />);
  expect(replacement()).not.toBeNull();

  await user.click(screen.getByRole("button", { name: "Reset from outside" }));

  expect(replacement()).toBeNull();
  chosen("Strip");
});

test("each chip reports to assistive technology whether its value is picked", () => {
  render(
    createElement(ChipMultiSelect, {
      options: [
        { value: "female", label: "Female" },
        { value: "male", label: "Male" },
      ],
      values: ["male"],
      onChange: () => undefined,
    }),
  );

  const pressed = screen
    .getAllByRole("button")
    .map((b) => [b.textContent, b.getAttribute("aria-pressed")]);
  expect(pressed).toEqual([
    ["Female", "false"],
    ["Male", "true"],
  ]);
});
