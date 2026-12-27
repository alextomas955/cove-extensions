// @vitest-environment jsdom
// A click on a label activates its first labelable descendant, so a label over a chip row would
// press a chip.
import { test, expect, afterEach } from "vitest";
import { createElement, createRef, type ReactNode } from "react";
import { render, screen, cleanup } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { someOptions } from "./testOptions";
// By path, because a stand-in is not one of the package's exports.
import { HOST_SELECTOR_MARK } from "../../../../../../shared/ui-shared/src/coveRuntimeComponentsStub";
import type { LibraryPathsState, RenamerOptions } from "./options";

import { withQueryClient } from "@cove-extensions/ui-shared/testQueryClient";

import { AdvancedSection } from "./AdvancedSection";
import { DestinationRoutingSection } from "./DestinationRoutingSection";
import { FilenameSection } from "./FilenameSection";
import { TokenSettingsSection } from "./TokenSettingsSection";
import { WhatGetsRenamedSection } from "./WhatGetsRenamedSection";

// Shows every conditional control. With the defaults, many of them are not drawn.
function seededOptions(): RenamerOptions {
  const base = someOptions();
  return {
    ...base,
    // A token's group shows only while a template uses it.
    filenameTemplate: "$performers $tags $date $duration $title",
    // A separator that is not a preset shows the custom input.
    performers: {
      ...base.performers,
      separator: " ~ ",
      ignoreGenders: ["Male"],
      genderOrder: ["Female", "Male"],
    },
    tags: { ...base.tags, separator: " ~ ", ignoreGenders: ["Male"], genderOrder: ["Female"] },
    // A replacement shows the segmented control's input, and an unlisted format shows the select's.
    illegalReplacement: "_",
    spaceReplacement: ".",
    durationFormat: String.raw`ss`,
    associatedExtensions: ["srt"],
    dropOrder: ["tags"],
    requiredFields: ["title"],
    articles: ["the"],
    excludePaths: [{ pattern: "/tmp", isRegex: false }],
    fieldReplacers: [{ targetToken: "title", find: "a", replace: "b" }],
    pathDestinations: [
      { pattern: "/tmp", dest: { root: "/media", template: "$studio" }, isRegex: false },
    ],
    tagDestinations: { "7": { root: "/media", template: "$studio" } },
    unorganizedDestination: { root: "/media", template: "$studio" },
  };
}

const LIBRARY: LibraryPathsState = { paths: ["/media"], loading: false, failed: false };

function Panel() {
  const options = seededOptions();
  const noop = () => undefined;
  const activeTemplateRef: { current: "filename" | "folder" } = { current: "filename" };
  const section = (name: string, node: ReactNode) =>
    createElement("div", { key: name, "data-section": name }, node);

  return createElement(
    "div",
    null,
    section(
      "WhatGetsRenamedSection",
      createElement(WhatGetsRenamedSection, { options, set: noop }),
    ),
    section(
      "FilenameSection",
      createElement(FilenameSection, {
        options,
        set: noop,
        insertToken: noop,
        filenameRef: createRef<HTMLInputElement>(),
        folderRef: createRef<HTMLInputElement>(),
        activeTemplateRef,
        emptySamples: [],
        library: LIBRARY,
      }),
    ),
    section(
      "TokenSettingsSection",
      createElement(TokenSettingsSection, {
        options,
        set: noop,
        setMulti: noop,
        insertToken: noop,
      }),
    ),
    section(
      "DestinationRoutingSection",
      createElement(DestinationRoutingSection, { options, set: noop, library: LIBRARY }),
    ),
    section("AdvancedSection", createElement(AdvancedSection, { options, set: noop })),
  );
}

afterEach(cleanup);

async function renderPanel() {
  const user = userEvent.setup();
  const { container } = render(withQueryClient(createElement(Panel)));

  // A closed panel draws none of its fields.
  const collapsed = () => screen.queryAllByRole("button", { expanded: false });
  for (const header of collapsed()) await user.click(header);
  expect(collapsed(), "a collapsible panel stayed shut").toEqual([]);

  return { container };
}

// `button` is labelable, which is why a label over a chip row presses a chip.
const LABELABLE = 'button, input:not([type="hidden"]), select, textarea, meter, output, progress';

// Its `for` target, or else its first labelable descendant.
function activationTarget(label: HTMLLabelElement): Element | null {
  const forId = label.getAttribute("for");
  if (forId !== null) return label.ownerDocument.getElementById(forId);
  return label.querySelector(LABELABLE);
}

