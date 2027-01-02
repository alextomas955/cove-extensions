// @vitest-environment jsdom
import { expect, test, vi } from "vitest";
import { createElement } from "react";
import { render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import {
  missingActionResult,
  missingCard,
  refusal,
  removalResult,
  sceneDownload,
} from "../common/lib/testAnswers";
import type {
  MissingBulkVerb,
  MissingCard as MissingCardView,
  MissingSceneActionResult,
} from "../wire";
import { STATE_MONITORED, WAITING_FOR_WHISPARR } from "../common/ui/copy";
import { withQueryClient } from "@cove-extensions/ui-shared/testQueryClient";
import { CoveLinksContext } from "../common/ui/PlaceSentence";
import { MissingCard } from "./MissingCard";
import type { CardPress } from "./cardContent";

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

function inFlight(sent: MissingBulkVerb): CardPress {
  return { press: { kind: "inFlight", sent }, readSince: false };
}

function answered(sent: MissingBulkVerb, over: Partial<MissingSceneActionResult>): CardPress {
  return { press: { kind: "answered", sent, answer: missingActionResult(over) }, readSince: false };
}

function mountCard(
  over: Partial<MissingCardView> = {},
  props: {
    lastPress?: CardPress;
    onPress?: (verb: MissingBulkVerb, providerSceneId: string) => void;
    onPressAnyway?: (verb: MissingBulkVerb, providerSceneId: string) => void;
    onRemoveDownloads?: (providerSceneId: string) => void;
    onChooseRelease?: (providerSceneId: string) => void;
    selected?: boolean;
    setupReason?: string | null;
    inARun?: boolean;
  } = {},
) {
  const { container } = render(
    withQueryClient(
      createElement(
        CoveLinksContext,
        { value: true },
        createElement(MissingCard, {
          card: { ...SCENE, ...over },
          provider: "StashDB",
          selected: props.selected ?? false,
          selecting: false,
          onToggleSelect: () => undefined,
          lastPress: props.lastPress,
          inARun: props.inARun ?? false,
          onPress: (verb, scene) => props.onPress?.(verb, scene.providerSceneId),
          onPressAnyway: (verb, scene) => props.onPressAnyway?.(verb, scene.providerSceneId),
          onRemoveDownloads: (scene) => props.onRemoveDownloads?.(scene.providerSceneId),
          releasesOf: { kind: "studio", coveId: 7 },
          onChooseRelease: (scene) => props.onChooseRelease?.(scene.providerSceneId),
          canResume: true,
          canReviewDownloads: true,
          setupReason: props.setupReason ?? null,
        }),
      ),
    ),
  );
  return container;
}

function named(container: HTMLElement, name: string): HTMLButtonElement | null {
  return within(container).queryByRole<HTMLButtonElement>("button", { name });
}

/** In the order they stand on the card of a scene that is not monitored. */
const VERBS = [
  `Monitor ${TITLE} in Whisparr`,
  `Search for ${TITLE}`,
  `Exclude ${TITLE} in Whisparr`,
];

test("a scene in Whisparr's queue states its stage and progress in place of its state", () => {
  const container = mountCard({
    state: "monitored",
    downloads: [
      {
        stage: "downloading",
        percent: 45,
        reason: null,
        canBeRemoved: false,
        needsADecision: false,
      },
    ],
  });

  expect(within(container).queryByText("Downloading 45%")).not.toBeNull();
  expect(within(container).queryByText(STATE_MONITORED)).toBeNull();
});

test("a card says why its download is blocked, with the whole reason in reach", () => {
  const reason = "Failed to import movie due to permission issues.";
  const container = mountCard({
    state: "monitored",
    downloads: [
      { stage: "importBlocked", percent: null, reason, canBeRemoved: false, needsADecision: true },
    ],
  });

  const text = `Whisparr's reason: ${reason}`;
  expect(within(container).getByText(text).title).toBe(text);
});

// The cards of a row are equally high, so what stands under the controls moves them out of line.
test("a card's messages stand above its badge and controls", () => {
  const reason = "Failed to import movie due to permission issues.";
  const container = mountCard(
    {
      state: "monitored",
      downloads: [
        {
          stage: "importBlocked",
          percent: null,
          reason,
          canBeRemoved: false,
          needsADecision: true,
        },
      ],
    },
    { lastPress: answered("search", { refusal: refusal("libraryMayHaveScene") }) },
  );
  const card = within(container);
  const search = card.getByRole("button", { name: `Search for ${TITLE}` });

  for (const message of [
    card.getByText(`Whisparr's reason: ${reason}`),
    card.getByRole("status"),
    card.getByRole("button", { name: `Search anyway for ${TITLE}` }),
  ]) {
    expect(message.compareDocumentPosition(search)).toBe(Node.DOCUMENT_POSITION_FOLLOWING);
  }
});

test("each control is a glyph whose name and title say what it does to which scene", () => {
  const container = mountCard({ whisparrUrl: "http://whisparr.invalid/movie/1" });

  const footer = [
    ...VERBS.map((name) => within(container).getByRole("button", { name })),
    within(container).getByRole("link", { name: `Open ${TITLE} in Whisparr` }),
  ];
  expect(footer.map((control) => control.title)).toEqual([...VERBS, `Open ${TITLE} in Whisparr`]);
  expect(footer.map((control) => control.textContent)).toEqual(["", "", "", ""]);
});

test("a monitored scene offers Unmonitor in place of Monitor", async () => {
  const sent: string[][] = [];
  const container = mountCard({ state: "monitored" }, { onPress: (...press) => sent.push(press) });

  expect(named(container, `Monitor ${TITLE} in Whisparr`)).toBeNull();
  const unmonitor = within(container).getByRole("button", {
    name: `Unmonitor ${TITLE} in Whisparr`,
  });

  await userEvent.click(unmonitor);
  expect(sent).toEqual([["unmonitor", SCENE_ID]]);
});

test("an unmonitor in the air keeps its own control, waiting", () => {
  const container = mountCard({ state: "monitored" }, { lastPress: inFlight("unmonitor") });

  const waiting = within(container).getByRole("button", {
    name: `Unmonitor ${TITLE} in Whisparr. Waiting for Whisparr.`,
  });
  expect(waiting.getAttribute("aria-disabled")).toBe("true");
  expect(named(container, `Monitor ${TITLE} in Whisparr`)).toBeNull();
});

test("pressing a verb names this card's scene to it, and leaves the other unpressed", async () => {
  const sent: string[][] = [];
  const container = mountCard({}, { onPress: (...press) => sent.push(press) });

  const user = userEvent.setup();
  await user.click(within(container).getByRole("button", { name: `Monitor ${TITLE} in Whisparr` }));
  expect(sent).toEqual([["monitor", SCENE_ID]]);

  await user.click(within(container).getByRole("button", { name: `Search for ${TITLE}` }));
  expect(sent).toEqual([
    ["monitor", SCENE_ID],
    ["search", SCENE_ID],
  ]);
});

test("a verb whose request is in the air cannot be pressed again, and says why", async () => {
  const sent: string[][] = [];
  const container = mountCard(
    {},
    { lastPress: inFlight("monitor"), onPress: (...press) => sent.push(press) },
  );

  const waiting = within(container).getByRole("button", {
    name: `Monitor ${TITLE} in Whisparr. Waiting for Whisparr.`,
  });
  expect(waiting.getAttribute("aria-disabled")).toBe("true");

  await userEvent.click(waiting);
  expect(sent).toEqual([]);
});

test("every verb waits while a run is still working through the scene", () => {
  const container = mountCard({}, { inARun: true });

  for (const name of VERBS) {
    const control = within(container).getByRole("button", {
      name: `${name}. Waiting for Whisparr.`,
    });
    expect(control.getAttribute("aria-disabled"), name).toBe("true");
  }
});

test("every verb is unavailable while a setup check fails, and say why", async () => {
  const sent: string[][] = [];
  const reason =
    "Whisparr Sync setup is not finished. Fix the Scene folders check in Settings → Extensions → Whisparr Sync.";
  const container = mountCard(
    {},
    {
      setupReason: reason,
      onPress: (...press) => sent.push(press),
    },
  );

  for (const name of VERBS) {
    const control = within(container).getByRole("button", { name: `${name}. ${reason}` });
    expect(control.getAttribute("aria-disabled"), name).toBe("true");
    expect(control.title, name).toBe(`${name}. ${reason}`);
    await userEvent.click(control);
  }
  expect(sent).toEqual([]);
});

test("while Exclude is in the air the card says Working, and keeps its other verbs as they were", () => {
  const container = mountCard({ state: "monitored" }, { lastPress: inFlight("exclude") });

  expect(within(container).getByText("Working")).toBeDefined();
  expect(named(container, `Exclude ${TITLE} in Whisparr. Waiting for Whisparr.`)).not.toBeNull();
  expect(named(container, `Unmonitor ${TITLE} in Whisparr`)).not.toBeNull();
  expect(named(container, `Search for ${TITLE}`)).not.toBeNull();
});

test.each([
  [
    "that Whisparr has offers Remove exclusion and its page",
    "http://whisparr.invalid/movie/1",
    [`Open ${TITLE} in Whisparr`],
  ],
  ["that Whisparr does not have offers Remove exclusion alone", null, []],
])("an excluded scene %s", async (_, whisparrUrl, links) => {
  const sent: string[][] = [];
  const container = mountCard(
    { state: "excluded", whisparrUrl, sceneUrl: null },
    { onPress: (...press) => sent.push(press) },
  );
  const card = within(container);

  expect(card.getByText("Excluded")).toBeDefined();
  const [, ...verbs] = card.getAllByRole("button");
  expect(verbs.map((control) => control.title)).toEqual([
    `Remove exclusion of ${TITLE} in Whisparr`,
  ]);
  expect(card.queryAllByRole("link").map((link) => link.title)).toEqual(links);

  await userEvent.click(verbs[0]);
  expect(sent).toEqual([["removeExclusion", SCENE_ID]]);
});

test("the other verb is unaffected while one is in the air", async () => {
  const sent: string[][] = [];
  const container = mountCard(
    {},
    { lastPress: inFlight("monitor"), onPress: (...press) => sent.push(press) },
  );

  const search = within(container).getByRole("button", { name: `Search for ${TITLE}` });
  expect(search.getAttribute("aria-disabled")).toBeNull();

  await userEvent.click(search);
  expect(sent).toEqual([["search", SCENE_ID]]);
});

test("a card states what Whisparr has of its scene", () =>
  expect(within(mountCard({ state: "monitored" })).getByText(STATE_MONITORED)).toBeDefined());

test("a refusal that names the settings path is drawn as an error and links to the settings page", () => {
  const container = mountCard(
    {},
    { lastPress: answered("monitor", { refusal: refusal("noAgreedRootForThisEntity") }) },
  );

  const link = within(container).getByRole("link", {
    name: "Settings → Extensions → Whisparr Sync",
  });
  expect(link.getAttribute("href")).toBe("/settings/whisparr-sync");
  expect(link.parentElement?.textContent).toBe(
    'Cove does not know where this folder is in Whisparr. See "Library paths" in Settings → Extensions → Whisparr Sync.',
  );
  expect(link.closest("[role='status']")?.querySelector("svg")?.style.color).toBe(
    "var(--color-amber-400)",
  );
});

test.each([
  ["monitor", "Monitor anyway", `Monitor anyway ${TITLE} in Whisparr`, VERBS[0]],
  ["search", "Search anyway", `Search anyway for ${TITLE}`, VERBS[1]],
] as const)(
  "a stopped %s names the video, links to it and offers to go on",
  async (verb, drawn, name, control) => {
    const sent: string[][] = [];
    const container = mountCard(
      {},
      {
        lastPress: answered(verb, {
          state: "notAdded",
          refusal: refusal("libraryMayHaveScene"),
          ownedCopy: { videoId: 41, title: "Road camp" },
        }),
        onPressAnyway: (...press) => sent.push(press),
      },
    );
    const card = within(container);

    expect(card.getByRole("status").textContent).toBe(
      "You may already have this scene. Road camp has the same file fingerprint, but no StashDB ID.",
    );
    expect(card.getByText("Not added")).toBeDefined();
    expect(card.getByRole("link", { name: "Road camp" }).getAttribute("href")).toBe("/video/41");
    const goOn = card.getByRole("button", { name });
    expect(goOn.textContent).toBe(drawn);

    await userEvent.click(goOn);
    expect(sent).toEqual([[verb, SCENE_ID]]);
    // The control that was pressed leaves the card once the press is on its way.
    expect(document.activeElement).toBe(named(container, control));
  },
);

test("a stopped press over a video the caller may not see names none and links to none", () => {
  const container = mountCard(
    {},
    { lastPress: answered("monitor", { refusal: refusal("libraryMayHaveScene") }) },
  );

  expect(within(container).getByRole("status").textContent).toBe(
    "You may already have this scene. A video in your library has the same file fingerprint, but no StashDB ID.",
  );
  expect(within(container).queryByRole("link", { name: /video/i })).toBeNull();
  expect(named(container, `Monitor anyway ${TITLE} in Whisparr`)).not.toBeNull();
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
  expect(link.title).toBe(`Open ${TITLE} at StashDB`);
  // The mark that says the link leaves Cove.
  expect(link.querySelector("svg")).not.toBeNull();
});

test("a scene that is not released yet says so beside its date", () => {
  const upcoming = within(mountCard({ notReleasedYet: true }));
  expect(upcoming.getByText("Not released yet").previousSibling?.textContent).toBe("2024-03-01");

  expect(within(mountCard()).queryByText("Not released yet")).toBeNull();
});

// The title already leads there, so a screen reader would read the same address twice.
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
  expect(within(container).getByRole("heading", { name: TITLE }).querySelector("svg")).toBeNull();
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
    // A phone shows the first of the two and a wider screen the second.
    `Choose a release for ${TITLE}`,
    VERBS[0],
    VERBS[1],
    `Choose a release for ${TITLE}`,
    `Open ${TITLE} in Whisparr`,
    VERBS[2],
  ]);
});

