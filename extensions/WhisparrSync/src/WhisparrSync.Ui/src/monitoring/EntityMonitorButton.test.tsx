// @vitest-environment jsdom
import { test, expect, vi, beforeEach, afterEach } from "vitest";
import { act, cleanup, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import {
  callsTo,
  errorAnswer,
  hostCalls,
  neverAnswers,
  onRoute,
  resetHost,
  type RouteAnswer,
} from "../common/lib/testHost";
import { withQueryClient } from "../common/lib/testQueryClient";
import {
  jobStatus,
  missingPage,
  monitoringRefused,
  monitoringView,
  permissionDenial,
  SETUP_READY,
  setupFailing,
} from "../common/lib/testAnswers";
import type { Sent } from "../common/lib/testRoutes";
import { answerSetup, answerSetupReadAgain, createSetupQueryClient } from "../common/lib/testSetup";
import {
  ACTION_ADD_ALL_MISSING,
  ACTION_REFLECT_OWNED,
  INSTANCE_OFFERS_NO_QUALITY_PROFILE,
  SCOPE_ALL_SCENES,
  SCOPE_FUTURE_SCENES,
  TRY_AGAIN,
  WHISPARR_IN_WHISPARR_NOT_MONITORED,
  WHISPARR_MONITORED,
} from "../common/ui/copy";
import {
  whisparrSyncGetMissingPageQueryKey,
  whisparrSyncGetMonitoringQueryKey,
  type AddAllMissingEnqueued,
  type BulkJobState,
} from "../wire";
import { WhisparrPerformerActions, WhisparrStudioActions } from "./EntityMonitorButton";

vi.mock("@cove/runtime/api", () => import("../common/lib/testHost"));

// Each answer is a function called at request time, not a promise created ahead of one. A promise
// that settles before anything reads it is reported as unhandled.
type Answer<Given> = () => Given | Promise<Given>;
let readAnswer: Answer<RouteAnswer<"GET", "entity/studio/1/monitoring">>;
let changeAnswer: Answer<RouteAnswer<"POST", "entity/studio/1/monitor">>;
let jobAnswer: Answer<RouteAnswer<"POST", "entity/studio/1/add-all-missing">>;

const ENTITIES_MOUNTED = [
  "studio/1",
  "studio/42",
  "performer/1",
  "performer/7",
  "performer/42",
] as const;
const CHANGES = ["monitor", "unmonitor", "scope", "search-all-monitored"] as const;
const JOBS = ["reflect-owned", "add-all-missing"] as const;

const STARTED: Sent<AddAllMissingEnqueued> = {
  jobId: "job-1",
  refusal: "none",
  goneQualityProfile: null,
  libraryPath: null,
};
const DECLINED: Sent<AddAllMissingEnqueued> = {
  jobId: null,
  refusal: "instanceRefused",
  goneQualityProfile: null,
  libraryPath: null,
};

beforeEach(() => {
  resetHost();
  readAnswer = () => monitoringView();
  changeAnswer = () => monitoringView({ monitored: true, scope: "allScenes" });
  jobAnswer = () => STARTED;
  for (const entity of ENTITIES_MOUNTED) {
    onRoute("GET", `entity/${entity}/monitoring`, () => readAnswer());
    for (const verb of CHANGES) onRoute("POST", `entity/${entity}/${verb}`, () => changeAnswer());
    for (const verb of JOBS) onRoute("POST", `entity/${entity}/${verb}`, () => jobAnswer());
  }
});

afterEach(cleanup);

function studio(id: number) {
  return withQueryClient(<WhisparrStudioActions studio={{ id }} />, createSetupQueryClient());
}

function control(): HTMLButtonElement {
  return screen.getByRole<HTMLButtonElement>("button", {
    name: (name) => name.startsWith("Whisparr"),
  });
}

const MONITOR = "Monitor";
const UNMONITOR = "Unmonitor";

const REFUSED = "Whisparr refused the change. The reason is in Whisparr's System → Log Files.";
const NOT_FINISHED = "Cove could not finish the change. Try again.";

// The mark or the spinner, and the tick when the entity is monitored.
function glyphs(): number {
  return control().querySelectorAll("svg").length;
}

// Whole-class match. A substring check reports an absent class as present: the host's action-row
// string already carries `hover:border-accent`, so a substring test for the monitored border
// passes on the unmonitored control too.
function hasClass(element: Element, cls: string): boolean {
  return element.classList.contains(cls);
}

async function answered(): Promise<void> {
  await waitFor(() => {
    expect(control().getAttribute("aria-disabled")).toBeNull();
  });
}

// What each live region states. The regions stay mounted while they have nothing to say. A box reads
// as its heading and its body, joined as the two sentences they are.
function notices(): string[] {
  return screen
    .queryAllByRole("status")
    .map((region) => {
      const box = within(region).queryByRole("region");
      if (box === null) return region.textContent;
      const heading = within(box).getByRole("heading").textContent;
      const body = within(box).queryByRole("paragraph")?.textContent;
      return body === undefined ? heading : `${heading}. ${body}`;
    })
    .filter((text) => text !== "");
}

// The panel of a problem that can be asked again, which holds no menu.
function askAgainPanel(): HTMLElement {
  return screen.getByRole("group", { name: "Whisparr: Unknown" });
}

function noticeRegion(): HTMLElement {
  const region = screen.getAllByRole("status").find((one) => one.textContent !== "");
  if (region === undefined) throw new Error("no region states a sentence");
  return region;
}

function isUnavailable(row: HTMLElement): boolean {
  return row.getAttribute("aria-disabled") === "true";
}

async function confirm(label: string, user: ReturnType<typeof userEvent.setup>): Promise<void> {
  await user.click(within(screen.getByRole("dialog")).getByRole("button", { name: label }));
}

function posted(): string[] {
  return hostCalls.filter((call) => call.method === "POST").map((call) => call.route);
}

function reads(): number {
  return hostCalls.filter((call) => call.method === "GET" && call.route.endsWith("/monitoring"))
    .length;
}

async function openMenu(user: ReturnType<typeof userEvent.setup>): Promise<void> {
  await answered();
  await user.click(control());
}

test("the first frame shows a spinner and says what it waits for, and cannot be pressed", async () => {
  const user = userEvent.setup();
  readAnswer = neverAnswers;

  render(studio(1));

  expect(glyphs()).toBe(1);
  expect(hasClass(control(), "border-accent")).toBe(false);
  expect(control().getAttribute("aria-label")).toBe("Whisparr. Cove is waiting for Whisparr.");
  expect(isUnavailable(control())).toBe(true);

  await user.click(control());
  expect(screen.queryByRole("menu")).toBeNull();
});

test("a read answering not-monitored paints the mark and no tick", async () => {
  readAnswer = () => monitoringView({ present: false });
  render(studio(1));
  await answered();

  expect(glyphs()).toBe(1);
  expect(hasClass(control(), "border-accent")).toBe(false);
  expect(control().getAttribute("aria-label")).toBe("Whisparr: Not added");
});

// After an add without monitoring, the name says the add took.
test("an entity Whisparr has and does not monitor is named apart from one it does not have", async () => {
  render(studio(1));
  await answered();

  expect(control().getAttribute("aria-label")).toBe("Whisparr: Unmonitored");
});

test("the monitored state is a border and a tick, and no accent fill on the control itself", async () => {
  readAnswer = () => monitoringView({ monitored: true });

  render(studio(1));
  const button = await screen.findByRole("button", { name: WHISPARR_MONITORED });

  // The state lives on the border plus the tick, never on the mark.
  expect(glyphs()).toBe(2);
  expect(hasClass(button, "border-accent")).toBe(true);

  // The tint that lifts the border is a layer behind the mark.
  expect(hasClass(button, "bg-accent")).toBe(false);
  expect(hasClass(button, "bg-accent/10")).toBe(false);
  const tint = button.querySelector("span.bg-accent\\/10");
  expect(tint, "the accent tint is not drawn behind the mark").not.toBeNull();
  expect(tint?.parentElement).toBe(button);
});

test.each([
  ["futureScenes", "Whisparr: Monitored, new releases"],
  ["allScenes", "Whisparr: Monitored, all scenes"],
] as const)("a studio monitored at %s is named with its scope", async (scope, name) => {
  readAnswer = () => monitoringView({ monitored: true, scope });

  render(studio(1));

  expect(await screen.findByRole("button", { name })).toBeTruthy();
});

test("a failed read names no state, draws the mark with no tick, and its press offers to read again", async () => {
  const user = userEvent.setup();
  readAnswer = () => Promise.reject(new Error("nothing answered"));

  render(studio(1));
  const button = await screen.findByRole<HTMLButtonElement>("button", {
    name: "Whisparr: Unknown",
  });

  expect(glyphs()).toBe(1);
  expect(hasClass(button, "border-accent")).toBe(false);
  expect(isUnavailable(button)).toBe(false);

  await user.click(button);

  expect(notices()).toEqual(["Cove could not read this studio from Whisparr"]);
  expect(within(askAgainPanel()).getAllByRole("button")).toHaveLength(1);
  expect(posted()).toEqual([]);

  answerSetupReadAgain();
  readAnswer = () => monitoringView();
  await user.click(screen.getByRole("button", { name: TRY_AGAIN }));

  expect(
    await screen.findByRole("menuitem", {
      name: (name) => name.startsWith(SCOPE_FUTURE_SCENES),
    }),
  ).toBeTruthy();
  // The first read is retried once, as Cove's client retries a failed read.
  expect(hostCalls.map((call) => `${call.method} ${call.route}`)).toEqual([
    "GET entity/studio/1/monitoring",
    "GET entity/studio/1/monitoring",
    "POST setup/read-again",
    "GET entity/studio/1/monitoring",
  ]);
});

// Reading again needs the same permission the refused read needed, so it would be refused too.
test("a read refused for want of the Videos view permission says so and offers nothing to press", async () => {
  const user = userEvent.setup();
  readAnswer = () => errorAnswer(403, permissionDenial("videos.read"));

  render(studio(1));
  await user.click(await screen.findByRole("button", { name: "Whisparr: Unknown" }));

  expect(notices()).toEqual([
    "Your Cove account cannot read Whisparr status. It needs the Videos view permission.",
  ]);
  expect(
    within(screen.getByRole("menu"))
      .getAllByRole("menuitem")
      .map((row) => row.textContent),
  ).toEqual(["Close"]);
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
  readAnswer = () => monitoringView({ kind: _kind === "studio" ? "studio" : "performer" });

  render(node());
  await answered();

  expect(hostCalls.map((call) => `${call.method} ${call.route}`)).toEqual([`GET ${route}`]);
});

// The host passes its whole entity object, which carries the library's own identity rows. Asserted
// over everything that left rather than over one forbidden name, so a field nobody thought to
// forbid fails here too.
test("nothing but the Cove id off the host object reaches the instance", async () => {
  const carried = { id: 42, stashId: "9f3c", tvdbId: 551, name: "Some Studio", foreignId: "abc" };
  render(withQueryClient(<WhisparrStudioActions studio={carried} />, createSetupQueryClient()));
  await answered();

  const leaked = Object.entries(carried)
    .filter(([field]) => field !== "id")
    .map(([, value]) => String(value))
    .filter((value) =>
      hostCalls.some(
        (one) => one.route.includes(value) || JSON.stringify(one.body ?? "").includes(value),
      ),
    );

  expect(leaked, "a host field other than the id reached the instance").toEqual([]);
  expect(hostCalls[0].route).toContain("/42/");
});

test("a press opens the menu and posts nothing, because monitoring lives in the menu", async () => {
  const user = userEvent.setup();
  render(studio(42));
  await answered();
  expect(screen.queryByRole("menu")).toBeNull();

  await user.click(control());

  expect(screen.getByRole("menu", { name: "Whisparr: Unmonitored" })).toBeTruthy();
  expect(control().getAttribute("aria-expanded")).toBe("true");
  expect(posted()).toEqual([]);
});

// A 390px phone, with the control's right edge 128px from the window's. Anchored to that edge, the
// 288px menu would start off screen.
test("on a narrow window the menu starts inside the window's left edge", async () => {
  const user = userEvent.setup();
  vi.spyOn(window, "innerWidth", "get").mockReturnValue(390);
  vi.spyOn(HTMLElement.prototype, "getBoundingClientRect").mockReturnValue(
    new DOMRect(222, 100, 40, 40),
  );
  try {
    render(studio(1));
    await openMenu(user);

    expect(screen.getByRole("menu").parentElement?.style.right).toBe("94px");
  } finally {
    vi.restoreAllMocks();
  }
});

test("the menu of an entity Whisparr holds offers its Whisparr page as a link in a new tab", async () => {
  const user = userEvent.setup();
  readAnswer = () =>
    monitoringView({ whisparrUrl: "http://whisparr:6969/studio/44e8ac11-9ed4-42e5-a9f4" });
  render(studio(42));
  await answered();

  await user.click(control());

  const link = within(screen.getByRole("menu")).getByRole("menuitem", { name: "Open in Whisparr" });
  expect(link.tagName).toBe("A");
  expect(link.getAttribute("href")).toBe("http://whisparr:6969/studio/44e8ac11-9ed4-42e5-a9f4");
  expect(link.getAttribute("target")).toBe("_blank");
  expect(link.getAttribute("rel")).toBe("noreferrer");
});

test("choosing Open in Whisparr closes the menu", async () => {
  const user = userEvent.setup();
  readAnswer = () =>
    monitoringView({ whisparrUrl: "http://whisparr:6969/studio/44e8ac11-9ed4-42e5-a9f4" });
  render(studio(42));
  await answered();
  await user.click(control());

  await user.click(screen.getByRole("menuitem", { name: "Open in Whisparr" }));

  expect(screen.queryByRole("menu")).toBeNull();
  expect(control().getAttribute("aria-expanded")).toBe("false");
});

test("the menu of an entity Whisparr does not hold offers no Whisparr page", async () => {
  const user = userEvent.setup();
  readAnswer = () => monitoringView({ present: false, whisparrUrl: null });
  render(studio(42));
  await answered();

  await user.click(control());

  expect(
    within(screen.getByRole("menu")).queryByRole("menuitem", { name: "Open in Whisparr" }),
  ).toBeNull();
});

test("choosing a scope posts it, with no identifier of any kind, and reads the state back", async () => {
  const user = userEvent.setup();
  render(studio(42));
  await openMenu(user);

  await user.click(screen.getByRole("menuitem", { name: SCOPE_FUTURE_SCENES }));
  await confirm(SCOPE_FUTURE_SCENES, user);

  const [sent] = callsTo("POST", "entity/studio/42/monitor");
  expect(posted()).toEqual(["entity/studio/42/monitor"]);
  expect(sent.body).toEqual({ scope: "futureScenes" });

  // The mount read, then one more after the action settled: what the entity now is comes from the
  // instance, never from what the browser asked for.
  await waitFor(() => {
    expect(reads()).toBe(2);
  });
});

test("the menu states what Whisparr has beside its heading", async () => {
  const user = userEvent.setup();
  render(studio(1));
  await openMenu(user);

  expect(screen.getByRole("menu").parentElement?.firstElementChild?.textContent).toBe(
    "WhisparrUnmonitored",
  );
});

test("while Whisparr has not answered a press, a line under the closed menu says Cove is waiting", async () => {
  const user = userEvent.setup();
  readAnswer = () => monitoringView({ monitored: true });
  jobAnswer = neverAnswers;
  render(studio(1));

  await pressReflectOwned(user);

  expect(screen.queryByRole("menu")).toBeNull();
  expect(notices()).toEqual(["Cove is waiting for Whisparr."]);
});

test("Unmonitor keeps the menu open, with its result and the rows for the new state", async () => {
  const user = userEvent.setup();
  readAnswer = () => monitoringView({ monitored: true, scope: "allScenes" });
  render(studio(1));
  await openMenu(user);
  changeAnswer = () => monitoringView();
  readAnswer = () => monitoringView();

  await user.click(screen.getByRole("menuitem", { name: UNMONITOR }));

  expect(await screen.findByRole("menuitem", { name: SCOPE_ALL_SCENES })).toBeTruthy();
  expect(screen.queryByRole("menuitem", { name: UNMONITOR })).toBeNull();
  await waitFor(() => {
    expect(notices()).toEqual(["Whisparr stopped monitoring this studio."]);
  });
});

test("pressing All Scenes again asks and sends it, so a job that stopped can be repeated", async () => {
  const user = userEvent.setup();
  readAnswer = () => monitoringView({ monitored: true, scope: "allScenes" });
  render(studio(1));
  await openMenu(user);

  await user.click(screen.getByRole("menuitemradio", { name: SCOPE_ALL_SCENES, checked: true }));
  await confirm(SCOPE_ALL_SCENES, user);

  expect(posted()).toEqual(["entity/studio/1/scope"]);
});

test("pressing New Releases while it is selected sends nothing and asks nothing", async () => {
  const user = userEvent.setup();
  readAnswer = () => monitoringView({ monitored: true, scope: "futureScenes" });
  render(studio(1));
  await openMenu(user);

  await user.click(screen.getByRole("menuitemradio", { name: SCOPE_FUTURE_SCENES, checked: true }));

  expect(screen.queryByRole("dialog")).toBeNull();
  expect(posted()).toEqual([]);
  expect(notices()).toEqual([]);
});

test("an item already on its way is not pressable again", async () => {
  const user = userEvent.setup();
  readAnswer = () => monitoringView({ monitored: true });
  jobAnswer = neverAnswers;
  render(studio(1));
  await openMenu(user);

  await user.click(screen.getByRole("menuitem", { name: ACTION_REFLECT_OWNED }));
  await user.click(control());

  const rows = [
    ...screen.getAllByRole("menuitemradio"),
    ...screen.getAllByRole("menuitem").filter((row) => row.tagName === "BUTTON"),
  ];
  expect(rows.every(isUnavailable)).toBe(true);
  await user.click(screen.getByRole("menuitem", { name: (name) => name.startsWith(UNMONITOR) }));

  expect(posted()).toHaveLength(1);
});

test("each verb posts its own route rather than the monitor one", async () => {
  const user = userEvent.setup();
  readAnswer = () => monitoringView({ monitored: true });
  render(studio(1));
  await openMenu(user);

  // A scope change on a monitored entity must not share the monitor route: posting that route here
  // would re-add an entity the instance already holds. All Scenes asks for the back catalogue, so it
  // asks before it sends.
  await user.click(screen.getByRole("menuitemradio", { name: SCOPE_ALL_SCENES }));
  await user.click(
    within(screen.getByRole("dialog")).getByRole("button", { name: SCOPE_ALL_SCENES }),
  );
  expect(posted()).toEqual(["entity/studio/1/scope"]);

  await openMenu(user);
  await user.click(await screen.findByRole("menuitem", { name: UNMONITOR }));
  expect(posted()).toEqual(["entity/studio/1/scope", "entity/studio/1/unmonitor"]);
});

test("add all missing is pressed at its own route", async () => {
  const user = userEvent.setup();
  readAnswer = () => monitoringView({ monitored: true });
  jobAnswer = () => STARTED;
  render(studio(1));
  await openMenu(user);

  await user.click(screen.getByRole("menuitem", { name: ACTION_ADD_ALL_MISSING }));

  expect(posted()).toEqual(["entity/studio/1/add-all-missing"]);
});

test("a failed setup check disables every row and states the reason above them", async () => {
  const user = userEvent.setup();
  const failing = setupFailing({
    kind: "hardLinks",
    subject: null,
    reason: "hardLinksOff",
    agreement: null,
  });
  readAnswer = () => monitoringView({ monitored: true });
  render(
    withQueryClient(<WhisparrStudioActions studio={{ id: 1 }} />, createSetupQueryClient(failing)),
  );
  await openMenu(user);

  // Copied from the copy table, so a sentence drawn from the wrong check reads differently.
  const reason =
    "Whisparr Sync setup is not finished. The Hard links check failed. Finish the setup in Settings → Extensions → Whisparr Sync.";
  const menu = within(screen.getByRole("menu"));
  const rows = [
    ...menu.getAllByRole<HTMLButtonElement>("menuitemradio"),
    ...menu.getAllByRole<HTMLButtonElement>("menuitem"),
  ];
  expect(rows.length).toBeGreaterThan(0);
  for (const row of rows) {
    expect(isUnavailable(row), row.textContent).toBe(true);
    expect(row.getAttribute("title"), row.textContent).toContain(reason);
  }
  expect(notices()).toEqual([reason]);
  expect(
    within(noticeRegion())
      .getByRole("link", { name: "Settings → Extensions → Whisparr Sync" })
      .getAttribute("href"),
  ).toBe("/settings/whisparr-sync");

  await user.click(rows[0]);
  expect(posted()).toEqual([]);
});

test.each([
  [true, 1],
  [false, 0],
])(
  "the menu links the settings path in a setup reason only for an account that can open settings (%s)",
  async (canOpenSettings, links) => {
    const user = userEvent.setup();
    const failing = setupFailing({
      kind: "hardLinks",
      subject: null,
      reason: "hardLinksOff",
      agreement: null,
    });
    readAnswer = () => monitoringView({ monitored: true });
    render(
      withQueryClient(
        <WhisparrStudioActions studio={{ id: 1 }} />,
        createSetupQueryClient(failing, { canChangeWhisparr: true, canOpenSettings }),
      ),
    );
    await openMenu(user);

    expect(notices()).toEqual([
      "Whisparr Sync setup is not finished. The Hard links check failed. Finish the setup in Settings → Extensions → Whisparr Sync.",
    ]);
    expect(
      within(noticeRegion()).queryAllByRole("link", {
        name: "Settings → Extensions → Whisparr Sync",
      }),
    ).toHaveLength(links);
  },
);

const NEEDS_CONFIGURE =
  "Your Cove account cannot change Whisparr. It needs permission to configure extensions.";

function studioForReader(scope: "futureScenes" | "allScenes" | null) {
  readAnswer = () => monitoringView({ monitored: scope !== null, scope });
  return withQueryClient(
    <WhisparrStudioActions studio={{ id: 1 }} />,
    createSetupQueryClient(SETUP_READY, { canChangeWhisparr: false, canOpenSettings: false }),
  );
}

test("an account that cannot configure extensions reads the scope and is offered no row", async () => {
  const user = userEvent.setup();
  render(studioForReader("futureScenes"));
  await openMenu(user);

  expect(screen.getByRole("term").textContent).toBe("Scope");
  expect(screen.getByRole("definition").textContent).toBe("New releases");
  expect(notices()).toEqual([NEEDS_CONFIGURE]);
  expect(screen.queryAllByRole("menuitemradio")).toEqual([]);
  expect(screen.getAllByRole("menuitem").map((row) => row.textContent)).toEqual(["Close"]);
});

test("a press Cove refuses for want of a permission names it and offers no Try again", async () => {
  const user = userEvent.setup();
  readAnswer = () => monitoringView({ monitored: true });
  jobAnswer = () => errorAnswer(403, permissionDenial("extensions.configure"));
  onRoute("GET", "access", { canChangeWhisparr: false, canOpenSettings: false });
  render(studio(1));

  await pressReflectOwned(user);

  await waitFor(() => {
    expect(notices()).toEqual([NEEDS_CONFIGURE]);
  });
  await user.click(control());
  expect(notices()).toEqual([NEEDS_CONFIGURE]);
  expect(screen.queryByRole("button", { name: TRY_AGAIN })).toBeNull();
});

async function pressReflectOwned(user: ReturnType<typeof userEvent.setup>): Promise<void> {
  await openMenu(user);
  await user.click(screen.getByRole("menuitem", { name: ACTION_REFLECT_OWNED }));
}

test("an action the server answered and refused states the reason, until the next gesture", async () => {
  const user = userEvent.setup();
  readAnswer = () => monitoringView({ monitored: true });
  jobAnswer = () => DECLINED;
  render(studio(1));

  await pressReflectOwned(user);

  await waitFor(() => {
    expect(notices()).toEqual([REFUSED]);
  });
  expect(posted()).toEqual(["entity/studio/1/reflect-owned"]);

  jobAnswer = () => STARTED;
  onRoute("GET", "job-status/job-1", jobStatus("running"));
  await pressReflectOwned(user);

  await waitFor(() => {
    expect(notices()).toEqual([
      "The job is running. Its result will be in Settings → Operations → Jobs.",
    ]);
  });
});

test.each([
  ["pending", "The job waits for other jobs. Its result will be in Settings → Operations → Jobs."],
  ["running", "The job is running. Its result will be in Settings → Operations → Jobs."],
] as const)("a %s job the action started is stated while it goes on", async (state, sentence) => {
  const user = userEvent.setup();
  readAnswer = () => monitoringView({ monitored: true });
  jobAnswer = () => STARTED;
  onRoute("GET", "job-status/job-1", jobStatus(state));
  render(studio(1));

  await pressReflectOwned(user);

  await waitFor(() => {
    expect(notices()).toEqual([sentence]);
  });
});

// Monitoring a scope changes the entity directly and starts no run, so the press states what it
// left.
test("a scope change that started no run states the scope it left", async () => {
  const user = userEvent.setup();
  changeAnswer = () => monitoringView({ monitored: true, scope: "futureScenes" });
  render(studio(1));
  await openMenu(user);

  await user.click(screen.getByRole("menuitem", { name: SCOPE_FUTURE_SCENES }));
  await confirm(SCOPE_FUTURE_SCENES, user);

  await waitFor(() => {
    expect(notices()).toEqual(["Monitored: new releases."]);
  });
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
  readAnswer = () => monitoringView({ monitored: true, scope: "allScenes" });
  render(studio(1));
  await openMenu(user);
  changeAnswer = () => {
    readAnswer = () => monitoringView();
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
  changeAnswer = () => {
    readAnswer = () => monitoringView({ monitored: true, scope: "allScenes" });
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
  changeAnswer = () => {
    readAnswer = () => monitoringView({ monitored: true, scope: "futureScenes" });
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
  readAnswer = () => monitoringView({ monitored: true, scope: "allScenes" });
  changeAnswer = () => Promise.reject(new Error("the connection dropped"));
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
  readAnswer = () => monitoringView({ monitored: true, scope: "allScenes" });
  render(studio(1));
  await openMenu(user);
  changeAnswer = () => monitoringRefused("didNotReachWhisparr");
  readAnswer = () => monitoringView();

  await user.click(screen.getByRole("menuitem", { name: UNMONITOR }));

  await screen.findByRole("menuitem", { name: SCOPE_ALL_SCENES });
  await answered();
  expect(notices()).toEqual([]);
});

// Monitor links files after Whisparr answers, so without that answer they are not linked.
test("Monitor whose answer Whisparr lost still says so over a monitored studio", async () => {
  const user = userEvent.setup();
  changeAnswer = () => {
    readAnswer = () => monitoringView({ monitored: true, scope: "allScenes" });
    return monitoringRefused("didNotReachWhisparr");
  };
  render(studio(1));

  await pressScope(SCOPE_ALL_SCENES, user);

  expect(
    await screen.findByRole("button", { name: "Whisparr: Monitored, all scenes" }),
  ).toBeTruthy();
  expect(notices()).toEqual([NOT_REACHED]);
});

// The change and the job it starts have one line between them: the change until the job fails.
test.each([
  [
    "stopped",
    jobStatus("cancelled", { summary: "2 files linked, then cancelled." }),
    "2 files linked, then cancelled.",
  ],
  [
    "failed with no summary",
    jobStatus("failed", { error: "Whisparr stopped answering." }),
    "Whisparr stopped answering.",
  ],
  [
    "left files unlinked",
    jobStatus("completed", { summary: "No files were linked.", entitiesRefused: 1 }),
    "No files were linked.",
  ],
])("a job started by Monitor that %s says so", async (_named, status, sentence) => {
  const user = userEvent.setup();
  changeAnswer = () => monitoringView({ monitored: true, scope: "allScenes", jobId: "job-1" });
  onRoute("GET", "job-status/job-1", status);
  render(studio(1));
  await openMenu(user);

  await user.click(screen.getByRole("menuitem", { name: SCOPE_ALL_SCENES }));
  await confirm(SCOPE_ALL_SCENES, user);

  await waitFor(() => {
    expect(notices()).toEqual([sentence]);
  });
});

test("a job started by Monitor that succeeds leaves the line about the change", async () => {
  const user = userEvent.setup();
  changeAnswer = () => monitoringView({ monitored: true, scope: "allScenes", jobId: "job-1" });
  onRoute("GET", "job-status/job-1", jobStatus("completed", { summary: "2 files linked." }));
  render(studio(1));
  await openMenu(user);

  await user.click(screen.getByRole("menuitem", { name: SCOPE_ALL_SCENES }));
  await confirm(SCOPE_ALL_SCENES, user);

  // The read after the answer, and the one after the job ended.
  await waitFor(() => {
    expect(reads()).toBe(3);
  });
  expect(notices()).toEqual(["Monitored: all scenes."]);
});

test("a run is followed to its end through a status read that got no answer", async () => {
  const user = userEvent.setup();
  readAnswer = () => monitoringView({ monitored: true });
  jobAnswer = () => STARTED;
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
  readAnswer = () => monitoringView({ monitored: true });
  jobAnswer = () => STARTED;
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

test("Add my scenes names the library path that has no root folder", async () => {
  const user = userEvent.setup();
  readAnswer = () => monitoringView({ monitored: true });
  jobAnswer = () => ({
    jobId: null,
    refusal: "noRootFolderInThisLibraryPath",
    goneQualityProfile: null,
    libraryPath: "/archive",
  });
  render(studio(1));
  await openMenu(user);

  await user.click(screen.getByRole("menuitem", { name: ACTION_ADD_ALL_MISSING }));

  await waitFor(() => {
    expect(notices()).toEqual([
      "Whisparr has no root folder for /archive. Add one in Whisparr's Settings → Media Management.",
    ]);
  });
});

test("a run that completed states its own result line and reads the entity again", async () => {
  const user = userEvent.setup();
  readAnswer = () => monitoringView({ monitored: true });
  jobAnswer = () => STARTED;
  onRoute("GET", "job-status/job-1", jobStatus("completed", { summary: "2 linked, 0 refused." }));
  render(studio(1));

  await pressReflectOwned(user);

  expect(await screen.findByText("2 linked, 0 refused.")).toBeTruthy();
  await waitFor(() => {
    expect(reads()).toBe(3);
  });
});

test.each([
  ["a failure", () => Promise.reject(new Error("nothing answered")), NOT_FINISHED],
  ["a refused action", () => DECLINED, REFUSED],
])("%s notice appears exactly once whichever way the menu is", async (_named, answer, sentence) => {
  const user = userEvent.setup();
  readAnswer = () => monitoringView({ monitored: true });
  jobAnswer = answer;
  render(studio(1));

  await pressReflectOwned(user);
  await waitFor(() => {
    expect(notices()).toEqual([sentence]);
  });

  // The notice stands outside the subtree inside the host's clipping hero.
  expect(screen.queryByRole("menu")).toBeNull();
  expect(control().parentElement?.contains(noticeRegion())).toBe(false);

  await user.click(control());

  // With the menu open the notice sits in the menu's own panel, above the rows and outside the
  // menu role, so a panel taller than the window does not scroll it out of sight.
  expect(notices()).toEqual([sentence]);
  const notice = noticeRegion();
  const menu = screen.getByRole("menu");
  expect(menu.contains(notice)).toBe(false);
  expect(notice.parentElement).toBe(menu.parentElement);
  expect(menu.compareDocumentPosition(notice) & Node.DOCUMENT_POSITION_PRECEDING).toBeGreaterThan(
    0,
  );
  expect(document.body.textContent.split(sentence)).toHaveLength(2);
});

test.each([
  [
    "a press elsewhere on the page",
    (user: ReturnType<typeof userEvent.setup>) => user.click(document.body),
  ],
  ["Escape", (user: ReturnType<typeof userEvent.setup>) => user.keyboard("{Escape}")],
])("the notice beneath the closed control goes at %s", async (_named, dismiss) => {
  const user = userEvent.setup();
  readAnswer = () => monitoringView({ monitored: true });
  jobAnswer = () => DECLINED;
  render(studio(1));
  await pressReflectOwned(user);
  await waitFor(() => {
    expect(notices()).toEqual([REFUSED]);
  });

  await dismiss(user);

  expect(notices()).toEqual([]);
});

test("a job that stops after its running notice was dismissed still says so", async () => {
  const user = userEvent.setup();
  readAnswer = () => monitoringView({ monitored: true });
  jobAnswer = () => STARTED;
  let state: BulkJobState = "running";
  onRoute("GET", "job-status/job-1", () => jobStatus(state));
  render(studio(1));
  await pressReflectOwned(user);
  await waitFor(() => {
    expect(notices()).toEqual([
      "The job is running. Its result will be in Settings → Operations → Jobs.",
    ]);
  });

  await user.click(document.body);
  expect(notices()).toEqual([]);
  state = "cancelled";

  await waitFor(
    () => {
      expect(notices()).toEqual(["The job was cancelled."]);
    },
    { timeout: 5_000 },
  );
});

test("a press refused for no quality profile keeps its reason after the read back", async () => {
  const user = userEvent.setup();
  changeAnswer = () => monitoringRefused("noQualityProfile");
  render(studio(1));
  await openMenu(user);

  await user.click(screen.getByRole("menuitem", { name: SCOPE_FUTURE_SCENES }));
  await confirm(SCOPE_FUTURE_SCENES, user);

  // The read that follows answers no refusal, because the read route composes no add.
  await waitFor(() => {
    expect(reads()).toBe(2);
  });
  await answered();
  expect(notices()).toEqual([INSTANCE_OFFERS_NO_QUALITY_PROFILE]);
});

test("a press refused because the chosen quality profile is gone names that profile", async () => {
  const user = userEvent.setup();
  changeAnswer = () =>
    monitoringView({
      present: null,
      refusal: "chosenQualityProfileGone",
      goneQualityProfile: "Any 1080p",
    });
  render(studio(1));
  await openMenu(user);

  await user.click(screen.getByRole("menuitem", { name: SCOPE_FUTURE_SCENES }));
  await confirm(SCOPE_FUTURE_SCENES, user);

  await waitFor(() => {
    expect(notices()).toEqual([
      "Any 1080p is no longer in Whisparr. Choose another quality profile in Settings → Extensions → Whisparr Sync.",
    ]);
  });
  await answered();
});

// The answer that is not an entity view, so the refusal is read off a second route's own type.
test("a refused add all missing states the reason, on an answer carrying no view at all", async () => {
  const user = userEvent.setup();
  readAnswer = () => monitoringView({ monitored: true });
  jobAnswer = () => DECLINED;
  render(studio(1));
  await openMenu(user);

  await user.click(screen.getByRole("menuitem", { name: ACTION_ADD_ALL_MISSING }));

  await waitFor(() => {
    expect(notices()).toEqual([REFUSED]);
  });
  await answered();
});

test("nothing pressed at all leaves no notice anywhere in the document", async () => {
  readAnswer = () => monitoringView({ monitored: true });
  render(studio(1));
  await answered();

  expect(notices()).toEqual([]);
});

// The menu is available, so nothing is stated in the control's own name. Beneath the control the
// sentence would stand on the page with no gesture behind it.
test("a read answering that the instance declined states that in the panel only", async () => {
  const user = userEvent.setup();
  readAnswer = () => monitoringRefused("instanceRefused");
  render(studio(1));
  await answered();

  expect(notices()).toEqual([]);
  expect(control().getAttribute("aria-label")).toBe("Whisparr: Unknown");

  await user.click(control());
  expect(notices()).toEqual([
    "Whisparr refused the request. The reason is in Whisparr's System → Log Files.",
  ]);
  expect(askAgainPanel().contains(noticeRegion())).toBe(true);
});

test("with nothing connected the control opens only the sentence that links to the settings tab", async () => {
  const user = userEvent.setup();
  readAnswer = () => monitoringRefused("notConfigured");
  render(
    withQueryClient(
      <WhisparrStudioActions studio={{ id: 1 }} />,
      createSetupQueryClient(
        setupFailing({
          kind: "connection",
          subject: null,
          reason: "notConfigured",
          agreement: null,
        }),
      ),
    ),
  );
  await answered();

  await user.click(control());

  expect(control().getAttribute("aria-label")).toBe("Whisparr: Not connected");
  expect(notices()).toEqual([
    "Whisparr is not connected. Connect it in Settings → Extensions → Whisparr Sync.",
  ]);
  expect(
    screen
      .getByRole("link", { name: "Settings → Extensions → Whisparr Sync" })
      .getAttribute("href"),
  ).toBe("/settings/whisparr-sync");
  expect(
    within(screen.getByRole("menu"))
      .getAllByRole("menuitem")
      .map((row) => row.textContent),
  ).toEqual(["Close"]);
});

test.each([
  // Whisparr was never asked, so the control does not call its state unknown.
  [
    "found no ID from the instance's source",
    monitoringRefused("noIdentityInThisNamespace", "stashDb"),
    "Whisparr: No usable ID",
    'This studio has no StashDB ID. Whisparr finds studios only by StashDB ID. Add it under "Remote IDs" in the studio\'s Edit dialog.',
  ],
  [
    "found IDs that disagree",
    monitoringRefused("severalIdentitiesInThisNamespace", "stashDb"),
    "Whisparr: No usable ID",
    'This studio has more than one StashDB ID. Remove the wrong ones under "Remote IDs" in the studio\'s Edit dialog.',
  ],
])(
  "a read that %s is named %s, and its press states why with nothing to choose",
  async (_named, answer, name, sentence) => {
    const user = userEvent.setup();
    readAnswer = () => answer;
    render(studio(1));

    const button = await screen.findByRole<HTMLButtonElement>("button", { name });
    expect(notices()).toEqual([]);

    await user.click(button);

    expect(notices()).toEqual([sentence]);
    expect(
      within(screen.getByRole("menu"))
        .getAllByRole("menuitem")
        .map((row) => row.textContent),
    ).toEqual(["Close"]);
  },
);

test("a read that did not reach Whisparr states it and offers to read again", async () => {
  const user = userEvent.setup();
  readAnswer = () => monitoringRefused("didNotReachWhisparr");
  render(studio(1));
  await user.click(await screen.findByRole("button", { name: "Whisparr: Unknown" }));

  expect(notices()).toEqual(["Cove could not reach Whisparr. Check that Whisparr is running."]);
  expect(within(askAgainPanel()).getAllByRole("button")).toHaveLength(1);

  answerSetupReadAgain();
  readAnswer = () => monitoringView();
  await user.click(screen.getByRole("button", { name: TRY_AGAIN }));

  expect(
    await screen.findByRole("menuitem", {
      name: (name) => name.startsWith(SCOPE_FUTURE_SCENES),
    }),
  ).toBeTruthy();
  // While the server holds a setup reading that found Whisparr unreachable, it answers every read
  // from it and sends nothing to Whisparr.
  expect(hostCalls.map((call) => `${call.method} ${call.route}`)).toEqual([
    "GET entity/studio/1/monitoring",
    "POST setup/read-again",
    "GET entity/studio/1/monitoring",
  ]);
});

test("a read that did not reach Whisparr is asked again until Whisparr answers", async () => {
  vi.useFakeTimers({ shouldAdvanceTime: true });
  try {
    readAnswer = () => monitoringRefused("didNotReachWhisparr");
    render(studio(1));
    await screen.findByRole("button", {
      name: (name) => name.startsWith("Whisparr: Unknown"),
    });

    readAnswer = () => monitoringView();
    await act(() => vi.advanceTimersByTimeAsync(5_000));

    expect(
      await screen.findByRole("button", { name: WHISPARR_IN_WHISPARR_NOT_MONITORED }),
    ).toBeTruthy();
    expect(reads()).toBe(2);
  } finally {
    vi.useRealTimers();
  }
});

test("a read that keeps not reaching Whisparr is asked a bounded number of times, then left", async () => {
  vi.useFakeTimers({ shouldAdvanceTime: true });
  try {
    readAnswer = () => monitoringRefused("didNotReachWhisparr");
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
  } finally {
    vi.useRealTimers();
  }
});

test("a setup reading whose connection check failed is read again until it passes", async () => {
  const newReleasesRow = () =>
    screen.getByRole<HTMLButtonElement>("menuitem", {
      name: (name) => name.startsWith(SCOPE_FUTURE_SCENES),
    });
  vi.useFakeTimers({ shouldAdvanceTime: true });
  try {
    const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime });
    const unreached = setupFailing({
      kind: "connection",
      subject: null,
      reason: "unreachable",
      agreement: null,
    });
    render(
      withQueryClient(
        <WhisparrStudioActions studio={{ id: 1 }} />,
        createSetupQueryClient(unreached),
      ),
    );
    answerSetup(SETUP_READY);
    await openMenu(user);
    expect(isUnavailable(newReleasesRow())).toBe(true);

    await act(() => vi.advanceTimersByTimeAsync(5_000));

    await waitFor(() => {
      expect(isUnavailable(newReleasesRow())).toBe(false);
    });
    expect(callsTo("GET", "setup")).toHaveLength(1);
  } finally {
    vi.useRealTimers();
  }
});

test("a setup reading whose key was turned down is not read again", async () => {
  vi.useFakeTimers({ shouldAdvanceTime: true });
  try {
    const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime });
    const rejected = setupFailing({
      kind: "connection",
      subject: null,
      reason: "keyRejected",
      agreement: null,
    });
    render(
      withQueryClient(
        <WhisparrStudioActions studio={{ id: 1 }} />,
        createSetupQueryClient(rejected),
      ),
    );
    await openMenu(user);

    await act(() => vi.advanceTimersByTimeAsync(5_000));

    expect(callsTo("GET", "setup")).toHaveLength(0);
  } finally {
    vi.useRealTimers();
  }
});

test("a read back that fails keeps the state it had on screen", async () => {
  const user = userEvent.setup();
  readAnswer = () => monitoringView({ monitored: true });
  jobAnswer = () => STARTED;
  onRoute("GET", "job-status/job-1", jobStatus("running"));
  render(studio(1));
  await openMenu(user);

  readAnswer = () => Promise.reject(new Error("nothing answered"));
  await user.click(screen.getByRole("menuitem", { name: ACTION_REFLECT_OWNED }));
  // The read back, and the one retry Cove's client makes of a failed read.
  await waitFor(() => {
    expect(reads()).toBe(3);
  });
  await answered();

  expect(control().getAttribute("aria-label")).toBe(WHISPARR_MONITORED);
  expect(glyphs()).toBe(2);
});

const PAGES = [
  ["studio", (id: number) => <WhisparrStudioActions studio={{ id }} />],
  ["performer", (id: number) => <WhisparrPerformerActions performer={{ id }} />],
] as const;

// The host keeps this component across a navigation between two entity pages, so an action started
// on the first can settle after the second has mounted.
test.each(PAGES)(
  "an action settling for a %s no longer on screen shows only when the reader comes back to it",
  async (kind, page) => {
    const user = userEvent.setup();
    const answer = Promise.withResolvers<Sent<AddAllMissingEnqueued>>();
    jobAnswer = () => answer.promise;
    readAnswer = () => monitoringView({ kind, monitored: true });
    const client = createSetupQueryClient();
    const { rerender } = render(withQueryClient(page(1), client));

    await pressReflectOwned(user);
    rerender(withQueryClient(page(42), client));

    // The second entity's own read, and its control pressable although the first one's action is out.
    await waitFor(() => {
      expect(callsTo("GET", `entity/${kind}/42/monitoring`)).toHaveLength(1);
    });
    await answered();

    // The first entity's answer invalidates its own read, which is how its settling is observed.
    answer.resolve(DECLINED);
    await waitFor(() => {
      expect(
        client.getQueryState(whisparrSyncGetMonitoringQueryKey({ path: { kind, coveId: 1 } }))
          ?.isInvalidated,
      ).toBe(true);
    });

    expect(notices()).toEqual([]);
    expect(callsTo("GET", `entity/${kind}/42/monitoring`)).toHaveLength(1);

    rerender(withQueryClient(page(1), client));
    expect(notices()).toEqual([REFUSED]);
  },
);

test.each(PAGES)(
  "a confirmation opened for one %s does not stay open over another",
  async (kind, page) => {
    const user = userEvent.setup();
    readAnswer = () => monitoringView({ kind });
    const client = createSetupQueryClient();
    const { rerender } = render(withQueryClient(page(1), client));
    await openMenu(user);
    await user.click(
      screen.getByRole("menuitem", { name: kind === "studio" ? SCOPE_ALL_SCENES : MONITOR }),
    );
    expect(screen.getByRole("dialog")).toBeTruthy();

    rerender(withQueryClient(page(42), client));

    expect(screen.queryByRole("dialog")).toBeNull();
  },
);

// The Missing tab beside the control lists what the reader does not own, which every verb changes.
test("an action that was carried out has the Missing tab of that entity alone read again", async () => {
  const user = userEvent.setup();
  readAnswer = () => monitoringView({ monitored: true });
  jobAnswer = () => STARTED;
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

// A performer has no narrower scope, so its confirmation names no way back to one.
test("a performer's Monitor asks before it sends and says nothing about narrowing a scope", async () => {
  const user = userEvent.setup();
  readAnswer = () => monitoringView({ kind: "performer" });
  render(
    withQueryClient(<WhisparrPerformerActions performer={{ id: 7 }} />, createSetupQueryClient()),
  );
  await openMenu(user);

  await user.click(screen.getByRole("menuitem", { name: MONITOR }));

  const dialog = screen.getByRole("dialog", { name: MONITOR });
  expect(
    within(dialog).getByText(
      "New and older scenes that you do not have download when your indexers offer them. Scenes on Whisparr's exclusion list stay excluded.",
    ),
  ).toBeTruthy();
  expect(posted()).toEqual([]);
});

test("All Scenes asks before it sends over a closed menu, and a cancel sends nothing and returns to the control", async () => {
  const user = userEvent.setup();
  render(studio(42));
  await openMenu(user);

  await user.click(screen.getByRole("menuitem", { name: SCOPE_ALL_SCENES }));

  const dialog = screen.getByRole("dialog", { name: SCOPE_ALL_SCENES });
  expect(screen.queryByRole("menu")).toBeNull();
  expect(
    within(dialog).getByText(
      "New and older scenes that you do not have download when your indexers offer them. Scenes on Whisparr's exclusion list stay excluded. Monitor new releases does not stop the older ones.",
    ),
  ).toBeTruthy();
  expect(posted()).toEqual([]);

  await user.click(within(dialog).getByRole("button", { name: "Cancel" }));

  expect(screen.queryByRole("dialog")).toBeNull();
  expect(posted()).toEqual([]);
  expect(document.activeElement).toBe(control());
});

test("standing by All Scenes posts the scope the row carries", async () => {
  const user = userEvent.setup();
  render(studio(42));
  await openMenu(user);

  await user.click(screen.getByRole("menuitem", { name: SCOPE_ALL_SCENES }));
  await user.click(
    within(screen.getByRole("dialog")).getByRole("button", { name: SCOPE_ALL_SCENES }),
  );

  expect(callsTo("POST", "entity/studio/42/monitor").map((call) => call.body)).toEqual([
    { scope: "allScenes" },
  ]);
  expect(screen.queryByRole("dialog")).toBeNull();
  expect(screen.queryByRole("menu")).toBeNull();
});

// Each starts downloads or cannot be undone from Cove, so a single studio asks first, as a
// selection does.
test.each([
  [
    SCOPE_FUTURE_SCENES,
    "New scenes download when your indexers offer them. Older scenes that Whisparr does not have go on its exclusion list, and Monitor all scenes does not remove them. Older scenes that it already monitors can still download.",
  ],
  [
    "Search all monitored",
    "Whisparr searches for every scene it monitors for this studio and downloads what it finds. That can include better files for scenes you have.",
  ],
])("%s asks before it sends, and a cancel sends nothing", async (label, message) => {
  const user = userEvent.setup();
  readAnswer = () => monitoringView({ monitored: true, scope: "allScenes" });
  render(studio(42));
  await openMenu(user);

  await user.click(
    screen.getByRole(label === SCOPE_FUTURE_SCENES ? "menuitemradio" : "menuitem", { name: label }),
  );

  const dialog = screen.getByRole("dialog", { name: label });
  expect(dialog.textContent).toContain(message);
  await user.click(within(dialog).getByRole("button", { name: "Cancel" }));

  expect(screen.queryByRole("dialog")).toBeNull();
  expect(posted()).toEqual([]);
});

// The page can move the control with no scroll and no resize, such as when an image above it loads.
test("an outcome is drawn beneath the control where it is now, not where it was at first", async () => {
  const user = userEvent.setup();
  changeAnswer = () => monitoringView({ monitored: true, scope: "futureScenes" });
  render(studio(1));
  await openMenu(user);
  control().getBoundingClientRect = () => new DOMRect(400, 300, 40, 40);

  await user.click(screen.getByRole("menuitem", { name: SCOPE_FUTURE_SCENES }));
  await confirm(SCOPE_FUTURE_SCENES, user);
  await screen.findByText("Monitored: new releases.");

  expect(noticeRegion().parentElement?.style.top).toBe("344px");
});
