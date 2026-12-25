// @vitest-environment jsdom
import { afterEach, beforeEach, test, expect, vi } from "vitest";
import { act, cleanup, render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

// First, because the generated client it reaches binds the host module this file mocks.
import { callsTo, hostCalls, jsonResponse, onRoute, resetHost } from "../common/lib/testHost";
import { onCardsChanged } from "../common/lib/cardsChanged";
import { createTestQueryClient, withQueryClient } from "../common/lib/testQueryClient";
import {
  answerSetup,
  answerSetupReadAgain,
  createSetupQueryClient,
  setupFailing,
} from "../common/lib/testSetup";
import * as copy from "../common/ui/copy";
import { STATE_VOCABULARY } from "../common/ui/stateVocabularyLogic";
import type { SceneActionResult, SceneDetailView } from "../wire";
import { WhisparrSceneTab } from "./WhisparrSceneTab";

vi.mock("@cove/runtime/api", () => import("../common/lib/testHost"));

beforeEach(() => {
  resetHost();
});

afterEach(cleanup);

function view(overrides: Partial<SceneDetailView> = {}): SceneDetailView {
  return {
    refusal: "none",
    state: "monitored",
    qualityName: null,
    qualityProfileName: null,
    cutoffName: null,
    profileReadDidNotComplete: false,
    source: null,
    coveFileNotInWhisparr: false,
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

async function mount(answered: SceneDetailView, setup = createSetupQueryClient()): Promise<void> {
  onRoute("GET", "scene/1", answered);
  render(withQueryClient(<WhisparrSceneTab entityId={1} />, setup));
  await screen.findByText(STATE_VOCABULARY[answered.state].label);
}

const SCENE_NOT_READ = copy.statusNotRead("scene");

const labels = () => screen.queryAllByRole("term").map((label) => label.textContent);

const values = () => screen.queryAllByRole("definition").map((value) => value.textContent);

function control(name: string): HTMLButtonElement {
  return screen.getByRole<HTMLButtonElement>("button", { name });
}

test("a scene Whisparr has with no file and nothing named draws only the file row", async () => {
  await mount(view());

  expect(labels()).toEqual([copy.SCENE_FACT_FILE]);
  expect(values()).toEqual([copy.SCENE_FILE_NOT_IN_WHISPARR]);
});

test("a scene the instance does not hold draws no fact rows and still states its state", async () => {
  await mount(view({ state: "notAdded" }));

  expect(labels()).toEqual([]);
});

test("the scene's page in Whisparr is a link that opens in a new tab", async () => {
  await mount(view({ whisparrUrl: "http://whisparr:6969/movie/41" }));

  const link = screen.getByRole("link", { name: "Open in Whisparr" });
  expect(link.getAttribute("href")).toBe("http://whisparr:6969/movie/41");
  expect(link.getAttribute("target")).toBe("_blank");
  expect(link.getAttribute("rel")).toBe("noreferrer");
});

test("a scene the server names no Whisparr page for draws no link to one", async () => {
  await mount(view({ state: "notAdded", whisparrUrl: null }));

  expect(screen.queryByRole("link", { name: "Open in Whisparr" })).toBeNull();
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
    copy.SCENE_FACT_FILE,
    copy.SCENE_FACT_QUALITY,
    copy.SCENE_FACT_PROFILE,
    copy.SCENE_FACT_CUTOFF,
  ]);
  expect(values()).toEqual([
    copy.SCENE_FILE_IN_WHISPARR,
    "WEBDL-1080p",
    "Any but the very worst thing an indexer ever listed",
    "WEBDL-1080p",
  ]);

  // The value truncates, so the whole of it stays reachable in the title.
  const wide = screen.getAllByRole("definition")[2];
  expect(wide.className).toContain("truncate");
  expect(wide.getAttribute("title")).toBe("Any but the very worst thing an indexer ever listed");
});

test.each([
  [{ stage: "downloading", percent: 45 }, "Downloading 45%"],
  [{ stage: "queued", percent: null }, "Queued"],
  [{ stage: "waitingToImport", percent: null }, "Waiting to import"],
] as const)(
  "a scene in Whisparr's queue draws a download row reading %j",
  async (download, line) => {
    await mount(view({ download }));

    expect(labels()).toEqual([copy.SCENE_FACT_FILE, copy.SCENE_FACT_DOWNLOAD]);
    expect(values()).toEqual([copy.SCENE_FILE_NOT_IN_WHISPARR, line]);
  },
);

test("a profile read that established nothing keeps the named fact and says so", async () => {
  await mount(view({ qualityName: "WEBDL-1080p", profileReadDidNotComplete: true }));

  expect(screen.getByText(copy.SCENE_PROFILE_NOT_READ)).toBeTruthy();
  expect(screen.getByRole("button", { name: "Try again" })).toBeTruthy();
  expect(labels()).toEqual([copy.SCENE_FACT_FILE, copy.SCENE_FACT_QUALITY]);
  expect(values()).toEqual([copy.SCENE_FILE_IN_WHISPARR, "WEBDL-1080p"]);
});

test("a scene with more than one thing to read again offers one Try again", async () => {
  await mount(view({ state: "statusUnknown", profileReadDidNotComplete: true }));

  expect(screen.getAllByRole("button", { name: "Try again" })).toHaveLength(1);
});

test("the four controls draw as bars, each announcing its own name", async () => {
  await mount(view({ state: "notAdded" }));

  // A disabled control announces its own name and then its reason, so the two it stops carry both.
  const controls = screen.getAllByRole<HTMLButtonElement>("button");
  expect(controls.map((one) => one.getAttribute("aria-label") ?? one.textContent)).toEqual([
    copy.VERB_LABEL.add,
    `${copy.VERB_LABEL.monitor}. ${copy.SCENE_NEEDS_AN_ENTRY}`,
    `${copy.VERB_LABEL.search}. ${copy.SCENE_NEEDS_AN_ENTRY}`,
    copy.VERB_LABEL.exclude,
  ]);
  // The reason the two share is also drawn once, where a reader sees it without hovering.
  expect(screen.getByRole("note").textContent).toBe(copy.SCENE_NEEDS_AN_ENTRY);

  expect(controls.every((one) => one.classList.contains("w-full"))).toBe(true);

  const monitor = controls[1];
  expect(monitor.getAttribute("aria-disabled")).toBe("true");
  expect(monitor.getAttribute("title")).toBe(
    `${copy.VERB_LABEL.monitor}. ${copy.SCENE_NEEDS_AN_ENTRY}`,
  );
});

test.each([
  [
    "noIdentityInThisNamespace",
    'Cove has no StashDB ID for this scene. Whisparr finds scenes only by StashDB ID. Add the StashDB ID under "Remote IDs" on the video\'s Edit tab.',
  ],
  [
    "severalIdentitiesInThisNamespace",
    'This scene has more than one StashDB ID. Remove the wrong ones under "Remote IDs" on the video\'s Edit tab.',
  ],
] as const)("a %s answer states its reason and draws no fact block", async (refusal, sentence) => {
  onRoute(
    "GET",
    "scene/1",
    view({
      refusal,
      state: "statusUnknown",
      source: "stashDb",
    }),
  );
  render(withQueryClient(<WhisparrSceneTab entityId={1} />, createSetupQueryClient()));

  expect(await screen.findByText(sentence)).toBeTruthy();
  expect(labels()).toEqual([]);
});

const FILE_WARNING =
  "Whisparr has no file for this scene, but Cove has one. Whisparr downloads the scene when your indexers offer it. Select Link my file to stop this.";

const LINK_RESULT = "1 given a folder of their own, 1 linked, 1 recorded by Whisparr, 0 refused.";

// The run completes at once, and the read made as it ends still finds no file, because Whisparr
// has not yet run its import. Answers when the run was reported ended.
async function linkBeforeWhisparrImports(): Promise<number> {
  let runEndedAt = 0;
  onRoute("POST", "scene/1/link-file", () =>
    jsonResponse({ jobId: "job-1", refusal: "none" }, 202),
  );
  onRoute("GET", "job-status/job-1", () => {
    runEndedAt = Date.now();
    return jsonResponse({
      id: "job-1",
      status: "completed",
      progress: 1,
      subTask: null,
      error: null,
      summary: LINK_RESULT,
      entitiesTotal: null,
      entitiesApplied: null,
      entitiesRefused: null,
      entitiesPassedOver: null,
    });
  });
  await mount(view({ coveFileNotInWhisparr: true }));
  expect(screen.getByText(FILE_WARNING)).toBeTruthy();

  await userEvent.setup().click(control("Link my file"));

  expect(await screen.findByText(LINK_RESULT)).toBeTruthy();
  await waitFor(() => {
    expect(callsTo("GET", "scene/1")).toHaveLength(2);
  });
  expect(screen.getByText(FILE_WARNING)).toBeTruthy();
  return runEndedAt;
}

test("the scene is read again when the run's end cannot be read", async () => {
  onRoute("POST", "scene/1/link-file", () =>
    jsonResponse({ jobId: "job-1", refusal: "none" }, 202),
  );
  onRoute("GET", "job-status/job-1", () => jsonResponse(null, 404));
  await mount(view({ coveFileNotInWhisparr: true }));
  onRoute("GET", "scene/1", view());

  await userEvent.setup().click(control("Link my file"));

  await waitFor(() => {
    expect(screen.queryByText(FILE_WARNING)).toBeNull();
  });
});

test("a file Whisparr lacks is warned of, linked, and read again until Whisparr records it", async () => {
  vi.useFakeTimers({ shouldAdvanceTime: true });
  try {
    await linkBeforeWhisparrImports();

    onRoute("GET", "scene/1", view());
    await act(() => vi.advanceTimersByTimeAsync(2_000));

    await waitFor(() => {
      expect(screen.queryByText(FILE_WARNING)).toBeNull();
    });
    expect(screen.queryByRole("button", { name: "Link my file" })).toBeNull();
    expect(screen.getByText(LINK_RESULT)).toBeTruthy();

    const reads = callsTo("GET", "scene/1").length;
    await act(() => vi.advanceTimersByTimeAsync(30_000));
    expect(callsTo("GET", "scene/1")).toHaveLength(reads);
  } finally {
    vi.useRealTimers();
  }
});

test("a read that does not reach Whisparr while it imports is followed by one that finds the file", async () => {
  vi.useFakeTimers({ shouldAdvanceTime: true });
  try {
    await linkBeforeWhisparrImports();

    onRoute(
      "GET",
      "scene/1",
      view({
        refusal: "didNotReachWhisparr",
        state: "statusUnknown",
        coveFileNotInWhisparr: false,
      }),
    );
    await act(() => vi.advanceTimersByTimeAsync(2_000));
    expect(await screen.findByText(copy.COULD_NOT_REACH_WHISPARR)).toBeTruthy();

    onRoute("GET", "scene/1", view());
    await act(() => vi.advanceTimersByTimeAsync(2_000));

    expect(await screen.findByText(LINK_RESULT)).toBeTruthy();
    expect(screen.queryByText(FILE_WARNING)).toBeNull();
  } finally {
    vi.useRealTimers();
  }
});

test("a file Whisparr never records is read again for two minutes after the run, then left", async () => {
  vi.useFakeTimers({ shouldAdvanceTime: true });
  try {
    const runEndedAt = await linkBeforeWhisparrImports();
    let lastReadAfterMs = 0;
    onRoute("GET", "scene/1", () => {
      lastReadAfterMs = Date.now() - runEndedAt;
      return jsonResponse(view({ coveFileNotInWhisparr: true }));
    });

    await act(() => vi.advanceTimersByTimeAsync(180_000));

    // The reads are two seconds apart, so the last one inside the two minutes falls in this span.
    expect(lastReadAfterMs).toBeGreaterThan(118_000);
    expect(lastReadAfterMs).toBeLessThanOrEqual(120_000);
    expect(screen.getByText(FILE_WARNING)).toBeTruthy();
  } finally {
    vi.useRealTimers();
  }
});

test("a failed first read keeps the heading, says so with the unknown chip, and reads again on Try again", async () => {
  onRoute("GET", "scene/1", () => Promise.reject(new Error("nothing answered")));
  render(withQueryClient(<WhisparrSceneTab entityId={1} />, createSetupQueryClient()));

  expect(await screen.findByText(SCENE_NOT_READ)).toBeTruthy();
  expect(screen.getByRole("heading", { name: copy.WHISPARR_LOGO_NAME })).toBeTruthy();
  expect(screen.getByText(copy.STATE_STATUS_UNKNOWN)).toBeTruthy();

  onRoute("GET", "scene/1", view());
  await userEvent.setup().click(control("Try again"));

  expect(await screen.findByText(copy.STATE_MONITORED)).toBeTruthy();
  expect(screen.queryByText(SCENE_NOT_READ)).toBeNull();
});

// Reading again needs the same permission the refused read needed, so it would be refused too.
const NEEDS_VIDEOS_VIEW =
  "Your Cove account cannot read Whisparr status. It needs the Videos view permission.";

test("a first read refused for want of the Videos view permission says so and offers nothing to press", async () => {
  onRoute("GET", "scene/1", () => jsonResponse({ title: "Forbidden", status: 403 }, 403));
  render(withQueryClient(<WhisparrSceneTab entityId={1} />, createSetupQueryClient()));

  expect((await screen.findByRole("note")).textContent).toBe(NEEDS_VIDEOS_VIEW);
  expect(screen.queryAllByRole("button")).toEqual([]);
});

test("a setup read refused for want of the Videos view permission says so and is not read again", async () => {
  vi.useFakeTimers({ shouldAdvanceTime: true });
  try {
    onRoute("GET", "setup", () => jsonResponse({ title: "Forbidden", status: 403 }, 403));
    await mount(view(), createTestQueryClient());

    expect((await screen.findByRole("note")).textContent).toBe(
      "Your Cove account cannot read the Whisparr Sync setup. It needs the Videos view permission.",
    );
    await act(() => vi.advanceTimersByTimeAsync(60_000));
    expect(callsTo("GET", "setup")).toHaveLength(1);
  } finally {
    vi.useRealTimers();
  }
});

test("a read back refused for want of the Videos view permission keeps the facts and offers no Try again", async () => {
  const user = userEvent.setup();
  onRoute("POST", "scene/1/search", () => jsonResponse(answer()));
  await mount(view({ qualityName: "WEBDL-1080p" }));

  onRoute("GET", "scene/1", () => jsonResponse({ title: "Forbidden", status: 403 }, 403));
  await user.click(control(copy.VERB_LABEL.search));

  expect(await screen.findByText(`${copy.READ_IS_STALE} ${NEEDS_VIDEOS_VIEW}`)).toBeTruthy();
  expect(values()).toEqual([copy.SCENE_FILE_IN_WHISPARR, "WEBDL-1080p"]);
  expect(screen.queryByRole("button", { name: "Try again" })).toBeNull();
});

test("a scene whose status could not be read says so over its controls and offers Try again", async () => {
  const user = userEvent.setup();
  answerSetup();
  await mount(view({ state: "statusUnknown" }));

  expect(screen.getByRole("note").textContent).toBe(SCENE_NOT_READ);

  onRoute("GET", "scene/1", view());
  await user.click(screen.getByRole("button", { name: "Try again" }));

  await waitFor(() => {
    expect(screen.queryByRole("note")).toBeNull();
  });
  expect(callsTo("GET", "scene/1")).toHaveLength(2);
});

// While the server holds a setup reading that found Whisparr unreachable, it answers every read
// from it and sends nothing to Whisparr.
test("a read that did not reach Whisparr offers Try again, which reads the setup again and then the scene", async () => {
  answerSetupReadAgain();
  onRoute("GET", "scene/1", view({ refusal: "didNotReachWhisparr", state: "statusUnknown" }));
  render(withQueryClient(<WhisparrSceneTab entityId={1} />, createSetupQueryClient()));
  expect((await screen.findByRole("note")).textContent).toBe(copy.COULD_NOT_REACH_WHISPARR);

  onRoute("GET", "scene/1", view());
  await userEvent.setup().click(control("Try again"));

  expect(await screen.findByRole("button", { name: copy.VERB_LABEL.exclude })).toBeTruthy();
  expect(screen.queryByRole("button", { name: "Try again" })).toBeNull();
  expect(hostCalls.map((call) => `${call.method} ${call.route}`)).toEqual([
    "GET scene/1",
    "POST setup/read-again",
    "GET scene/1",
  ]);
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

    await user.click(control(copy.VERB_LABEL.search));

    const held = screen.getAllByRole<HTMLButtonElement>("button");
    expect(held.every((one) => one.getAttribute("aria-disabled") === "true")).toBe(true);
    expect(
      held.every((one) => one.getAttribute("aria-label")?.endsWith(copy.WAITING_FOR_WHISPARR)),
    ).toBe(true);
    expect(
      screen
        .getAllByText(copy.WAITING_FOR_WHISPARR)
        .filter((line) => line.closest("button") === null),
    ).toHaveLength(1);

    settle();

    await waitFor(() => {
      expect(callsTo("GET", "scene/1")).toHaveLength(2);
    });
    expect(control(copy.VERB_LABEL.search).getAttribute("aria-disabled")).toBeNull();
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

  await user.click(control(copy.VERB_LABEL.exclude));

  expect((await screen.findByText(sentence)).closest("[role='status']")).not.toBeNull();
  expect(control(copy.VERB_LABEL.exclude).getAttribute("aria-disabled")).toBeNull();
});

test("an add the instance cannot place is stated on screen with the settings path as a link", async () => {
  const user = userEvent.setup();
  onRoute("POST", "scene/1/add", () =>
    jsonResponse(answer({ refusal: "noAgreedRootForThisEntity" })),
  );
  await mount(view({ state: "notAdded" }));

  await user.click(control(copy.VERB_LABEL.add));

  const link = await screen.findByRole("link", { name: "Settings → Extensions → Whisparr Sync" });
  expect(link.getAttribute("href")).toBe("/settings/whisparr-sync");
  expect(link.closest("button")).toBeNull();
  expect(link.parentElement?.textContent).toBe(
    'Cove does not know this folder\'s path in Whisparr. Enter it under "Folder paths in Whisparr" in Settings → Extensions → Whisparr Sync.',
  );
});

test.each([
  [true, 1],
  [false, 0],
])(
  "a refused add links the settings path only for an account that can open settings (%s)",
  async (canOpenSettings, links) => {
    const user = userEvent.setup();
    onRoute("POST", "scene/1/add", () =>
      jsonResponse(answer({ refusal: "noAgreedRootForThisEntity" })),
    );
    await mount(
      view({ state: "notAdded" }),
      createSetupQueryClient(undefined, { canChangeWhisparr: true, canOpenSettings }),
    );

    await user.click(control(copy.VERB_LABEL.add));

    const sentence =
      'Cove does not know this folder\'s path in Whisparr. Enter it under "Folder paths in Whisparr" in Settings → Extensions → Whisparr Sync.';
    expect(
      await screen.findByText(
        (_, element) =>
          element?.getAttribute("role") === "status" && element.textContent === sentence,
      ),
    ).toBeDefined();
    expect(
      screen.queryAllByRole("link", { name: "Settings → Extensions → Whisparr Sync" }),
    ).toHaveLength(links);
  },
);

test("a confirmed search is stated only until the next verb starts", async () => {
  const user = userEvent.setup();
  onRoute("POST", "scene/1/search", () => jsonResponse(answer({ searchIsWithWhisparr: true })));
  onRoute("POST", "scene/1/exclude", NEVER);
  await mount(view());

  await user.click(control(copy.VERB_LABEL.search));
  expect(await screen.findByText(copy.SCENE_SEARCH_IS_WITH_WHISPARR)).toBeTruthy();

  await waitFor(() => {
    expect(control(copy.VERB_LABEL.exclude).getAttribute("aria-disabled")).toBeNull();
  });
  await user.click(control(copy.VERB_LABEL.exclude));

  expect(screen.queryByText(copy.SCENE_SEARCH_IS_WITH_WHISPARR)).toBeNull();
});

test("a failed read back keeps the facts it had and says the read did not complete", async () => {
  const user = userEvent.setup();
  onRoute("POST", "scene/1/search", () => jsonResponse(answer()));
  await mount(view({ qualityName: "WEBDL-1080p" }));

  onRoute("GET", "scene/1", () => Promise.reject(new Error("nothing answered")));
  await user.click(control(copy.VERB_LABEL.search));

  expect(await screen.findByText(copy.READ_IS_STALE)).toBeTruthy();
  expect(values()).toEqual([copy.SCENE_FILE_IN_WHISPARR, "WEBDL-1080p"]);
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
  const client = createSetupQueryClient();
  onRoute("GET", "scene/1", view());
  const { rerender } = render(withQueryClient(<WhisparrSceneTab entityId={1} />, client));
  await user.click(await screen.findByRole("button", { name: copy.VERB_LABEL.exclude }));

  rerender(withQueryClient(<WhisparrSceneTab entityId={2} />, client));
  await waitFor(() => {
    expect(control(copy.VERB_LABEL.exclude).getAttribute("aria-disabled")).toBeNull();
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
  expect(control(copy.VERB_LABEL.exclude).getAttribute("aria-disabled")).toBeNull();
});

test("a failed setup check disables all four controls and states its reason once", async () => {
  const user = userEvent.setup();
  const failing = setupFailing({
    kind: "renaming",
    subject: null,
    reason: "renameFoldersOn",
    agreement: null,
  });
  await mount(view({ state: "notAdded" }), createSetupQueryClient(failing));

  const reason =
    "Whisparr Sync setup is not finished. The File renaming check failed. Finish it in Settings → Extensions → Whisparr Sync.";
  const buttons = screen.getAllByRole<HTMLButtonElement>("button");
  expect(buttons).toHaveLength(4);
  for (const button of buttons) {
    expect(button.getAttribute("aria-disabled"), button.textContent).toBe("true");
  }
  expect(screen.getByRole("note").textContent).toBe(reason);

  await user.click(buttons[0]);
  expect(callsTo("POST", "scene/1/add")).toEqual([]);
});

test.each([
  [true, 1],
  [false, 0],
])(
  "a failed setup check links the settings path only for an account that can open settings (%s)",
  async (canOpenSettings, links) => {
    const failing = setupFailing({
      kind: "renaming",
      subject: null,
      reason: "renameFoldersOn",
      agreement: null,
    });
    await mount(
      view({ state: "notAdded" }),
      createSetupQueryClient(failing, { canChangeWhisparr: true, canOpenSettings }),
    );

    expect(screen.getByRole("note").textContent).toBe(
      "Whisparr Sync setup is not finished. The File renaming check failed. Finish it in Settings → Extensions → Whisparr Sync.",
    );
    expect(
      screen.queryAllByRole("link", { name: "Settings → Extensions → Whisparr Sync" }),
    ).toHaveLength(links);
  },
);

// The setup was ready when the tab read it and a check failed before the press reached the server.
test("a press refused for the setup reads it again and states the failed check, not a retry", async () => {
  const user = userEvent.setup();
  const failing = setupFailing({
    kind: "renaming",
    subject: null,
    reason: "renameFoldersOn",
    agreement: null,
  });
  onRoute("GET", "setup", failing);
  onRoute("POST", "scene/1/exclude", () =>
    Promise.resolve(
      new Response(
        JSON.stringify({
          type: "urn:cove:extension:error:SETUP_INCOMPLETE",
          title: "Conflict",
          status: 409,
          detail:
            "Nothing was changed. Whisparr Sync setup is not finished. The File renaming check failed. Finish it in Settings → Extensions → Whisparr Sync.",
          code: "SETUP_INCOMPLETE",
        }),
        { status: 409, headers: { "Content-Type": "application/problem+json" } },
      ),
    ),
  );
  await mount(view());

  await user.click(control(copy.VERB_LABEL.exclude));

  expect((await screen.findByRole("note")).textContent).toBe(
    "Whisparr Sync setup is not finished. The File renaming check failed. Finish it in Settings → Extensions → Whisparr Sync.",
  );
  expect(screen.queryByText(copy.ACTION_DID_NOT_REACH_WHISPARR)).toBeNull();
  for (const button of screen.getAllByRole<HTMLButtonElement>("button")) {
    expect(button.getAttribute("aria-disabled"), button.textContent).toBe("true");
  }
});

const NEEDS_CONFIGURE =
  "Your Cove account cannot change Whisparr. It needs permission to configure extensions.";

test("an account that cannot configure extensions finds all four controls unavailable, saying why", async () => {
  const user = userEvent.setup();
  await mount(
    view({ state: "notAdded" }),
    createSetupQueryClient(undefined, { canChangeWhisparr: false, canOpenSettings: false }),
  );

  const buttons = screen.getAllByRole<HTMLButtonElement>("button");
  expect(buttons).toHaveLength(4);
  for (const button of buttons) {
    expect(button.getAttribute("aria-disabled"), button.textContent).toBe("true");
  }
  expect(screen.getByRole("note").textContent).toBe(NEEDS_CONFIGURE);

  await user.click(buttons[0]);
  expect(callsTo("POST", "scene/1/add")).toEqual([]);
});

test("a press refused for want of a permission names it, not a retry", async () => {
  const user = userEvent.setup();
  onRoute("GET", "access", { canChangeWhisparr: false, canOpenSettings: false });
  onRoute("POST", "scene/1/exclude", () =>
    jsonResponse({ code: "FORBIDDEN", missing: ["extensions.configure"] }, 403),
  );
  await mount(view());

  await user.click(control(copy.VERB_LABEL.exclude));

  expect((await screen.findByRole("note")).textContent).toBe(NEEDS_CONFIGURE);
  expect(screen.queryByText(copy.ACTION_DID_NOT_REACH_WHISPARR)).toBeNull();
  for (const button of screen.getAllByRole<HTMLButtonElement>("button")) {
    expect(button.getAttribute("aria-disabled"), button.textContent).toBe("true");
  }
});

test.each([
  [
    "monitored",
    "Whisparr has no file for this scene, but Cove has one. Whisparr downloads the scene when your indexers offer it.",
  ],
  ["unmonitored", "Whisparr has no file for this scene, but Cove has one."],
] as const)(
  "an account that cannot press Link my file on a %s scene is not told to select it",
  async (state, warning) => {
    await mount(
      view({ state, coveFileNotInWhisparr: true }),
      createSetupQueryClient(undefined, { canChangeWhisparr: false, canOpenSettings: false }),
    );

    expect(screen.getAllByRole("note").map((note) => note.textContent)).toEqual([
      NEEDS_CONFIGURE,
      warning,
    ]);
    expect(control(`Link my file. ${NEEDS_CONFIGURE}`).getAttribute("aria-disabled")).toBe("true");
  },
);
