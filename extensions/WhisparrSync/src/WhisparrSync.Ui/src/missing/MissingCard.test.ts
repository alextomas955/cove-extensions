// @vitest-environment jsdom
import { afterEach, expect, test, vi } from "vitest";
import { createElement } from "react";
import { cleanup, render, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { missingCard } from "../common/lib/testAnswers";
import type { MissingCard as MissingCardView, MissingSceneState } from "../wire";
import {
  STATE_MONITORED,
  STATE_NOT_ADDED,
  STATE_STATUS_UNKNOWN,
  STATE_UNMONITORED,
} from "../common/ui/copy";
import { MissingCard } from "./MissingCard";
import type { CardActionState } from "./missingCardLogic";

const TITLE = "A Scene The Library Does Not Hold";
const SCENE_ID = "3ac7838f-0e3f-4f19-9d2b-7c1a5b9e2f10";

const SCENE = missingCard({
  providerSceneId: SCENE_ID,
  title: TITLE,
  releaseDate: "2024-03-01",
  coverUrl: "https://example.invalid/cover.jpg",
  sceneUrl: "https://a.source.invalid/scenes/3ac7838f",
  studioName: "A Studio",
  description: "What the source says about it.",
});

const AT_REST: CardActionState = {
  inFlight: null,
  optimistic: null,
  refusal: null,
  goneQualityProfile: null,
  libraryPath: null,
  failed: false,
  searchSent: false,
};

afterEach(cleanup);

vi.mock("@cove/runtime/components", async (importOriginal) => {
  const { createElement: create } = await import("react");
  return {
    ...(await importOriginal<object>()),
    CoverImage: (props: Record<string, unknown>) => create("img", props),
  };
});

function mountCard(
  over: Partial<MissingCardView> = {},
  props: {
    action?: CardActionState;
    onMonitor?: (providerSceneId: string) => void;
    onUnmonitor?: (providerSceneId: string) => void;
    onSearch?: (providerSceneId: string) => void;
    selected?: boolean;
    setupReason?: string | null;
    inARun?: boolean;
  } = {},
) {
  const { container } = render(
    createElement(MissingCard, {
      card: { ...SCENE, ...over },
      provider: "StashDB",
      selected: props.selected ?? false,
      selecting: false,
      onToggleSelect: () => undefined,
      action: props.action ?? AT_REST,
      inARun: props.inARun ?? false,
      onMonitor: props.onMonitor ?? (() => undefined),
      onUnmonitor: props.onUnmonitor ?? (() => undefined),
      onSearch: props.onSearch ?? (() => undefined),
      setupReason: props.setupReason ?? null,
      coveLinks: true,
    }),
  );
  return container;
}

function named(container: HTMLElement, name: string): HTMLButtonElement | null {
  return within(container).queryByRole<HTMLButtonElement>("button", { name });
}

test("a scene in Whisparr's queue states its stage and progress in place of its state", () => {
  const container = mountCard({
    state: "monitored",
    download: { stage: "downloading", percent: 45 },
  });

  expect(within(container).queryByText("Downloading 45%")).not.toBeNull();
  expect(within(container).queryByText(STATE_MONITORED)).toBeNull();
});

test("each control is a glyph whose name and title say what it does to which scene", () => {
  const container = mountCard({ whisparrUrl: "http://whisparr.invalid/movie/1" });

  const footer = [
    ...[`Monitor ${TITLE} in Whisparr`, `Search for ${TITLE}`].map((name) =>
      within(container).getByRole("button", { name }),
    ),
    within(container).getByRole("link", { name: `Open ${TITLE} in Whisparr` }),
  ];
  expect(footer.map((control) => control.title)).toEqual([
    `Monitor ${TITLE} in Whisparr`,
    `Search for ${TITLE}`,
    `Open ${TITLE} in Whisparr`,
  ]);
  expect(footer.map((control) => control.textContent)).toEqual(["", "", ""]);
});

test("a monitored scene offers Unmonitor in place of Monitor", async () => {
  const unmonitored: string[] = [];
  const monitored: string[] = [];
  const container = mountCard(
    { state: "monitored" },
    { onUnmonitor: (id) => unmonitored.push(id), onMonitor: (id) => monitored.push(id) },
  );

  expect(named(container, `Monitor ${TITLE} in Whisparr`)).toBeNull();
  const unmonitor = within(container).getByRole("button", {
    name: `Unmonitor ${TITLE} in Whisparr`,
  });

  await userEvent.click(unmonitor);
  expect(unmonitored).toEqual([SCENE_ID]);
  expect(monitored).toEqual([]);
});

// The pill already draws the claimed state, which would otherwise offer the opposite verb while
// the first is still unanswered.
test("an unmonitor in the air keeps its own control, waiting", () => {
  const container = mountCard(
    { state: "monitored" },
    { action: { ...AT_REST, inFlight: "unmonitor", optimistic: "unmonitored" } },
  );

  const waiting = within(container).getByRole("button", {
    name: `Unmonitor ${TITLE} in Whisparr. Cove is waiting for Whisparr.`,
  });
  expect(waiting.getAttribute("aria-disabled")).toBe("true");
  expect(named(container, `Monitor ${TITLE} in Whisparr`)).toBeNull();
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

  await user.click(within(container).getByRole("button", { name: `Search for ${TITLE}` }));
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

  const waiting = within(container).getByRole("button", {
    name: `Monitor ${TITLE} in Whisparr. Cove is waiting for Whisparr.`,
  });
  expect(waiting.getAttribute("aria-disabled")).toBe("true");

  await userEvent.click(waiting);
  expect(monitored).toEqual([]);
});

// A press over a scene a run is still writing would race the run.
test("both verbs wait while a run is still working through the scene", () => {
  const container = mountCard({}, { inARun: true });

  for (const name of [`Monitor ${TITLE} in Whisparr`, `Search for ${TITLE}`]) {
    const control = within(container).getByRole("button", {
      name: `${name}. Cove is waiting for Whisparr.`,
    });
    expect(control.getAttribute("aria-disabled"), name).toBe("true");
  }
});

test("both verbs are unavailable while a setup check fails, and say why", async () => {
  const pressed: string[] = [];
  const reason =
    "Whisparr Sync setup is not finished. The Hard links check failed. Fix it in Settings → Extensions → Whisparr Sync.";
  const container = mountCard(
    {},
    {
      setupReason: reason,
      onMonitor: (id) => pressed.push(id),
      onSearch: (id) => pressed.push(id),
    },
  );

  for (const name of [`Monitor ${TITLE} in Whisparr`, `Search for ${TITLE}`]) {
    const control = within(container).getByRole("button", { name: `${name}. ${reason}` });
    expect(control.getAttribute("aria-disabled"), name).toBe("true");
    expect(control.title, name).toBe(`${name}. ${reason}`);
    await userEvent.click(control);
  }
  expect(pressed).toEqual([]);
});

test("the other verb is unaffected while one is in the air", async () => {
  const searched: string[] = [];
  const container = mountCard(
    {},
    { action: { ...AT_REST, inFlight: "monitor" }, onSearch: (id) => searched.push(id) },
  );

  const search = within(container).getByRole("button", { name: `Search for ${TITLE}` });
  expect(search.getAttribute("aria-disabled")).toBeNull();

  await userEvent.click(search);
  expect(searched).toEqual([SCENE_ID]);
});

test("nothing on a settled card is dimmed", () => {
  const container = mountCard();

  expect(
    within(container)
      .getAllByRole("button")
      .filter((control) => control.getAttribute("aria-disabled") === "true"),
  ).toEqual([]);
});

// The chip's tint, mark and label as one string. The tint is the pill's text colour, and the
// mark is read off the rendered shape: two states that share a tint would pass a text-only check
// while drawing the same shape.
function chip(container: HTMLElement) {
  const drawn = container.querySelector<HTMLElement>("span.rounded-full.px-2");
  const inlined = drawn?.style.color ?? "";
  const tint =
    inlined === ""
      ? ([...(drawn?.classList ?? [])].find((name) => /^text-(?!xs$)/.test(name)) ?? "none")
      : inlined;
  const mark = drawn?.querySelector("svg")?.getAttribute("class")?.split(" ")[1] ?? "no mark";
  return `${tint}:${mark}:${drawn?.textContent ?? ""}`;
}

test("the status reads in the shared vocabulary, mark and tint and all", () => {
  const drawn: string[] = [];
  for (const state of ["notAdded", "unmonitored", "statusUnknown"] satisfies MissingSceneState[]) {
    drawn.push(chip(mountCard({ state })));
  }

  expect(drawn).toEqual([
    `var(--color-cyan-400):lucide-circle-dashed:${STATE_NOT_ADDED}`,
    `text-secondary:lucide-bookmark-minus:${STATE_UNMONITORED}`,
    `var(--color-amber-400):lucide-circle-question-mark:${STATE_STATUS_UNKNOWN}`,
  ]);
});

// The state's own word, not a word of this tab's own: "Wanted" is the name of a list the
// instance keeps rather than a state a scene is in.
test("a monitored scene is called Monitored, under the vocabulary's own mark and tint", () => {
  expect(chip(mountCard({ state: "monitored" }))).toBe(
    `var(--color-green-400):lucide-bookmark:${STATE_MONITORED}`,
  );
});

test("a refused press states the reason beneath the verbs, in the tone the reason carries", () => {
  const container = mountCard(
    {},
    { action: { ...AT_REST, refusal: "whisparrHasNoEntryForScene" } },
  );

  const stated = within(container).getByText("Monitor this scene first.");
  expect(stated.className).toContain("text-secondary");
});

test("a refusal that names the settings path links to the settings page", () => {
  const container = mountCard({}, { action: { ...AT_REST, refusal: "noAgreedRootForThisEntity" } });

  const link = within(container).getByRole("link", {
    name: "Settings → Extensions → Whisparr Sync",
  });
  expect(link.getAttribute("href")).toBe("/settings/whisparr-sync");
  expect(link.parentElement?.textContent).toBe(
    'Cove does not know this folder\'s path in Whisparr. Enter it under "Library paths" in Settings → Extensions → Whisparr Sync.',
  );
});

test("a search Whisparr took is confirmed beneath the verbs, as a success", () => {
  const container = mountCard({}, { action: { ...AT_REST, searchSent: true } });

  const stated = within(container).getByText("Whisparr is searching for this scene.");
  expect(stated.style.color).toBe("var(--color-green-400)");
});

test("a description from the source is drawn as text, never as markup", () => {
  const container = mountCard({ description: "<b>bold</b> and <script>run()</script>" });

  expect(container.querySelector("b")).toBeNull();
  expect(container.querySelector("script")).toBeNull();
  expect(container.textContent).toContain("<b>bold</b> and <script>run()</script>");
});

test("the selection control names the gesture it offers and the scene", () => {
  const offered = mountCard();
  expect(named(offered, `Select ${TITLE}`)).not.toBeNull();

  const ticked = mountCard({}, { selected: true });
  const control = named(ticked, `Deselect ${TITLE}`);
  expect(control?.getAttribute("aria-pressed")).toBe("true");
});

test("the title leads to the address the source named, in a new tab", () => {
  const container = mountCard();

  const link = within(container).getByRole("link", { name: `Open ${TITLE} at StashDB` });
  expect(link.getAttribute("href")).toBe("https://a.source.invalid/scenes/3ac7838f");
  expect(link.getAttribute("target")).toBe("_blank");
  expect(link.getAttribute("rel")).toBe("noreferrer");
  expect(link.textContent).toBe(TITLE);
});

// The title already leads there, so a second named stop on the same address would be heard twice.
test("the cover leads to the same address without a stop of its own", () => {
  const container = mountCard();

  const cover = container.querySelector("img")?.closest("a");
  expect(cover?.getAttribute("href")).toBe("https://a.source.invalid/scenes/3ac7838f");
  expect(cover?.getAttribute("aria-hidden")).toBe("true");
  expect(cover?.getAttribute("tabindex")).toBe("-1");
  expect(within(container).getAllByRole("link")).toHaveLength(1);
});

test("a scene Whisparr holds an entry for offers its Whisparr page in a new tab", () => {
  const container = mountCard({ whisparrUrl: "http://whisparr:6969/movie/11" });

  const link = within(container).getByRole("link", { name: `Open ${TITLE} in Whisparr` });
  expect(link.getAttribute("href")).toBe("http://whisparr:6969/movie/11");
  expect(link.getAttribute("target")).toBe("_blank");
  expect(link.getAttribute("rel")).toBe("noreferrer");
});

test("a card whose source named no address is not a link", () => {
  const container = mountCard({ sceneUrl: null });

  expect(within(container).queryAllByRole("link")).toEqual([]);
  expect(container.textContent).toContain(TITLE);
});

// A control inside the link would follow the link on every press.
test("no control the card offers sits inside the link", () => {
  const container = mountCard();

  const inside = within(container)
    .getAllByRole("button")
    .filter((control) => control.closest("a") !== null);

  expect(inside).toEqual([]);
});

test("Tab reaches the card's controls in reading order", async () => {
  const container = mountCard({ whisparrUrl: "http://whisparr:6969/movie/11" });
  const user = userEvent.setup();
  const controls = container.querySelectorAll('button, a:not([tabindex="-1"])');
  const reached: (string | null)[] = [];

  while (reached.length < controls.length) {
    await user.tab();
    reached.push(document.activeElement?.getAttribute("aria-label") ?? null);
  }

  expect(reached).toEqual([
    `Select ${TITLE}`,
    `Open ${TITLE} at StashDB`,
    `Monitor ${TITLE} in Whisparr`,
    `Search for ${TITLE}`,
    `Open ${TITLE} in Whisparr`,
  ]);
});

// jsdom applies no host stylesheet, so what a control carries is read from its class list.
test("every control carries the focus ring", () => {
  const container = mountCard();

  const controls = [...container.querySelectorAll('button, a:not([tabindex="-1"])')];
  expect(controls.length).toBe(4);
  for (const control of controls) {
    expect(control.className, control.getAttribute("aria-label") ?? "").toContain(
      "focus:ring-2 focus:ring-accent",
    );
  }
});