const REMOVE = `Remove the download of ${TITLE}`;
const REMOVING: CardPress = {
  press: { kind: "inFlight", sent: "removeDownload" },
  readSince: false,
};
const BLOCKED = sceneDownload({
  stage: "importBlocked",
  percent: null,
  reason: "Not enough space",
  canBeRemoved: false,
  needsADecision: true,
});

test("the x beside the badge of a download asks before it removes it", async () => {
  const user = userEvent.setup();
  const removed = vi.fn<(id: string) => void>();
  const container = mountCard(
    { state: "monitored", downloads: [sceneDownload()] },
    { onRemoveDownloads: removed },
  );
  const badge = within(container).getByText("Downloading 45%");
  const remove = within(container).getByRole("button", { name: REMOVE });
  expect(badge.compareDocumentPosition(remove)).toBe(Node.DOCUMENT_POSITION_FOLLOWING);

  await user.click(remove);
  const dialog = screen.getByRole("dialog", { name: "Remove download" });
  expect(dialog.textContent).toContain(
    `${TITLE}\n\nWhisparr deletes the running downloads of this scene and all their files, including downloads you added yourself. If one of these files is a video in Cove, it is deleted too.\n\nWhisparr also stops monitoring the scene, so it does not download it again by itself.`,
  );
  await user.click(within(dialog).getByRole("button", { name: "Cancel" }));
  expect(removed).not.toHaveBeenCalled();

  await user.click(remove);
  await user.click(
    within(screen.getByRole("dialog")).getByRole("button", { name: "Remove download" }),
  );
  expect(removed.mock.calls).toEqual([[SCENE_ID]]);
});

