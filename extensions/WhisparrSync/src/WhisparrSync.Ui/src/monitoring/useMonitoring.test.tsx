// @vitest-environment jsdom
import { test, expect, vi, beforeEach, afterEach } from "vitest";
import { act, cleanup, render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { callsTo, errorAnswer, hostCalls, onRoute } from "../common/lib/testHost";
import { withQueryClient } from "../common/lib/testQueryClient";
import {
  jobStatus,
  missingPage,
  monitoringRefused,
  monitoringView,
} from "../common/lib/testAnswers";
import type { Sent } from "../common/lib/testRoutes";
import { createSetupQueryClient } from "../common/lib/testSetup";
import { SCOPE_ALL_SCENES } from "../common/ui/copy";
import {
  ACTION_REFLECT_OWNED,
  WHISPARR_IN_WHISPARR_NOT_MONITORED,
  WHISPARR_MONITORED,
} from "./monitoringCopy";
import {
  whisparrSyncGetMissingPageQueryKey,
  whisparrSyncGetMonitoringQueryKey,
  type AddAllMissingEnqueued,
} from "../wire";
import {
  answers,
  STARTED,
  DECLINED,
  answerEntityRoutes,
  studio,
  control,
  UNMONITOR,
  NOT_FINISHED,
  glyphs,
  answered,
  notices,
  confirm,
  reads,
  openMenu,
  pressReflectOwned,
} from "./testMonitorControl";
import { WhisparrPerformerActions, WhisparrStudioActions } from "./EntityMonitorButton";

vi.mock("@cove/runtime/api", () => import("../common/lib/testHost"));

beforeEach(answerEntityRoutes);

afterEach(() => {
  cleanup();
  vi.useRealTimers();
  vi.restoreAllMocks();
});

test.each([
  [
    "studio",
    () => withQueryClient(<WhisparrStudioActions studio={{ id: 42 }} />, createSetupQueryClient()),
    "entity/studio/42/monitoring",
  ],
  [
    "performer",
    () =>
      withQueryClient(<WhisparrPerformerActions performer={{ id: 7 }} />, createSetupQueryClient()),
    "entity/performer/7/monitoring",
  ],
])("the %s control reads the mounted entity's monitoring once", async (_kind, node, route) => {
  answers.read = () => monitoringView({ kind: _kind === "studio" ? "studio" : "performer" });

  render(node());
  await answered();

  expect(hostCalls.map((call) => `${call.method} ${call.route}`)).toEqual([`GET ${route}`]);
});

const NOT_REACHED = "Cove could not reach Whisparr. Check that Whisparr is running.";

async function pressScope(label: string, user: ReturnType<typeof userEvent.setup>): Promise<void> {
  await openMenu(user);
  await user.click(screen.getByRole("menuitem", { name: label }));
  await confirm(label, user);
}

// The change can reach Whisparr although its answer never reaches the browser.
test("a press that got no answer has the state read again, and states no failure over the state it asked for", async () => {
  const user = userEvent.setup();
  answers.read = () => monitoringView({ monitored: true, scope: "allScenes" });
  render(studio(1));
  await openMenu(user);
  answers.change = () => {
    answers.read = () => monitoringView();
    return Promise.reject(new Error("the connection dropped"));
  };

  await user.click(screen.getByRole("menuitem", { name: UNMONITOR }));

  await screen.findByRole("menuitem", { name: SCOPE_ALL_SCENES });
  await answered();
  expect(notices()).toEqual([]);
});

// The connection can drop after Whisparr takes the change and before Cove starts the job.
test("All Scenes that got no answer states the failure over the state it asked for", async () => {
  const user = userEvent.setup();
  answers.change = () => {
    answers.read = () => monitoringView({ monitored: true, scope: "allScenes" });
    return Promise.reject(new Error("the connection dropped"));
  };
  render(studio(1));

  await pressScope(SCOPE_ALL_SCENES, user);

  expect(
    await screen.findByRole("button", { name: "Whisparr: Monitored, all scenes" }),
  ).toBeTruthy();
  expect(notices()).toEqual([NOT_FINISHED]);
});

test("a press that got no answer keeps its failure while the state is not the one it asked for", async () => {
  const user = userEvent.setup();
  answers.change = () => {
    answers.read = () => monitoringView({ monitored: true, scope: "futureScenes" });
    return Promise.reject(new Error("the connection dropped"));
  };
  render(studio(1));

  await pressScope(SCOPE_ALL_SCENES, user);

  expect(
    await screen.findByRole("button", { name: "Whisparr: Monitored, new releases" }),
  ).toBeTruthy();
  expect(notices()).toEqual([NOT_FINISHED]);
});

// The state was there before the press, so it does not show that the job was started again.
test("a second press on All Scenes that got no answer states the failure", async () => {
  const user = userEvent.setup();
  answers.read = () => monitoringView({ monitored: true, scope: "allScenes" });
  answers.change = () => Promise.reject(new Error("the connection dropped"));
  render(studio(1));
  await openMenu(user);

  await user.click(screen.getByRole("menuitemradio", { name: SCOPE_ALL_SCENES, checked: true }));
  await confirm(SCOPE_ALL_SCENES, user);

  await waitFor(() => {
    expect(reads()).toBe(2);
  });
  await answered();
  expect(notices()).toEqual([NOT_FINISHED]);
});

test("Unmonitor whose answer Whisparr lost states no failure over an unmonitored studio", async () => {
  const user = userEvent.setup();
  answers.read = () => monitoringView({ monitored: true, scope: "allScenes" });
  render(studio(1));
  await openMenu(user);
  answers.change = () => monitoringRefused("didNotReachWhisparr");
  answers.read = () => monitoringView();

  await user.click(screen.getByRole("menuitem", { name: UNMONITOR }));

  await screen.findByRole("menuitem", { name: SCOPE_ALL_SCENES });
  await answered();
  expect(notices()).toEqual([]);
});

// Monitor links files after Whisparr answers, so without that answer they are not linked.
test("Monitor whose answer Whisparr lost still says so over a monitored studio", async () => {
  const user = userEvent.setup();
  answers.change = () => {
    answers.read = () => monitoringView({ monitored: true, scope: "allScenes" });
    return monitoringRefused("didNotReachWhisparr");
  };
  render(studio(1));

  await pressScope(SCOPE_ALL_SCENES, user);

  expect(
    await screen.findByRole("button", { name: "Whisparr: Monitored, all scenes" }),
  ).toBeTruthy();
  expect(notices()).toEqual([NOT_REACHED]);
});

test("a run is followed to its end through a status read that got no answer", async () => {
  const user = userEvent.setup();
  answers.read = () => monitoringView({ monitored: true });
  answers.job = () => STARTED;
  onRoute("GET", "job-status/job-1", () =>
    callsTo("GET", "job-status/job-1").length === 1
      ? Promise.reject(new Error("the connection dropped"))
      : jobStatus("completed", { summary: "2 linked, 0 refused." }),
  );
  render(studio(1));

  await pressReflectOwned(user);

  expect(await screen.findByText("2 linked, 0 refused.")).toBeTruthy();
  await waitFor(() => {
    expect(reads()).toBe(3);
  });
});

test("a run whose status cannot be read any more says so and has the entity read again", async () => {
  const user = userEvent.setup();
  answers.read = () => monitoringView({ monitored: true });
  answers.job = () => STARTED;
  onRoute("GET", "job-status/job-1", errorAnswer(404));
  render(studio(1));

  await pressReflectOwned(user);

  await waitFor(() => {
    expect(reads()).toBe(3);
  });
  expect(callsTo("GET", "job-status/job-1")).toHaveLength(1);
  expect(notices()).toEqual([
    "Cove could not read the job's result. Check Settings → Operations → Jobs.",
  ]);
});

test("a run that completed states its own result line and reads the entity again", async () => {
  const user = userEvent.setup();
  answers.read = () => monitoringView({ monitored: true });
  answers.job = () => STARTED;
  onRoute("GET", "job-status/job-1", jobStatus("completed", { summary: "2 linked, 0 refused." }));
  render(studio(1));

  await pressReflectOwned(user);

  expect(await screen.findByText("2 linked, 0 refused.")).toBeTruthy();
  await waitFor(() => {
    expect(reads()).toBe(3);
  });
});

test("a read that did not reach Whisparr is asked again until Whisparr answers", async () => {
  vi.useFakeTimers({ shouldAdvanceTime: true });
  answers.read = () => monitoringRefused("didNotReachWhisparr");
  render(studio(1));
  await screen.findByRole("button", {
    name: (name) => name.startsWith("Whisparr: Unknown"),
  });

  answers.read = () => monitoringView();
  await act(() => vi.advanceTimersByTimeAsync(5_000));

  expect(
    await screen.findByRole("button", { name: WHISPARR_IN_WHISPARR_NOT_MONITORED }),
  ).toBeTruthy();
  expect(reads()).toBe(2);
});

test("a read that keeps not reaching Whisparr is asked a bounded number of times, then left", async () => {
  vi.useFakeTimers({ shouldAdvanceTime: true });
  answers.read = () => monitoringRefused("didNotReachWhisparr");
  render(studio(1));
  await screen.findByRole("button", {
    name: (name) => name.startsWith("Whisparr: Unknown"),
  });

  for (const [wait, expectedReads] of [
    [4_900, 1],
    [200, 2],
    [10_000, 3],
    [20_000, 4],
    [40_000, 5],
    [60_000, 6],
  ] as const) {
    await act(() => vi.advanceTimersByTimeAsync(wait));
    await waitFor(() => {
      expect(reads()).toBe(expectedReads);
    });
  }

  await act(() => vi.advanceTimersByTimeAsync(7 * 60_000));
  await waitFor(() => {
    expect(reads()).toBe(13);
  });
  await act(() => vi.advanceTimersByTimeAsync(30 * 60_000));
  expect(reads()).toBe(13);
});

test("a read back that fails keeps the state it had on screen", async () => {
  const user = userEvent.setup();
  answers.read = () => monitoringView({ monitored: true });
  answers.job = () => STARTED;
  onRoute("GET", "job-status/job-1", jobStatus("running"));
  render(studio(1));
  await openMenu(user);

  answers.read = () => Promise.reject(new Error("nothing answered"));
  await user.click(screen.getByRole("menuitem", { name: ACTION_REFLECT_OWNED }));
  // The read back, and the one retry Cove's client makes of a failed read.
  await waitFor(() => {
    expect(reads()).toBe(3);
  });
  await answered();

  expect(control().getAttribute("aria-label")).toBe(WHISPARR_MONITORED);
  expect(glyphs()).toBe(2);
});

// Cove mounts its studio and performer pages under a key with the id.
const PAGES = [
  ["studio", (id: number) => <WhisparrStudioActions key={id} studio={{ id }} />],
  ["performer", (id: number) => <WhisparrPerformerActions key={id} performer={{ id }} />],
] as const;

test.each(PAGES)(
  "a press for one %s states nothing on another, and its answer has the first one read again",
  async (kind, page) => {
    const user = userEvent.setup();
    const answer = Promise.withResolvers<Sent<AddAllMissingEnqueued>>();
    answers.job = () => answer.promise;
    answers.read = () => monitoringView({ kind, monitored: true });
    const client = createSetupQueryClient();
    const { rerender } = render(withQueryClient(page(1), client));

    await pressReflectOwned(user);
    rerender(withQueryClient(page(42), client));

    // The second entity's own read, and its control pressable although the first one's action is out.
    await waitFor(() => {
      expect(callsTo("GET", `entity/${kind}/42/monitoring`)).toHaveLength(1);
    });
    await answered();

    answer.resolve(DECLINED);
    await waitFor(() => {
      expect(
        client.getQueryState(whisparrSyncGetMonitoringQueryKey({ path: { kind, coveId: 1 } }))
          ?.isInvalidated,
      ).toBe(true);
    });

    expect(notices()).toEqual([]);
    expect(callsTo("GET", `entity/${kind}/42/monitoring`)).toHaveLength(1);
  },
);

// The Missing tab beside the control lists what the reader does not own, which every verb changes.
test("an action that was carried out has the Missing tab of that entity alone read again", async () => {
  const user = userEvent.setup();
  answers.read = () => monitoringView({ monitored: true });
  answers.job = () => STARTED;
  const client = createSetupQueryClient();
  const thisPage = whisparrSyncGetMissingPageQueryKey({
    path: { kind: "studio", coveId: 1 },
    query: { page: 1 },
  });
  const otherPage = whisparrSyncGetMissingPageQueryKey({
    path: { kind: "studio", coveId: 42 },
    query: { page: 1 },
  });
  client.setQueryData(thisPage, missingPage());
  client.setQueryData(otherPage, missingPage());
  render(withQueryClient(<WhisparrStudioActions studio={{ id: 1 }} />, client));

  await pressReflectOwned(user);

  await waitFor(() => {
    expect(client.getQueryState(thisPage)?.isInvalidated).toBe(true);
  });
  expect(client.getQueryState(otherPage)?.isInvalidated).toBe(false);
});
