// @vitest-environment jsdom
import { afterEach, expect, test, vi } from "vitest";
import { createElement, type ReactNode } from "react";
import { cleanup, render, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import type { MissingCard as MissingCardView, MissingSceneState } from "../wire";
import {
  MISSING_DESELECT_SCENE,
  MISSING_SELECT_SCENE,
  STATE_MONITORED,
  STATE_NOT_ADDED,
  STATE_STATUS_UNKNOWN,
  STATE_UNMONITORED,
} from "../common/ui/copy";
import type { CardActionState } from "./missingCardLogic";

// The shared primitives stand in, because their `react` and `lucide-react` imports resolve only
// inside a consuming bundle. Each stand-in reproduces the real element's content in order, which
// is what the chip's glyph and label are read from below.
vi.mock("@cove-extensions/ui-shared", async () => {
  const { createElement: h } = await import("react");
  return {
    StatusPill: (props: { variant: string; icon?: ReactNode; children?: ReactNode }) =>
      h("span", { "data-pill": props.variant }, props.icon, props.children),
    StatusText: (props: { kind: string; children?: ReactNode }) =>
      h("span", { "data-status": props.kind }, props.children),
    Spinner: () => h("span", null, "working"),
  };
});

const { MissingCard } = await import("./MissingCard");

const TITLE = "A Scene The Library Does Not Hold";
const SCENE_ID = "3ac7838f-0e3f-4f19-9d2b-7c1a5b9e2f10";

const SCENE: MissingCardView = {
  providerSceneId: SCENE_ID,
  title: TITLE,
  releaseDate: "2024-03-01",
  coverUrl: "https://example.invalid/cover.jpg",
  sceneUrl: "https://a.source.invalid/scenes/3ac7838f",
  studioName: "A Studio",
  description: "What the source says about it.",
  performers: [],
  tags: [],
  performerCount: 0,
  tagCount: 0,
  state: "notAdded",
};

const AT_REST: CardActionState = {
  inFlight: null,
  optimistic: null,
  refusal: null,
  failed: false,
};

afterEach(cleanup);

function mountCard(
  over: Partial<MissingCardView> = {},
  props: {
    action?: CardActionState;
    onMonitor?: (providerSceneId: string) => void;
    onSearch?: (providerSceneId: string) => void;
    onToggleSelect?: (() => void) | undefined;
    selected?: boolean;
    verbs?: boolean;
  } = {},
) {
  const offered = props.verbs ?? true;
  const { container } = render(
    createElement(MissingCard, {
      card: { ...SCENE, ...over },
      selected: props.selected ?? false,
      onToggleSelect: props.onToggleSelect,
      action: props.action ?? AT_REST,
      onMonitor: offered ? (props.onMonitor ?? (() => undefined)) : undefined,
      onSearch: offered ? (props.onSearch ?? (() => undefined)) : undefined,
    }),
  );
  return container;
}

function named(container: HTMLElement, name: string): HTMLButtonElement | null {
  return within(container).queryByRole<HTMLButtonElement>("button", { name });
}

test("each verb names itself and the scene it acts on", () => {
  const container = mountCard();

  expect(named(container, `Monitor ${TITLE} in Whisparr`)).not.toBeNull();
  expect(named(container, `Search Whisparr for ${TITLE}`)).not.toBeNull();
});

test("pressing a verb names this card's scene to it, and leaves the other unpressed", async () => {
  const monitored: string[] = [];
  const searched: string[] = [];
  const container = mountCard(
    {},
    { onMonitor: (id) => monitored.push(id), onSearch: (id) => searched.push(id) },
  );

  const user = userEvent.setup();
  await user.click(within(container).getByRole("button", { name: `Monitor ${TITLE} in Whisparr` }));
  expect(monitored).toEqual([SCENE_ID]);
  expect(searched).toEqual([]);

  await user.click(within(container).getByRole("button", { name: `Search Whisparr for ${TITLE}` }));
  expect(searched).toEqual([SCENE_ID]);
  expect(monitored).toEqual([SCENE_ID]);
});

test("a verb whose request is in the air cannot be pressed again, and says why", async () => {
  const monitored: string[] = [];
  const container = mountCard(
    {},
    {
      action: { ...AT_REST, inFlight: "monitor" },
      onMonitor: (id) => monitored.push(id),
    },
  );

  const waiting = within(container).getByRole<HTMLButtonElement>("button", {
    name: `Monitor ${TITLE} in Whisparr. Waiting for Whisparr to answer the last thing you asked for.`,
  });
  expect(waiting.disabled).toBe(true);

  await userEvent.click(waiting);
  expect(monitored).toEqual([]);
});

test("the other verb is unaffected while one is in the air", async () => {
  const searched: string[] = [];
  const container = mountCard(
    {},
    { action: { ...AT_REST, inFlight: "monitor" }, onSearch: (id) => searched.push(id) },
  );

  const search = within(container).getByRole<HTMLButtonElement>("button", {
    name: `Search Whisparr for ${TITLE}`,
  });
  expect(search.disabled).toBe(false);

  await userEvent.click(search);
  expect(searched).toEqual([SCENE_ID]);
});

test("nothing on a settled card is dimmed", () => {
  const container = mountCard();

  expect(
    within(container)
      .getAllByRole<HTMLButtonElement>("button")
      .filter((control) => control.disabled),
  ).toEqual([]);
});

// The chip's tint, mark and label as one string. The mark is read off the rendered shape: two
// states that share a tint would pass a text-only check while drawing the same shape.
function chip(container: HTMLElement) {
  const drawn = container.querySelector("[data-pill]");
  const mark = drawn?.querySelector("svg")?.getAttribute("class")?.split(" ")[1] ?? "no mark";
  return `${drawn?.getAttribute("data-pill") ?? "none"}:${mark}:${drawn?.textContent ?? ""}`;
}

test("the status reads in the shared vocabulary, mark and tint and all", () => {
  const drawn: string[] = [];
  for (const state of ["notAdded", "unmonitored", "statusUnknown"] satisfies MissingSceneState[]) {
    drawn.push(chip(mountCard({ state })));
  }

  expect(drawn).toEqual([
    `cyan:lucide-circle-dashed:${STATE_NOT_ADDED}`,
    `gray:lucide-bookmark-minus:${STATE_UNMONITORED}`,
    `amber:lucide-circle-question-mark:${STATE_STATUS_UNKNOWN}`,
  ]);
});

// The state's own word, not a word of this tab's own: "Wanted" is the name of a list the
// instance keeps rather than a state a scene is in.
test("a monitored scene is called Monitored, under the vocabulary's own mark and tint", () => {
  expect(chip(mountCard({ state: "monitored" }))).toBe(`green:lucide-bookmark:${STATE_MONITORED}`);
});

test("a refused press states the reason beneath the verbs, in the tone the reason carries", () => {
  const container = mountCard(
    {},
    { action: { ...AT_REST, refusal: "whisparrHasNoEntryForScene" } },
  );

  const stated = container.querySelector("[data-status]");
  expect(stated?.textContent).toBe("Add this to Whisparr and monitor it before searching.");
  expect(stated?.getAttribute("data-status")).toBe("muted");
});

test("a description from the source is drawn as text, never as markup", () => {
  const container = mountCard({ description: "<b>bold</b> and <script>run()</script>" });

  expect(container.querySelector("b")).toBeNull();
  expect(container.querySelector("script")).toBeNull();
  expect(container.textContent).toContain("<b>bold</b> and <script>run()</script>");
});

test("the selection control names the gesture it offers, and is absent where none is", () => {
  const withNone = mountCard();
  expect(named(withNone, MISSING_SELECT_SCENE)).toBeNull();

  const offered = mountCard({}, { onToggleSelect: () => undefined });
  expect(named(offered, MISSING_SELECT_SCENE)).not.toBeNull();

  const ticked = mountCard({}, { onToggleSelect: () => undefined, selected: true });
  const control = named(ticked, MISSING_DESELECT_SCENE);
  expect(control?.getAttribute("aria-pressed")).toBe("true");
});

test("no verb is drawn at all where the surface offers none", () => {
  const container = mountCard({}, { verbs: false });

  expect(within(container).queryAllByRole("button")).toEqual([]);
});

test("the cover and the title lead to the address the source named, in a new tab", () => {
  const container = mountCard();

  const links = within(container).getAllByRole("link");
  expect(links.length).toBe(2);
  for (const link of links) {
    expect(link.getAttribute("href")).toBe("https://a.source.invalid/scenes/3ac7838f");
    expect(link.getAttribute("target")).toBe("_blank");
    expect(link.getAttribute("rel")).toBe("noreferrer");
    expect(link.getAttribute("aria-label")).toBe(`Open ${TITLE} at your metadata source`);
  }

  expect(links[0]?.querySelector("img")?.getAttribute("alt")).toBe(TITLE);
  expect(links[1]?.textContent).toBe(TITLE);
});

test("a card whose source named no address is not a link", () => {
  const container = mountCard({ sceneUrl: null });

  expect(within(container).queryAllByRole("link")).toEqual([]);
  expect(container.textContent).toContain(TITLE);
});

// A control inside the link would follow the link on every press.
test("no control the card offers sits inside the link", () => {
  const container = mountCard({}, { onToggleSelect: () => undefined });

  const inside = within(container)
    .getAllByRole("button")
    .filter((control) => control.closest("a") !== null);

  expect(inside).toEqual([]);
});

// jsdom applies no host stylesheet, so what a control carries is read from its class list. The
// host emits `focus:ring-*` and not `focus-visible:ring-*`.
test("every control takes the focus ring the host stylesheet emits", () => {
  const container = mountCard({}, { onToggleSelect: () => undefined });

  const controls = [...container.querySelectorAll("button, a")];
  expect(controls.length).toBe(5);
  for (const control of controls) {
    expect(control.className, control.getAttribute("aria-label") ?? "").toContain(
      "focus:ring-2 focus:ring-accent",
    );
    expect(control.className).not.toContain("focus-visible:ring");
  }
});