test("Exclude asks about its own scene, and sends nothing before the answer", async () => {
  const user = userEvent.setup();
  const sent: string[][] = [];
  const container = mountCard({}, { onPress: (...press) => sent.push(press) });
  const exclude = within(container).getByRole("button", { name: `Exclude ${TITLE} in Whisparr` });

  await user.click(exclude);
  const dialog = screen.getByRole("dialog", { name: "Exclude 1 scene" });
  expect(dialog.textContent).toContain(
    `${TITLE}\n\nWhisparr stops monitoring this scene and does not add it again, even for a monitored studio or performer. No file is deleted.\n\nIt leaves this list.`,
  );
  await user.click(within(dialog).getByRole("button", { name: "Cancel" }));
  expect(screen.queryByRole("dialog")).toBeNull();
  expect(sent).toEqual([]);

  await user.click(exclude);
  await user.click(within(screen.getByRole("dialog")).getByRole("button", { name: "Exclude" }));
  expect(sent).toEqual([["exclude", SCENE_ID]]);
});

test("two downloads of a scene are one badge and one x", async () => {
  const container = mountCard({
    state: "unmonitored",
    downloads: [sceneDownload(), sceneDownload({ stage: "queued", percent: null })],
  });

  expect(within(container).getByText("2 downloads")).toBeDefined();
  await userEvent.click(within(container).getByRole("button", { name: REMOVE }));
  expect(screen.getByRole("dialog", { name: "Remove download" })).toBeDefined();
});

