// @vitest-environment jsdom
// The host's authenticated fetch and its shared primitives stand in, because each resolves only
// inside a consuming bundle.
import { afterEach, beforeEach, test, expect, vi } from "vitest";
import type { ReactNode } from "react";
import { cleanup, render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

// First, because the generated client it reaches binds the host module this file mocks.
import { callsTo, onRoute, resetHost } from "../common/lib/testHost";
import { onCardsChanged } from "../common/lib/cardsChanged";
import { createTestQueryClient, withQueryClient } from "../common/lib/testQueryClient";
import { jsonResponse } from "../common/lib/testResponses";
import * as copy from "../common/ui/copy";
import type { SceneActionResult, SceneDetailView } from "../wire";
import { WhisparrSceneTab } from "./WhisparrSceneTab";

interface Slotted {
  icon?: ReactNode;
  children?: ReactNode;
}

interface Pressable extends Slotted {
  disabled?: boolean;
  onClick?: () => void;
  variant?: string;
  fill?: boolean;
}

vi.mock("@cove-extensions/ui-shared", () => ({
  // Stand-ins drawing their own slots and nothing else, so what is asserted below is which slot
  // each value lands in.
  StatusPill: ({ icon, children }: Slotted) => (
    <span>
      {icon}
      {children}
    </span>
  ),
  StatusText: ({ children }: Slotted) => <span>{children}</span>,
  Spinner: () => <span>reading</span>,
  Button: ({ children, disabled, onClick, variant, fill }: Pressable) => (
    <button
      disabled={disabled}
      onClick={onClick}
      data-variant={variant}
      data-fill={fill === true ? "" : undefined}
    >
      {children}
    </button>
  ),
}));

vi.mock("@cove/runtime/api", () => import("../common/lib/testHost"));

beforeEach(() => {
  resetHost();
});

afterEach(cleanup);

function view(overrides: Partial<SceneDetailView> = {}): SceneDetailView {
  return {
    refusal: "none",
    excluded: false,
    present: true,
    monitored: true,
    qualityName: null,
    qualityProfileName: null,
    cutoffName: null,
    profileReadDidNotComplete: false,
    source: null,
    ...overrides,
  };
}

function answer(overrides: Partial<SceneActionResult> = {}): SceneActionResult {
  return { refusal: "none", searchIsWithWhisparr: false, ...overrides };
}

// A request that never settles, which is the frame under test.
const NEVER = () =>
  new Promise<Response>(() => {
    // intentionally never resolved
  });

async function mount(answered: SceneDetailView): Promise<void> {
  onRoute("GET", "scene/1", answered);
  render(withQueryClient(<WhisparrSceneTab entityId={1} />));
  await screen.findByText(copy.SCENE_HEADER_WHISPARR);
}

const labels = () => screen.queryAllByRole("term").map((label) => label.textContent);

const values = () => screen.queryAllByRole("definition").map((value) => value.textContent);

function control(name: string): HTMLButtonElement {
  return screen.getByRole<HTMLButtonElement>("button", { name });
}

test("a scene the instance named nothing for draws no fact rows at all", async () => {
  await mount(view());

  expect(labels()).toEqual([]);
  expect(values()).toEqual([]);
});

test("a scene the instance does not hold draws no fact rows and still states its state", async () => {
  await mount(view({ present: false, monitored: null }));

  expect(labels()).toEqual([]);
});

test("the instance's own names are drawn verbatim, with the full text reachable", async () => {
  await mount(
    view({
      qualityName: "WEBDL-1080p",
      qualityProfileName: "Any but the very worst thing an indexer ever listed",
      cutoffName: "WEBDL-1080p",
    }),
  );

  expect(labels()).toEqual([
    copy.SCENE_FACT_QUALITY,
    copy.SCENE_FACT_PROFILE,
    copy.SCENE_FACT_CUTOFF,
  ]);
  expect(values()).toEqual([
    "WEBDL-1080p",
    "Any but the very worst thing an indexer ever listed",
    "WEBDL-1080p",
  ]);

  // The value truncates, so the whole of it stays reachable in the title.
  const wide = screen.getAllByRole("definition")[1];
  expect(wide.className).toContain("truncate");
  expect(wide.getAttribute("title")).toBe("Any but the very worst thing an indexer ever listed");
});

test("a profile read that established nothing keeps the named fact and says so", async () => {
  await mount(view({ qualityName: "WEBDL-1080p", profileReadDidNotComplete: true }));

  expect(screen.getByText(copy.THE_STATUS_READ_DID_NOT_COMPLETE)).toBeTruthy();
  expect(labels()).toEqual([copy.SCENE_FACT_QUALITY]);
  expect(values()).toEqual(["WEBDL-1080p"]);
});

test("the four controls draw as bars, each announcing its own name", async () => {
  await mount(view({ present: false, monitored: null }));

  // A disabled control announces its own name and then its reason, so the two it stops carry both.
  const controls = screen.getAllByRole<HTMLButtonElement>("button");
  expect(controls.map((one) => one.textContent)).toEqual([
    copy.SCENE_ADD,
    copy.MONITOR_IN_WHISPARR + copy.SCENE_MONITOR_NEEDS_AN_ENTRY,
    copy.SCENE_SEARCH + copy.SCENE_SEARCH_NEEDS_AN_ENTRY,
    copy.SCENE_EXCLUDE,
  ]);

  // All four go through the wrapper that takes a nullable reason, and each fills its row.
  expect(controls.every((one) => one.parentElement?.matches("span.flex.w-full"))).toBe(true);
  expect(controls.every((one) => one.hasAttribute("data-fill"))).toBe(true);

  const monitor = controls[1];
  expect(monitor.disabled).toBe(true);
  expect(monitor.closest("span")?.getAttribute("title")).toBe(copy.SCENE_MONITOR_NEEDS_AN_ENTRY);
});

test.each([
  [
    "noIdentityInThisNamespace",
    "Cove has no StashDB link for this scene, and your Whisparr finds scenes only by StashDB. Link it to StashDB in Cove first.",
  ],
  [
    "severalIdentitiesInThisNamespace",
    "This scene has more than one StashDB link, naming different scenes. Keep the right one and remove the others, on its page in Cove.",
  ],
] as const)("a %s answer states its reason and draws no fact block", async (refusal, sentence) => {
  onRoute(
    "GET",
    "scene/1",
    view({
      refusal,
      present: null,
      monitored: null,
      source: "stashDb",
    }),
  );
  render(withQueryClient(<WhisparrSceneTab entityId={1} />));

  expect(await screen.findByText(sentence)).toBeTruthy();
  expect(labels()).toEqual([]);
});

test("a failed first read says so rather than drawing an empty scene", async () => {
  onRoute("GET", "scene/1", () => Promise.reject(new Error("nothing answered")));
  render(withQueryClient(<WhisparrSceneTab entityId={1} />));

  expect(await screen.findByText(copy.WHISPARR_STATUS_COULD_NOT_BE_READ)).toBeTruthy();
  expect(screen.queryByText(copy.SCENE_HEADER_WHISPARR)).toBeNull();
});

test("a verb holds every control until it is answered, then the scene is read back", async () => {
  const user = userEvent.setup();
  let settle: () => void = () => undefined;
  onRoute(
    "POST",
    "scene/1/search",
    () =>
      new Promise((resolve) => {
        settle = () => {
          resolve(jsonResponse(answer()));
        };
      }),
  );
  const changed: number[][] = [];
  const stop = onCardsChanged((_kind, coveIds) => changed.push([...coveIds]));
  try {
    await mount(view());

    await user.click(control(copy.SCENE_SEARCH));

    const held = screen.getAllByRole<HTMLButtonElement>("button");
    expect(held.every((one) => one.disabled)).toBe(true);
    expect(held.every((one) => one.textContent.endsWith(copy.WAITING_FOR_WHISPARR))).toBe(true);

    settle();

    await waitFor(() => {
      expect(callsTo("GET", "scene/1")).toHaveLength(2);
    });
    expect(control(copy.SCENE_SEARCH).disabled).toBe(false);
    expect(changed).toEqual([[1]]);
  } finally {
    stop();
  }
});

test.each([
  ["a refusal", () => jsonResponse(answer({ refusal: "instanceRefused" })), copy.INSTANCE_REFUSED],
  [
    "no answer at all",
    () => Promise.reject(new Error("nothing answered")),
    copy.ACTION_DID_NOT_REACH_WHISPARR,
  ],
])("a verb met with %s states that beneath the controls", async (_named, reply, sentence) => {
  const user = userEvent.setup();
  onRoute("POST", "scene/1/exclude", reply);
  await mount(view());

  await user.click(control(copy.SCENE_EXCLUDE));

  expect(await screen.findByText(sentence)).toBeTruthy();
  expect(control(copy.SCENE_EXCLUDE).disabled).toBe(false);
});

test("an add the instance cannot place is stated on screen, not only inside the control", async () => {
  const user = userEvent.setup();
  onRoute("POST", "scene/1/add", () =>
    jsonResponse(answer({ refusal: "noAgreedRootForThisEntity" })),
  );
  await mount(view({ present: false, monitored: null }));

  await user.click(control(copy.SCENE_ADD));

  const stated = await screen.findAllByText(copy.NO_AGREED_ROOT_FOR_THIS_ENTITY);
  expect(stated.filter((one) => one.closest("button") === null)).toHaveLength(1);
});

test("a confirmed search is stated only until the next verb starts", async () => {
  const user = userEvent.setup();
  onRoute("POST", "scene/1/search", () => jsonResponse(answer({ searchIsWithWhisparr: true })));
  onRoute("POST", "scene/1/exclude", NEVER);
  await mount(view());

  await user.click(control(copy.SCENE_SEARCH));
  expect(await screen.findByText(copy.SCENE_SEARCH_IS_WITH_WHISPARR)).toBeTruthy();

  await waitFor(() => {
    expect(control(copy.SCENE_EXCLUDE).disabled).toBe(false);
  });
  await user.click(control(copy.SCENE_EXCLUDE));

  expect(screen.queryByText(copy.SCENE_SEARCH_IS_WITH_WHISPARR)).toBeNull();
});

test("a failed read back keeps the facts it had and says the read did not complete", async () => {
  const user = userEvent.setup();
  onRoute("POST", "scene/1/search", () => jsonResponse(answer()));
  await mount(view({ qualityName: "WEBDL-1080p" }));

  onRoute("GET", "scene/1", () => Promise.reject(new Error("nothing answered")));
  await user.click(control(copy.SCENE_SEARCH));

  expect(await screen.findByText(copy.THE_STATUS_READ_DID_NOT_COMPLETE)).toBeTruthy();
  expect(values()).toEqual(["WEBDL-1080p"]);
});

// The host keeps this tab across a navigation between two video pages, so a verb started on the
// first can settle after the second has mounted.
test("a verb settling for a video no longer on screen changes nothing on the one that is", async () => {
  const user = userEvent.setup();
  let settle: () => void = () => undefined;
  onRoute(
    "POST",
    "scene/1/exclude",
    () =>
      new Promise((resolve) => {
        settle = () => {
          resolve(jsonResponse(answer({ refusal: "instanceRefused" })));
        };
      }),
  );
  onRoute("GET", "scene/2", view());
  const client = createTestQueryClient();
  onRoute("GET", "scene/1", view());
  const { rerender } = render(withQueryClient(<WhisparrSceneTab entityId={1} />, client));
  await user.click(await screen.findByRole("button", { name: copy.SCENE_EXCLUDE }));

  rerender(withQueryClient(<WhisparrSceneTab entityId={2} />, client));
  await waitFor(() => {
    expect(control(copy.SCENE_EXCLUDE).disabled).toBe(false);
  });

  // The first video's answer is announced to the cards, which is how its settling is observed.
  const changed: number[][] = [];
  const stop = onCardsChanged((_kind, coveIds) => changed.push([...coveIds]));
  try {
    settle();
    await waitFor(() => {
      expect(changed).toEqual([[1]]);
    });
  } finally {
    stop();
  }

  expect(screen.queryByText(copy.INSTANCE_REFUSED)).toBeNull();
  expect(control(copy.SCENE_EXCLUDE).disabled).toBe(false);
});