function headingOf(label: Element): string {
  const first = label.firstElementChild;
  if (first?.tagName === "SPAN") {
    const own = first.textContent.trim();
    if (own) return own;
  }
  return label.textContent.trim().split("\n")[0].slice(0, 60) || "(no text)";
}

function sectionOf(el: Element): string {
  return el.closest("[data-section]")?.getAttribute("data-section") ?? "(no section)";
}

// Two fields are both labelled "Separator", so a report needs the card too.
function cardOf(el: Element): string {
  for (let scope = el.parentElement; scope !== null; scope = scope.parentElement) {
    const heading = scope.querySelector("h3, h4");
    const above =
      heading !== null &&
      Boolean(heading.compareDocumentPosition(el) & Node.DOCUMENT_POSITION_FOLLOWING);
    if (above) return heading.textContent.trim();
    if (scope.hasAttribute("data-section")) break;
  }
  return "(no card)";
}

function accessibleName(el: Element): string {
  const own = (el.getAttribute("aria-label") ?? "").trim();
  if (own) return own;

  const labelledBy = el.getAttribute("aria-labelledby");
  if (labelledBy) {
    const text = labelledBy
      .split(/\s+/)
      .map((id) => el.ownerDocument.getElementById(id)?.textContent ?? "")
      .join(" ")
      .trim();
    if (text) return text;
  }

  if (el.id) {
    const paired = el.ownerDocument.querySelector(`label[for="${CSS.escape(el.id)}"]`);
    const text = (paired?.textContent ?? "").trim();
    if (text) return text;
  }

  return (el.closest("label")?.textContent ?? "").trim();
}

// A label around one button and nothing else, such as a switch, is correct.
function namesOnlyThatControl(label: HTMLLabelElement, target: Element): boolean {
  const labelable = [...label.querySelectorAll(LABELABLE)];
  return labelable.length === 1 && labelable[0] === target;
}

test("no label forwards a click to a button that is one control among several", async () => {
  const view = await renderPanel();

  const allowed: string[] = [];
  const violations: string[] = [];
  for (const label of view.container.querySelectorAll("label")) {
    const target = activationTarget(label);
    if (target?.tagName !== "BUTTON") continue;
    if (namesOnlyThatControl(label, target)) {
      allowed.push(`${sectionOf(label)} / ${headingOf(label)}`);
      continue;
    }
    violations.push(`${sectionOf(label)} / ${cardOf(label)} / "${headingOf(label)}"`);
  }

  // If nothing matches the exception above, remove it.
  expect(allowed.length, "the single-control carve-out matched nothing").toBeGreaterThan(0);

  expect(violations, "a label forwarding a click to one of several controls").toEqual([]);
});

test("every text input, select and textarea is named, including the host selector's own input", async () => {
  const view = await renderPanel();

  const selectorInputs: Element[] = [];
  const unnamed: string[] = [];
  for (const control of view.container.querySelectorAll<HTMLElement>(
    'input:not([type="hidden"]):not([type="checkbox"]), select, textarea',
  )) {
    if (control.closest(`[${HOST_SELECTOR_MARK}]`)) selectorInputs.push(control);
    if (accessibleName(control)) continue;
    unnamed.push(`${sectionOf(control)} / <${control.tagName.toLowerCase()}>`);
  }

  expect(selectorInputs.length, "no host selector input was rendered").toBeGreaterThan(0);

  expect(unnamed, "an unnamed control").toEqual([]);
});

test("every label names exactly one control, by an id that resolves", async () => {
  const view = await renderPanel();

  const unpaired: string[] = [];
  const wrapsSeveral: string[] = [];
  for (const label of view.container.querySelectorAll("label")) {
    const forId = label.getAttribute("for");
    const resolved =
      forId === null
        ? []
        : [...view.container.ownerDocument.querySelectorAll(`[id="${CSS.escape(forId)}"]`)];
    if (resolved.length !== 1) {
      unpaired.push(`${sectionOf(label)} / ${cardOf(label)} / "${headingOf(label)}"`);
    }
    // A label around no control is correct: `Field` ties it with `for`. One around several
    // activates whichever comes first.
    const labelable = label.querySelectorAll(LABELABLE).length;
    if (labelable > 1) {
      wrapsSeveral.push(
        `${sectionOf(label)} / ${cardOf(label)} / "${headingOf(label)}" wraps ${String(labelable)}`,
      );
    }
  }

  expect(unpaired, "a label whose for names no single control").toEqual([]);
  expect(wrapsSeveral, "a label wrapping more than one control").toEqual([]);
});
