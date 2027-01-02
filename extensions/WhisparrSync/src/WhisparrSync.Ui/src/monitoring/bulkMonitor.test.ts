// @vitest-environment jsdom
import { test, expect, afterEach, beforeEach, vi } from "vitest";
import { act, renderHook, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { callsTo, type HostCall, hostCalls, neverAnswers, onRoute } from "../common/lib/testHost";
import { FULL_ACCESS, jobStatus, SCENE_COUNT, SETUP_READY } from "../common/lib/testAnswers";
import {
  answerDialog,
  chooseRow,
  closeSelectionPanel,
  pressSelectionButton,
  resultOverSelection,
  runToEnd,
  statedBox,
} from "../common/lib/testSelection";
import { useSelectionResult } from "../common/lib/selectionResultStore";
import { answerSetup } from "../common/lib/testSetup";
import { choicePanel } from "../common/ui/testChoicePanel";
import { outcomeOf, type FollowedJob } from "../common/lib/run";
import type { SceneCountView } from "../wire";
import { monitorSelected } from "./bulkMonitor";
import { ACTION_SEARCH_ALL_MONITORED } from "./monitoringCopy";
import {
  BULK_CLOSE,
  SCOPE_ALL_SCENES,
  SCOPE_FUTURE_SCENES,
  SETUP_IS_BEING_CHECKED,
  VERB_LABEL,
} from "../common/ui/copy";

const SETUP = "setup";
const BULK = "entities/bulk-monitor";

function posts(): HostCall[] {
  return callsTo("POST", BULK);
}

const UNMONITOR = "Unmonitor";

function labels(): string[] {
  return screen.getAllByRole("menuitem").map((row) => row.textContent);
}

async function leave(): Promise<void> {
  await screen.findByRole("menuitem", { name: UNMONITOR });
  await userEvent.keyboard("{Escape}");
}

const open = (entityType: string, entityIds: number[]) =>
  pressSelectionButton(monitorSelected, entityType, entityIds);

// A run an earlier test started is still followed. It states its result only on the page it was
// started from, and on a shared id it would read this test's status.
let testIndex = 0;
let jobId = "";
const jobStatusRoute = (): `/api/jobs/${string}` => `/api/jobs/${jobId}`;

beforeEach(() => {
  testIndex++;
  jobId = `job-${testIndex}`;
  window.history.pushState(null, "", `/studios-${String(testIndex)}`);
  onRoute("GET", "access", FULL_ACCESS);
  onRoute("POST", BULK, () => ({ jobId }));
  onRoute("GET", jobStatusRoute(), jobStatus("completed"));
});

afterEach(async () => {
  vi.useRealTimers();
  await closeSelectionPanel();
});

test("the read asks for the setup and names no entity in the selection", async () => {
  answerSetup(SETUP_READY);

  const { running } = await open("studios", [7, 8, 9]);
  await leave();
  await running;

  expect(callsTo("GET", SETUP)).toMatchObject([{ body: undefined }]);
  expect(hostCalls.filter((call) => call.route.startsWith("entity/"))).toEqual([]);
});

test("the panel opens at once with rows that cannot be pressed until the setup check answers", async () => {
  onRoute("GET", SETUP, neverAnswers);

  const { running } = await open("studios", [7]);

  expect(within(choicePanel()).getByRole("status").textContent).toBe(SETUP_IS_BEING_CHECKED);
  const rows = screen.getAllByRole("menuitem");
  expect(rows).toHaveLength(5);
  for (const row of rows) expect(row.getAttribute("aria-disabled"), row.textContent).toBe("true");
  await userEvent.click(rows[2]);
  await userEvent.keyboard("{Escape}");

  await expect(running).resolves.toEqual({ cancelled: true });
  expect(posts()).toEqual([]);
});

test("the panel opens under the selection-bar button that was pressed, and focus goes back to it", async () => {
  answerSetup(SETUP_READY);
  const bar = document.createElement("div");
  bar.className = "list-page-selection-anchor";
  const pressed = document.createElement("button");
  pressed.textContent = "Whisparr";
  pressed.getBoundingClientRect = () => new DOMRect(300, 100, 90, 24);
  bar.append(pressed);
  document.body.append(bar);
  pressed.focus();

  const { running } = await open("studios", [7]);
  await screen.findByRole("menuitem", { name: UNMONITOR });

  expect(choicePanel().style.top).toBe("128px");
  await userEvent.keyboard("{Escape}");
  await running;
  expect(document.activeElement).toBe(pressed);
});

test("unmonitoring sends its own verb and no scope", async () => {
  answerSetup(SETUP_READY);

  const { running } = await open("studios", [7]);
  await chooseRow(UNMONITOR);
  await running;

  expect(posts().map((call) => call.body)).toEqual([
    { entityType: "studios", verb: "unmonitor", scope: null, entityIds: [7] },
  ]);
});

test("a sync is sent on the first press, and states how far it is and then its result", async () => {
  answerSetup(SETUP_READY);
  onRoute("GET", jobStatusRoute(), jobStatus("running", { subTask: "Adding scenes, 40 of 128." }));

  const { running } = await open("studios", [7, 8]);
  await chooseRow(VERB_LABEL.sync);
  await running;

  expect(posts().map((call) => call.body)).toEqual([
    { entityType: "studios", verb: "syncScenes", scope: null, entityIds: [7, 8] },
  ]);
  const { result } = renderHook(() => useSelectionResult("studio"));
  await waitFor(() =>
    expect(result.current).toMatchObject({
      title: "Sync my scenes of 2 studios",
      run: { kind: "underWay", part: { line: "Adding scenes, 40 of 128." } },
    }),
  );

  const line = "31 scenes added, 96 files linked.";
  onRoute("GET", jobStatusRoute(), jobEnded({ summary: line }));
  expect(await resultOverSelection("studio")).toEqual(["Sync my scenes of 2 studios", line]);
});

test("a run that is not a sync states nothing while it goes on", async () => {
  onRoute("GET", jobStatusRoute(), jobStatus("running"));

  await monitorTwoStudios();
  await runToEnd(jobId);

  expect(renderHook(() => useSelectionResult("studio")).result.current).toBeNull();
});

// Both are followed by this page, and it has one line.
test("of two syncs at once only the newer states its progress, and not over the result of the older", async () => {
  vi.useFakeTimers({ shouldAdvanceTime: true });
  answerSetup(SETUP_READY);
  const older = jobStatusRoute();
  const newer = `/api/jobs/${jobId}-newer` as const;
  onRoute("GET", older, jobStatus("running", { subTask: "Adding scenes, 1 of 9." }));
  onRoute("GET", newer, jobStatus("running", { subTask: "Adding scenes, 2 of 5." }));
  let stated: string[] = [];
  renderHook(() => {
    const result = useSelectionResult("studio");
    if (result !== null) stated.push(`${result.title}: ${outcomeOf(result.run).sentence}`);
  });
  const sync = async (ids: number[]) => {
    const { running } = await open("studios", ids);
    await chooseRow(VERB_LABEL.sync);
    await running;
  };
  // Longer than any wait between two status reads.
  const readBoth = () => act(() => vi.advanceTimersByTimeAsync(5_000));

  await sync([7, 8]);
  onRoute("POST", BULK, () => ({ jobId: `${jobId}-newer` }));
  await sync([9]);
  stated = [];
  await readBoth();
  const progress = "Sync my scenes of 1 studio: Adding scenes, 2 of 5. You can leave this page.";
  expect([...new Set(stated)]).toEqual([progress]);
  expect(callsTo("GET", older).length).toBeGreaterThan(0);

  onRoute("GET", older, jobEnded({ summary: "9 scenes added." }));
  await readBoth();
  await readBoth();
  expect(stated.at(-1)).toBe("Sync my scenes of 2 studios: 9 scenes added.");

  onRoute("GET", newer, jobEnded({ summary: "5 scenes added." }));
  await readBoth();
  expect(stated.at(-1)).toBe("Sync my scenes of 1 studio: 5 scenes added.");
});

test("a failed setup read states the reason, offers nothing and posts nothing", async () => {
  onRoute("GET", SETUP, () => Promise.reject(new Error("nothing answered")));

  const { running } = await open("studios", [7]);

  await screen.findByRole("menuitem", { name: BULK_CLOSE });
  expect(statedBox()).toEqual(["Cove could not check the Whisparr Sync setup", "Reload the page."]);
  expect(labels()).toEqual([BULK_CLOSE]);
  await chooseRow(BULK_CLOSE);

  await expect(running).resolves.toEqual({ cancelled: true });
  expect(posts()).toEqual([]);
});

test("offers the sync before the search and Unmonitor last, each group set apart, and neither the search name nor the quality profile", async () => {
  answerSetup(SETUP_READY);

  const { running } = await open("studios", [7]);

  await screen.findByRole("menuitem", { name: UNMONITOR });
  expect(labels()).toEqual([
    `${SCOPE_FUTURE_SCENES}Downloads new scenes. Older scenes are added unmonitored.`,
    `${SCOPE_ALL_SCENES}Downloads new and older scenes.`,
    "Sync my scenesAdds your scenes to Whisparr and links your files. Nothing is downloaded.",
    `${ACTION_SEARCH_ALL_MONITORED}Whisparr searches now and downloads what it finds.`,
    `${UNMONITOR}Scenes already monitored can still download.`,
  ]);
  const separated = screen
    .getAllByRole("separator")
    .map((line) => line.nextElementSibling?.getAttribute("aria-label"));
  expect(separated).toEqual([VERB_LABEL.sync, UNMONITOR]);
  await leave();
  await running;
});

test("a selection type this product does not address opens nothing and posts nothing", async () => {
  answerSetup(SETUP_READY);

  const running = monitorSelected(null, { entityType: "tags", entityIds: [7] });

  await expect(running).resolves.toEqual({ cancelled: true });
  expect(callsTo("GET", SETUP)).toEqual([]);
  expect(posts()).toEqual([]);
});

test("an empty selection opens nothing and posts nothing", async () => {
  answerSetup(SETUP_READY);

  const running = monitorSelected(null, { entityType: "studios", entityIds: [] });

  await expect(running).resolves.toEqual({ cancelled: true });
  expect(callsTo("GET", SETUP)).toEqual([]);
  expect(posts()).toEqual([]);
});

test.each([
  ["studios", 1001, "Too many studios selected"],
  ["performers", 1001, "Too many performers selected"],
])("a selection of %s over the limit states it and offers no row", async (type, count, title) => {
  answerSetup(SETUP_READY);

  const { running } = await open(
    type,
    Array.from({ length: count }, (_, index) => index + 1),
  );

  await screen.findByRole("menuitem", { name: BULK_CLOSE });
  expect(statedBox()).toEqual([title, "Select 1,000 or fewer."]);
  expect(labels()).toEqual([BULK_CLOSE]);
  await chooseRow(BULK_CLOSE);
  await expect(running).resolves.toEqual({ cancelled: true });
});

test.each([
  {
    entityType: "studios",
    row: SCOPE_FUTURE_SCENES,
    sent: { verb: "monitor", scope: "futureScenes" },
    title: "Monitor new releases of 2 studios",
    states:
      "New scenes download when your indexers have them. Older scenes are added unmonitored, but those Whisparr already monitors can still download.\n\nWhisparr adds the studios it does not have. If Whisparr has no tag names for older scenes, Cove enters them.",
  },
  {
    entityType: "studios",
    row: SCOPE_ALL_SCENES,
    sent: { verb: "monitor", scope: "allScenes" },
    title: "Monitor all scenes of 2 studios",
    states:
      "StashDB lists 1,665 scenes for 2 studios. Whisparr downloads every scene you are missing, when your indexers have it. Switching to Monitor new releases later does not stop this.",
  },
  {
    entityType: "performers",
    row: SCOPE_FUTURE_SCENES,
    sent: { verb: "monitor", scope: "futureScenes" },
    title: "Monitor new releases of 2 performers",
    states:
      "New scenes download when your indexers have them. Older scenes are added unmonitored, but those Whisparr already monitors can still download.\n\nWhisparr adds the performers it does not have. If Whisparr has no tag names for older scenes, Cove enters them.",
  },
  {
    entityType: "performers",
    row: SCOPE_ALL_SCENES,
    sent: { verb: "monitor", scope: "allScenes" },
    title: "Monitor all scenes of 2 performers",
    states:
      "StashDB lists 1,665 scenes for 2 performers. Whisparr downloads every scene you are missing, when your indexers have it. Switching to Monitor new releases later does not stop this.",
  },
  {
    entityType: "studios",
    row: ACTION_SEARCH_ALL_MONITORED,
    sent: { verb: "searchAllMonitored", scope: null },
    title: "Search all monitored scenes of 2 studios",
    states:
      'Whisparr searches for every scene it monitors for these studios and downloads what it finds. When Whisparr downloads a better file, it deletes the old one, even if you added it yourself. You cannot get the old file back unless "Recycling Bin" is set in Whisparr.',
  },
])(
  "choosing $row over $entityType posts nothing until the confirmation is answered",
  async ({ entityType, row, sent, title, states }) => {
    answerSetup(SETUP_READY);
    onRoute("POST", "entity/studio/scene-count", SCENE_COUNT);
    onRoute("POST", "entity/performer/scene-count", SCENE_COUNT);

    const { running } = await open(entityType, [7, 8]);
    await chooseRow(row);

    const dialog = await screen.findByRole("dialog", { name: title });
    await waitFor(() => expect(dialog.textContent).toContain(states));
    expect(posts()).toEqual([]);

    await answerDialog(row);
    await running;
    expect(posts().map((call) => call.body)).toEqual([{ entityType, ...sent, entityIds: [7, 8] }]);
  },
);

test("a search over the selection is neither confirmed nor sent while downloads are paused", async () => {
  answerSetup({ ...SETUP_READY, downloadsPaused: true });

  const { running } = await open("studios", [7, 8]);
  await chooseRow(ACTION_SEARCH_ALL_MONITORED);

  await expect(running).resolves.toEqual({});
  expect(screen.queryByRole("dialog")).toBeNull();
  expect(posts()).toEqual([]);
  expect(await resultOverSelection("studio")).toEqual([
    "Search all monitored scenes of 2 studios",
    "Downloads are paused, so nothing was searched. Resume them in Settings → Extensions → Whisparr Sync.",
  ]);
});

test("the question about all scenes counts the selection, and a cancel posts nothing", async () => {
  answerSetup(SETUP_READY);
  let answerCount = (_count: SceneCountView): void => undefined;
  onRoute(
    "POST",
    "entity/performer/scene-count",
    () =>
      new Promise((resolve) => {
        answerCount = resolve;
      }),
  );

  const { running } = await open("performers", [7, 8]);
  await chooseRow(SCOPE_ALL_SCENES);

  const dialog = await screen.findByRole("dialog", { name: "Monitor all scenes of 2 performers" });
  expect(within(dialog).getByText(/Cove is counting them on StashDB/)).toBeTruthy();
  expect(callsTo("POST", "entity/performer/scene-count").map((call) => call.body)).toEqual([
    { entityIds: [7, 8] },
  ]);
  answerCount({ ...SCENE_COUNT, scenes: 342 });
  expect(
    await within(dialog).findByText(/^StashDB lists 342 scenes for 2 performers/),
  ).toBeTruthy();

  await answerDialog("Cancel");
  await expect(running).resolves.toEqual({ cancelled: true });
  expect(posts()).toEqual([]);
});

function jobEnded(over: Partial<FollowedJob> = {}): FollowedJob {
  return {
    ...jobStatus("completed"),
    unitsSucceeded: 2,
    unitsFailed: 0,
    unitsSkipped: 0,
    ...over,
  };
}

async function monitorTwoStudios(): Promise<void> {
  answerSetup(SETUP_READY);
  const { running } = await open("studios", [7, 8]);
  await chooseRow(UNMONITOR);
  await expect(running).resolves.toEqual({});
}

test.each([
  [
    "passed over",
    jobEnded({
      unitsSucceeded: 1,
      unitsSkipped: 1,
      summary: "1 studio unmonitored, 1 skipped.",
    }),
    "1 studio unmonitored, 1 skipped.",
  ],
  ["stopped short", jobEnded({ status: "cancelled" }), "The job was cancelled."],
  [
    "failed, with no summary",
    jobEnded({ status: "failed", error: "Whisparr stopped answering." }),
    "Whisparr stopped answering.",
  ],
])(
  "a run that left part of the selection %s states its result on the page",
  async (_named, status, line) => {
    onRoute("GET", jobStatusRoute(), status);

    await monitorTwoStudios();

    expect(await resultOverSelection("studio")).toEqual(["Unmonitor 2 studios", line]);
  },
);

test("a search over every selected entity says that it started", async () => {
  const line = "Whisparr is searching for the monitored scenes of 2 studios.";
  onRoute("GET", jobStatusRoute(), jobEnded({ summary: line }));
  answerSetup(SETUP_READY);

  const { running } = await open("studios", [7, 8]);
  await chooseRow(ACTION_SEARCH_ALL_MONITORED);
  await answerDialog(ACTION_SEARCH_ALL_MONITORED);
  await expect(running).resolves.toEqual({});

  expect(await resultOverSelection("studio")).toEqual([
    "Search all monitored scenes of 2 studios",
    line,
  ]);
});

test("a run that ends after the reader moved to another page states nothing, there or after a return", async () => {
  onRoute("GET", jobStatusRoute(), jobEnded({ unitsSucceeded: 1, unitsFailed: 1 }));
  const start = window.location.pathname;

  await monitorTwoStudios();
  window.history.pushState(null, "", "/performers");
  await runToEnd(jobId);
  window.history.pushState(null, "", start);

  expect(renderHook(() => useSelectionResult("studio")).result.current).toBeNull();
});