test("the badge names the download that runs, beside one that is finished", () => {
  const container = mountCard({ state: "monitored", downloads: [BLOCKED, sceneDownload()] });

  expect(within(container).getByText("Downloading 45%")).toBeDefined();
  expect(within(container).queryByText(/Not enough space/)).toBeNull();
});

test.each([
  ["only finished downloads", [BLOCKED], "Unable to import automatically"],
  [
    "an account that may not remove one",
    [sceneDownload({ canBeRemoved: false })],
    "Downloading 45%",
  ],
])("there is no x for %s", (_, downloads, badge) => {
  const container = mountCard({ state: "monitored", downloads });

  expect(within(container).getByText(badge)).toBeDefined();
  expect(within(container).queryByRole("button", { name: /^Remove/ })).toBeNull();
});

test("a card whose download is being removed works, and holds every other control", () => {
  const container = mountCard(
    { state: "monitored", downloads: [sceneDownload()], whisparrUrl: "http://whisparr:6969/m/1" },
    { lastPress: REMOVING },
  );

  expect(within(container).getByText("Working")).toBeDefined();
  const held = within(container)
    .getAllByRole("button")
    .filter((button) => button.getAttribute("aria-disabled") === "true");
  expect(held.map((button) => button.getAttribute("aria-label"))).toEqual(
    [
      REMOVE,
      `Unmonitor ${TITLE} in Whisparr`,
      `Search for ${TITLE}`,
      `Exclude ${TITLE} in Whisparr`,
    ].map((name) => `${name}. ${WAITING_FOR_WHISPARR}`),
  );
  expect(within(container).getByRole("link", { name: `Open ${TITLE} in Whisparr` })).toBeDefined();
});

// The answer to the search would take the place of the removal, and what it finds can be downloaded.
test("the x waits for the answer to a search of the same card", () => {
  const container = mountCard(
    { state: "monitored", downloads: [sceneDownload()] },
    { lastPress: inFlight("search") },
  );

  const waiting = within(container).getByRole("button", {
    name: `${REMOVE}. ${WAITING_FOR_WHISPARR}`,
  });
  expect(waiting.getAttribute("aria-disabled")).toBe("true");
  expect(within(container).getByText("Downloading 45%")).toBeDefined();
});

test("a removed download is gone from the card before the page is read again", () => {
  const container = mountCard(
    { state: "monitored", downloads: [sceneDownload()] },
    {
      lastPress: {
        press: { kind: "answered", sent: "removeDownload", answer: removalResult() },
        readSince: false,
      },
    },
  );

  expect(within(container).getByText("Unmonitored")).toBeDefined();
  expect(within(container).queryByText("Downloading 45%")).toBeNull();
  expect(within(container).getByRole("status").textContent).toBe(
    "Download removed. The scene is not monitored.",
  );
  expect(named(container, `Monitor ${TITLE} in Whisparr`)).not.toBeNull();
});

const CHOOSE = `Choose a release for ${TITLE}`;

test.each([
  ["a scene that Whisparr does not have", { state: "notAdded" }, true],
  ["a download that Whisparr could not import", { state: "monitored", downloads: [BLOCKED] }, true],
  ["an excluded scene", { state: "excluded" }, false],
  ["a download that can be removed", { state: "monitored", downloads: [sceneDownload()] }, false],
] as const)("%s can have its release chosen: %s", (_case, { ...over }, offered) => {
  const container = mountCard({
    ...over,
    downloads: "downloads" in over ? [...over.downloads] : [],
  });

  expect(within(container).queryAllByRole("button", { name: CHOOSE }).length > 0).toBe(offered);
});

test("Choose a release opens the releases of its own scene, and not while the setup is not finished", async () => {
  const user = userEvent.setup();
  const onChooseRelease = vi.fn();
  await user.click(
    within(mountCard({}, { onChooseRelease })).getAllByRole("button", { name: CHOOSE })[0],
  );
  expect(onChooseRelease).toHaveBeenCalledExactlyOnceWith(SCENE_ID);

  const reason = "The setup is not finished.";
  await user.click(
    within(mountCard({}, { onChooseRelease, setupReason: reason })).getAllByRole("button", {
      name: `${CHOOSE}. ${reason}`,
    })[0],
  );
  expect(onChooseRelease).toHaveBeenCalledTimes(1);
});
