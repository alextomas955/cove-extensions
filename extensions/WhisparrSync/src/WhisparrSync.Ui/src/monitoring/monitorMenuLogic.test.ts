import { readFileSync } from "node:fs";
import path from "node:path";
import { describe, expect, it } from "vitest";
import type { EntityMonitoringView, MonitorRefusalKind, MonitorScope } from "../wire";
import { SCOPE_ALL_SCENES, SCOPE_FUTURE_SCENES, WAITING_FOR_WHISPARR } from "../common/ui/copy";
import { setupStateOf, type SetupState } from "../common/lib/setupLogic";
import { monitoringView, SETUP_READY, setupFailing } from "../common/lib/testAnswers";
import { membersOf } from "../common/lib/totalTableLogic";
import {
  cannotBeUndone,
  menuState,
  monitorConfirmation,
  monitorMenu,
  readFailedMenu,
  routeFor,
  type MonitorActionRoute,
  type MonitorMenu,
  type MonitorMenuItem,
  type SecondaryAction,
  type SelectableKind,
} from "./monitorMenuLogic";
import { bulkMonitorActions, selectionTitle } from "./bulkMonitorLogic";
import { controlNotice, type MonitorActionAnswer, type MonitorPress } from "./monitorPressLogic";
import type { FollowedRun } from "../common/lib/runReport";

const READY = setupStateOf(SETUP_READY, null);
const WEBHOOK_FAILS = setupStateOf(
  setupFailing({ kind: "callback", subject: null, reason: "notRegistered", agreement: null }),
  null,
);

// The kinds the menu is opened from. A tag has no Whisparr entry.
const ENTITY_KINDS: readonly SelectableKind[] = ["studio", "performer"];

// What each kind states about a studio whose answer named no source, after an action, transcribed
// by hand from the copy table. Importing the constants would make this table agree with the record
// under test.
//
// Typed over the wire union, so a kind added to the enum fails the build here.
const EXPECTED_NOTICE: Record<MonitorRefusalKind, string | null> = {
  none: null,
  notConfigured: "Whisparr is not connected. Connect it in Settings → Extensions → Whisparr Sync.",
  callerMayNotReachThisEntity:
    "Your Cove account does not have access to this studio. Nothing was changed.",
  noIdentityInThisNamespace:
    'This studio has no ID from the metadata source Whisparr uses. Add it under "Remote IDs" in the studio\'s Edit dialog.',
  severalIdentitiesInThisNamespace:
    'This studio has IDs from the metadata source Whisparr uses that disagree. Remove the wrong ones under "Remote IDs" in the studio\'s Edit dialog.',
  noQualityProfile: "Whisparr has no quality profile. Add one in Whisparr's Settings → Profiles.",
  noRootFolder: "Whisparr has no root folder. Add one in Whisparr's Settings → Media Management.",
  noAgreedRootForThisEntity:
    'Cove does not know this folder\'s path in Whisparr. Enter it under "Library paths" in Settings → Extensions → Whisparr Sync.',
  noRootFolderInThisLibraryPath:
    "Whisparr has no root folder for /archive. Add one in Whisparr's Settings → Media Management.",
  chosenQualityProfileGone:
    "Any 1080p is no longer in Whisparr. Choose another quality profile in Settings → Extensions → Whisparr Sync.",
  didNotReachWhisparr: "Cove could not reach Whisparr. Check that Whisparr is running.",
  instanceRefused: "Whisparr refused the change. The reason is in Whisparr's System → Log Files.",
  answerTooLargeToRead: "Whisparr's answer is too large for Cove to read. Reload the page.",
  metadataSourceNotRead: "Cove could not read which metadata source Whisparr uses.",
  instanceHoldsNoSuchEntity: "This is no longer in Whisparr. Reload the page.",
  instanceDidNotReportTheChange:
    "Whisparr accepted the change but does not show it yet. Reload the page.",
};

// A read changed nothing, so the sentences that speak of a change read differently.
const EXPECTED_READ_NOTICE: Record<MonitorRefusalKind, string | null> = {
  ...EXPECTED_NOTICE,
  callerMayNotReachThisEntity: "Your Cove account does not have access to this studio.",
  instanceRefused: "Whisparr refused the request. The reason is in Whisparr's System → Log Files.",
};

const MONITOR_REFUSAL_KINDS = membersOf(EXPECTED_NOTICE);

/** What the control states of `press`, by default for a studio with no read behind it. */
function noticeOf(press: MonitorPress, about: Partial<Parameters<typeof controlNotice>[1]> = {}) {
  return controlNotice(press, {
    kind: "studio",
    view: null,
    menuReason: null,
    run: null,
    ...about,
  });
}

/** What it states once the server answered a press on `verb`. */
function noticeAfter(
  verb: MonitorActionRoute,
  answer: MonitorActionAnswer,
  about: { run?: FollowedRun; kind?: SelectableKind } = {},
) {
  return noticeOf(
    { kind: "answered", sent: { verb, scope: null, alreadyShown: false }, answer },
    about,
  );
}

// An entity Whisparr monitors is one it holds, so a monitored view is held unless a test says not.
function view(
  over: Partial<EntityMonitoringView> & { kind: SelectableKind },
): EntityMonitoringView & { kind: SelectableKind } {
  return { ...monitoringView({ present: over.monitored === true }), ...over };
}

/** The menu for an entity, for an account that can change Whisparr with every setup check passing. */
function menuFor(
  over: Parameters<typeof view>[0],
  {
    inFlight = false,
    setup = READY,
    canChange = true,
  }: { inFlight?: boolean; setup?: SetupState; canChange?: boolean } = {},
): MonitorMenu {
  return monitorMenu(view(over), inFlight, setup, canChange);
}

function secondaries(items: readonly MonitorMenuItem[]): readonly SecondaryAction[] {
  return items.flatMap((item) => (item.item === "secondary" ? [item.action] : []));
}

function scopeLabels(items: readonly MonitorMenuItem[]): readonly string[] {
  return items.flatMap((item) => (item.item === "scope" ? [item.label] : []));
}

function selectedScopes(items: readonly MonitorMenuItem[]): readonly string[] {
  return items.flatMap((item) => (item.item === "scope" && item.selected ? [item.label] : []));
}

describe("the item set is written down for every combination the wire enums allow", () => {
  it("offers no secondary action while Whisparr does not hold the entity, or its answer did not say", () => {
    for (const kind of ENTITY_KINDS) {
      for (const present of [false, null]) {
        const menu = menuFor({ kind, present, monitored: false });
        expect(secondaries(menu.items), `${kind} ${String(present)}`).toEqual([]);
      }
    }
  });

  // An add without monitoring: Whisparr holds the catalogue and wants none of it.
  it("offers all three secondary actions on a held entity it does not monitor", () => {
    for (const kind of ENTITY_KINDS) {
      const menu = menuFor({ kind, present: true, monitored: false });
      expect(secondaries(menu.items), kind).toEqual([
        "addAllMissing",
        "reflectOwned",
        "searchAllMonitored",
      ]);
    }
  });

  it("offers no unmonitor row on an entity it does not monitor", () => {
    for (const kind of ENTITY_KINDS) {
      for (const present of [false, true, null]) {
        const menu = menuFor({ kind, present, monitored: false });

        expect(
          menu.items.some((item) => item.item === "unmonitor"),
          `${kind} ${String(present)}`,
        ).toBe(false);
      }
    }
  });

  it("states what each secondary action does", () => {
    const menu = menuFor({ kind: "studio", monitored: true });

    expect(menu.items.flatMap((item) => (item.item === "secondary" ? [item.detail] : []))).toEqual([
      "Adds and links your scenes that Whisparr does not have. Nothing is downloaded.",
      "Tells Whisparr which of its scenes you have. Nothing is downloaded.",
      "Whisparr searches now and downloads what it finds.",
    ]);
  });

  it("offers all three secondary actions on every monitored entity", () => {
    for (const kind of ENTITY_KINDS) {
      const menu = menuFor({ kind, monitored: true });
      expect(secondaries(menu.items), kind).toEqual([
        "addAllMissing",
        "reflectOwned",
        "searchAllMonitored",
      ]);
    }
  });
});

describe("the studio menu", () => {
  it("holds only the two scope options while Whisparr does not have it", () => {
    const menu = menuFor({ kind: "studio", monitored: false });

    expect(menu.items.map((item) => item.item)).toEqual(["scope", "scope"]);
  });

  it("holds the scope pair, the unmonitor item and the three actions once it is monitored", () => {
    const menu = menuFor({ kind: "studio", monitored: true });

    expect(menu.items.map((item) => item.item)).toEqual([
      "scope",
      "scope",
      "unmonitor",
      "secondary",
      "secondary",
      "secondary",
    ]);
  });

  it("names the three actions against hand-written literals", () => {
    const menu = menuFor({ kind: "studio", monitored: true });

    expect(menu.items.flatMap((item) => (item.item === "secondary" ? [item.label] : []))).toEqual([
      "Add my scenes",
      "Link my files",
      "Search all monitored",
    ]);
  });

  it("offers the unmonitor item under the menu's own name for that verb", () => {
    const menu = menuFor({ kind: "studio", monitored: true });
    const unmonitor = menu.items.find((item) => item.item === "unmonitor");

    expect(unmonitor?.label).toBe("Unmonitor");
    expect(unmonitor?.reason).toBeNull();
  });
});

describe("the scope pair", () => {
  it("reads the narrower scope first, whatever the state", () => {
    for (const monitored of [false, true]) {
      const menu = menuFor({ kind: "studio", monitored });

      expect(scopeLabels(menu.items), String(monitored)).toEqual([
        SCOPE_FUTURE_SCENES,
        SCOPE_ALL_SCENES,
      ]);
    }
  });

  // A held entity can carry a date gate while unmonitored, so the read's scope is not enough.
  it("offers the scopes as two ways to start while the entity is not monitored, whatever scope the read reported", () => {
    for (const scope of [null, "futureScenes", "allScenes"] as const) {
      const menu = menuFor({ kind: "studio", present: true, monitored: false, scope });

      expect(
        menu.items.flatMap((item) => (item.item === "scope" ? [item.selected] : [])),
        String(scope),
      ).toEqual([null, null]);
    }
  });

  it("marks the scope the read reported once the entity is monitored", () => {
    const marked = (scope: MonitorScope) =>
      selectedScopes(menuFor({ kind: "studio", monitored: true, scope }).items);

    expect(marked("allScenes")).toEqual([SCOPE_ALL_SCENES]);
    expect(marked("futureScenes")).toEqual([SCOPE_FUTURE_SCENES]);
  });

  it("marks no scope at all on a monitored entity whose read reported none", () => {
    const menu = menuFor({ kind: "studio", monitored: true, scope: null });

    expect(selectedScopes(menu.items)).toEqual([]);
  });
});

describe("a performer", () => {
  it("is offered one plain monitor item and no scope option at all", () => {
    const menu = menuFor({ kind: "performer", monitored: false });

    expect(scopeLabels(menu.items)).toEqual([]);
    expect(menu.items.map((item) => item.item)).toEqual(["monitor"]);
  });

  it("names that one item for the verb rather than for a scope it is not offered", () => {
    const menu = menuFor({ kind: "performer", monitored: false });
    const monitor = menu.items.find((item) => item.item === "monitor");

    expect(monitor?.label).toBe("Monitor");
  });
});

describe("one refusal, one sentence", () => {
  // A studio whose answer named no source. The next test pins the sentences that name one.
  it("gives every refused read its own sentence and no row", () => {
    for (const kind of MONITOR_REFUSAL_KINDS.filter((one) => one !== "none")) {
      const menu = menuFor({
        kind: "studio",
        refusal: kind,
        goneQualityProfile: "Any 1080p",
        libraryPath: "/archive",
      });

      expect(menu.reason?.sentence, kind).toBe(EXPECTED_READ_NOTICE[kind]);
      expect(menu.items, kind).toEqual([]);
    }
  });

  it.each([
    [
      "noIdentityInThisNamespace",
      'This performer has no ThePornDB ID. Whisparr finds performers only by ThePornDB ID. Add it under "Remote IDs" in the performer\'s Edit dialog.',
    ],
    [
      "severalIdentitiesInThisNamespace",
      'This performer has more than one ThePornDB ID. Remove the wrong ones under "Remote IDs" in the performer\'s Edit dialog.',
    ],
    ["callerMayNotReachThisEntity", "Your Cove account does not have access to this performer."],
  ] as const)(
    "states %s against the entity and the source its answer named",
    (refusal, sentence) => {
      const menu = menuFor({ kind: "performer", refusal, source: "thePornDb" });

      expect(menu.reason?.sentence).toBe(sentence);
    },
  );

  it("offers to read again only where Whisparr can answer differently", () => {
    const offered = MONITOR_REFUSAL_KINDS.filter(
      (refusal) => menuFor({ kind: "studio", refusal }).offersReadAgain,
    );

    expect(offered).toEqual(["didNotReachWhisparr", "instanceRefused"]);
  });

  it("names the refused API key as the setup does, and offers no new read for it", () => {
    const keyRefused =
      "Whisparr refused the API key. Copy the key from Whisparr's Settings → General into Settings → Extensions → Whisparr Sync.";
    const refused = view({ kind: "studio", refusal: "instanceRefused" });

    const menu = monitorMenu(
      refused,
      false,
      setupStateOf(
        setupFailing({ kind: "connection", subject: null, reason: "keyRejected", agreement: null }),
        null,
      ),
      true,
    );
    expect(menu.reason).toEqual({ kind: "problem", sentence: keyRefused });
    expect(menu.offersReadAgain).toBe(false);

    expect(monitorMenu(refused, false, WEBHOOK_FAILS, true).reason?.sentence).toBe(
      EXPECTED_READ_NOTICE.instanceRefused,
    );
  });

  it("states a missing permission as a permission, and every other refusal as a problem", () => {
    const kindOf = (refusal: MonitorRefusalKind) =>
      menuFor({ kind: "studio", refusal }).reason?.kind;

    expect(kindOf("callerMayNotReachThisEntity")).toBe("permission");
    expect(kindOf("notConfigured")).toBe("problem");
    expect(kindOf("didNotReachWhisparr")).toBe("problem");
  });

  it("states a read that got no answer, and offers to read again unless Cove refused it", () => {
    expect(readFailedMenu("studio", false)).toEqual({
      reason: { kind: "problem", sentence: "Cove could not read this studio from Whisparr." },
      items: [],
      offersReadAgain: true,
    });
    expect(readFailedMenu("performer", true)).toEqual({
      reason: {
        kind: "permission",
        sentence:
          "Your Cove account cannot read Whisparr status. It needs the Videos view permission.",
      },
      items: [],
      offersReadAgain: false,
    });
  });
});

describe("an account that cannot change Whisparr", () => {
  it("is offered no row and is told which permission it needs", () => {
    for (const setup of [READY, WEBHOOK_FAILS]) {
      expect(menuFor({ kind: "studio", monitored: true }, { setup, canChange: false })).toEqual({
        reason: {
          kind: "permission",
          sentence:
            "Your Cove account cannot change Whisparr. It needs permission to configure extensions.",
        },
        items: [],
        offersReadAgain: false,
      });
    }
  });
});

describe("the state beside the menu's heading", () => {
  it.each([
    ["monitored", view({ kind: "studio", monitored: true })],
    ["unmonitored", view({ kind: "studio", present: true })],
    ["notAdded", view({ kind: "studio", present: false })],
    ["statusUnknown", view({ kind: "studio", refusal: "didNotReachWhisparr" })],
    // Whisparr was not asked about these.
    [null, view({ kind: "studio", refusal: "notConfigured" })],
    [null, view({ kind: "studio", refusal: "noIdentityInThisNamespace" })],
    [null, view({ kind: "studio", refusal: "severalIdentitiesInThisNamespace" })],
    [null, view({ kind: "studio", refusal: "callerMayNotReachThisEntity" })],
  ] as const)("is %s for %o", (state, answer) => {
    expect(menuState(answer, false)).toBe(state);
  });

  it("is unknown after a read that got no answer, and absent before one", () => {
    expect(menuState(null, true)).toBe("statusUnknown");
    expect(menuState(null, false)).toBeNull();
  });
});

describe("what an action refusal states", () => {
  it("gives every refused action its sentence, stated against the entity the action was for", () => {
    for (const refusal of MONITOR_REFUSAL_KINDS.filter((one) => one !== "none")) {
      const answer = { refusal, goneQualityProfile: "Any 1080p", libraryPath: "/archive" };
      expect(noticeAfter("add-all-missing", answer), refusal).toEqual({
        mark: "problem",
        sentence: EXPECTED_NOTICE[refusal],
      });
    }
  });
});

describe("what a press that brought no answer states", () => {
  const sent = { verb: "unmonitor", scope: null, alreadyShown: false } as const;

  it("is nothing before a press, and a wait while one is on its way", () => {
    expect(noticeOf({ kind: "atRest" })).toBeNull();
    expect(noticeOf({ kind: "inFlight", sent })).toEqual({
      mark: "busy",
      sentence: WAITING_FOR_WHISPARR,
    });
  });

  // Cove did not take it, so the reading behind the menu says why.
  it.each([
    ["problem", "problem"],
    ["permission", "problem"],
    ["busy", "busy"],
  ] as const)("is the menu's own reason, a %s, where Cove refused it", (kind, mark) => {
    const press = { kind: "refused", sent, by: "setup" } as const;

    expect(noticeOf(press, { menuReason: { kind, sentence: "Why." } })).toEqual({
      mark,
      sentence: "Why.",
    });
    expect(noticeOf(press)).toBeNull();
  });

  it("is that the change did not finish, unless the read shows it made in full", () => {
    const press = { kind: "unanswered", sent } as const;
    const unfinished = {
      mark: "problem",
      sentence: "Cove could not finish the change. Try again.",
    };
    const shown = view({ kind: "studio", present: true });

    expect(noticeOf(press, { view: shown })).toBeNull();
    expect(noticeOf(press, { view: view({ kind: "studio", monitored: true }) })).toEqual(
      unfinished,
    );
    expect(
      noticeOf({ kind: "unanswered", sent: { ...sent, alreadyShown: true } }, { view: shown }),
    ).toEqual(unfinished);
  });
});

describe("what the control says about a run the last action started", () => {
  it.each([
    [
      { state: "pending" } as const,
      {
        mark: "busy",
        sentence:
          "The job waits for other jobs. Its result will be in Settings → Operations → Jobs.",
      },
    ],
    [
      { state: "running" } as const,
      {
        mark: "busy",
        sentence: "The job is running. Its result will be in Settings → Operations → Jobs.",
      },
    ],
    [
      { state: "ended", tone: "info", line: "3 files linked." } as const,
      { mark: "info", sentence: "3 files linked." },
    ],
    [
      { state: "ended", tone: "problem", line: "3 files linked, 1 not imported." } as const,
      { mark: "problem", sentence: "3 files linked, 1 not imported." },
    ],
    [
      { state: "ended", tone: "failed", line: "No files were linked." } as const,
      { mark: "problem", sentence: "No files were linked." },
    ],
  ])("states %o as its own line", (run, expected) => {
    expect(noticeAfter("reflect-owned", { refusal: "none" }, { run })).toEqual(expected);
  });
});

describe("what the control says about a change that started no run", () => {
  it.each([
    ["studio", "monitor", { monitored: true, scope: "futureScenes" }, "Monitored: new releases."],
    ["studio", "scope", { monitored: true, scope: "allScenes" }, "Monitored: all scenes."],
    // A performer has no narrower scope, so its answer names none.
    ["performer", "monitor", { monitored: true, scope: null }, "Monitored: all scenes."],
    [
      "studio",
      "unmonitor",
      { present: true, monitored: false },
      "Whisparr stopped monitoring this studio.",
    ],
    ["performer", "search-all-monitored", {}, "Whisparr is searching for the monitored scenes."],
  ] as const)("states what a %s's %s left", (kind, verb, answer, sentence) => {
    expect(noticeAfter(verb, { refusal: "none", ...answer }, { kind })).toEqual({
      mark: "done",
      sentence,
    });
  });
});

it("does not say that Whisparr stopped monitoring an item it no longer has", () => {
  const answer = { refusal: "none", present: false, monitored: false } as const;

  expect(noticeAfter("unmonitor", answer)).toEqual({
    mark: "info",
    sentence: "This is no longer in Whisparr. Reload the page.",
  });
});

it("says that a scope change did not start monitoring a studio Whisparr no longer monitors", () => {
  expect(noticeAfter("scope", { refusal: "none", monitored: false, scope: null })).toEqual({
    mark: "problem",
    sentence: "Whisparr does not monitor this studio now. Select the row again to monitor it.",
  });
});

describe("an action already on its way", () => {
  it("disables every item and says what is being waited for", () => {
    for (const kind of ENTITY_KINDS) {
      for (const monitored of [false, true]) {
        const menu = menuFor({ kind, monitored }, { inFlight: true });

        expect(menu.items.length, `${kind} ${String(monitored)}`).toBeGreaterThan(0);
        for (const item of menu.items) {
          expect(item.reason, `${kind} ${item.label}`).toBe(WAITING_FOR_WHISPARR);
        }
      }
    }
  });
});

describe("a setup check that fails", () => {
  const SETUP_FAILED =
    "Whisparr Sync setup is not finished. The Import webhook check failed. Finish the setup in Settings → Extensions → Whisparr Sync.";

  // The server refuses every verb until the setup passes, and a wait clears on its own, so the setup
  // reason is the one each row states.
  it("disables every item with its reason, ahead of an action on its way", () => {
    for (const kind of ENTITY_KINDS) {
      for (const inFlight of [false, true]) {
        const menu = menuFor(
          { kind, present: true, monitored: true },
          { inFlight, setup: WEBHOOK_FAILS },
        );

        expect(menu.items.length, kind).toBeGreaterThan(0);
        for (const item of menu.items) {
          expect(item.reason, `${kind} ${item.label}`).toBe(SETUP_FAILED);
        }
        expect(menu.reason, kind).toEqual({ kind: "problem", sentence: SETUP_FAILED });
      }
    }
  });

  it("states a check still on its way as a wait", () => {
    expect(menuFor({ kind: "studio" }, { setup: setupStateOf(undefined, null) }).reason?.kind).toBe(
      "busy",
    );
  });
});

describe("the verbs this build carries out", () => {
  function secondaryItem(action: SecondaryAction): MonitorMenuItem {
    const menu = menuFor({ kind: "studio", monitored: true });
    const item = menu.items.find((entry) => entry.item === "secondary" && entry.action === action);
    if (item === undefined) throw new Error(`the menu offers no ${action} row`);
    return item;
  }

  // Whether a route exists is a fact about the server that the browser cannot see: an item wired to
  // a route nobody mounted posts into a 404, and a route with no item is a verb no reader can reach.
  // Both read as nothing happening. The wire document is emitted from the shipped route
  // registrations, so it is the one place that knows.
  function mountedVerbs(): string[] {
    const wireDocument = path.resolve(import.meta.dirname, "../../../../wire/openapi.json");
    const document = JSON.parse(readFileSync(wireDocument, "utf8")) as {
      paths: Record<string, Record<string, unknown>>;
    };
    return Object.entries(document.paths)
      .filter(([, methods]) => "post" in methods)
      .map(([route]) => /\/entity\/\{kind\}\/\{coveId\}\/([A-Za-z-]+)$/.exec(route)?.[1])
      .filter((verb): verb is string => verb !== undefined)
      .sort();
  }

  // Every verb a menu item reaches, over both kinds Whisparr holds an entry for, monitored or not.
  function offeredVerbs(): string[] {
    const verbs = new Set<string>();
    for (const kind of ENTITY_KINDS) {
      for (const monitored of [false, true]) {
        for (const item of menuFor({ kind, present: true, monitored }).items) {
          verbs.add(routeFor(item, monitored));
        }
      }
    }
    return [...verbs].sort();
  }

  it("reaches every verb the server mounts and no other", () => {
    expect(offeredVerbs()).toEqual(mountedVerbs());
  });

  it("carries reflect owned out at its own route", () => {
    const reflect = secondaryItem("reflectOwned");

    expect(reflect.reason).toBeNull();
    expect(routeFor(reflect, true)).toBe("reflect-owned");
  });

  it("carries search all monitored out at its own route", () => {
    const search = secondaryItem("searchAllMonitored");

    expect(search.reason).toBeNull();
    expect(routeFor(search, true)).toBe("search-all-monitored");
  });

  it("carries add all missing out at its own route", () => {
    const addAllMissing = secondaryItem("addAllMissing");

    expect(addAllMissing.reason).toBeNull();
    expect(routeFor(addAllMissing, true)).toBe("add-all-missing");
  });

  // The bulk route declares no verb reaching either, though the entity menu carries both out.
  it("offers neither add all missing nor reflect owned to a selection", () => {
    for (const kind of ENTITY_KINDS) {
      expect(
        bulkMonitorActions(kind).filter(
          (action) =>
            action.key === "secondary:addAllMissing" || action.key === "secondary:reflectOwned",
        ),
        kind,
      ).toEqual([]);
    }
  });

  // The search is the one row here that makes Whisparr download, so it does not sit where the
  // cursor lands on the way to a cheaper one.
  it("offers the search verb to a selection, after the rows that only set flags", () => {
    for (const kind of ENTITY_KINDS) {
      const keys = bulkMonitorActions(kind).map((action) => action.key);

      expect(keys.at(-1), kind).toBe("secondary:searchAllMonitored");
      expect(
        keys.filter((key) => key === "secondary:searchAllMonitored"),
        kind,
      ).toHaveLength(1);
    }
  });
});

// Copied from the copy table for one entity, so a row confirmed with the wrong sentence fails.
const ALL_SCENES_FOR_ONE =
  "New and older scenes that you do not have download when your indexers offer them. Scenes on Whisparr's exclusion list stay excluded.";
const NOT_UNDONE = "Monitor new releases does not stop the older ones.";
const NEW_RELEASES_FOR_ONE =
  "New scenes download when your indexers offer them. Older scenes that Whisparr does not have go on its exclusion list, and Monitor all scenes does not remove them. Older scenes that it already monitors can still download.";

describe("the rows that are confirmed before they are sent", () => {
  it("confirms the two scopes and the search on a studio, and nothing else", () => {
    const menu = menuFor({ kind: "studio", monitored: true });

    expect(
      Object.fromEntries(
        menu.items.map((item) => [item.label, monitorConfirmation(item, 1, "studio")]),
      ),
    ).toEqual({
      "Monitor new releases": NEW_RELEASES_FOR_ONE,
      "Monitor all scenes": `${ALL_SCENES_FOR_ONE} ${NOT_UNDONE}`,
      Unmonitor: null,
      "Add my scenes": null,
      "Link my files": null,
      "Search all monitored":
        "Whisparr searches for every scene it monitors for this studio and downloads what it finds. That can include better files for scenes you have.",
    });
  });

  // A performer has no narrower scope to go back to.
  it("confirms a performer's one plain monitor item with no word about narrowing a scope", () => {
    expect(monitorConfirmation({ item: "monitor" }, 1, "performer")).toBe(ALL_SCENES_FOR_ONE);
  });

  it("confirms the same rows of a selection, which can hold ones Whisparr does not have", () => {
    expect(
      bulkMonitorActions("studio").map((action) => [
        action.key,
        monitorConfirmation(action.row, 2, "studio"),
      ]),
    ).toEqual([
      ["scope:futureScenes", `Whisparr adds the studios it does not have. ${NEW_RELEASES_FOR_ONE}`],
      [
        "scope:allScenes",
        `Whisparr adds the studios it does not have. ${ALL_SCENES_FOR_ONE} ${NOT_UNDONE}`,
      ],
      ["unmonitor", null],
      [
        "secondary:searchAllMonitored",
        "Whisparr searches for every scene it monitors for these studios and downloads what it finds. That can include better files for scenes you have.",
      ],
    ]);
  });

  it("marks only the row that puts older scenes on the exclusion list as one Cove cannot undo", () => {
    expect(
      bulkMonitorActions("studio")
        .filter((action) => cannotBeUndone(action.row))
        .map((action) => action.key),
    ).toEqual(["scope:futureScenes"]);
  });
});

describe("what heads a selection's confirmation and its result", () => {
  it.each([
    [
      "studio",
      [
        "Monitor new releases of 12 studios",
        "Monitor all scenes of 12 studios",
        "Unmonitor 12 studios",
        "Search all monitored scenes of 12 studios",
      ],
    ],
    [
      "performer",
      [
        "Monitor 12 performers",
        "Unmonitor 12 performers",
        "Search all monitored scenes of 12 performers",
      ],
    ],
  ] as const)("names the row and the %ss it covers", (kind, titles) => {
    expect(bulkMonitorActions(kind).map(({ row }) => selectionTitle(row, 12, kind))).toEqual(
      titles,
    );
  });
});

describe("a selection's rows", () => {
  it("carry the details the entity menu states for the same rows", () => {
    expect(bulkMonitorActions("studio").map((action) => [action.key, action.detail])).toEqual([
      [
        "scope:futureScenes",
        "New scenes can download. Older scenes go on Whisparr's exclusion list.",
      ],
      ["scope:allScenes", "New and older scenes can download."],
      ["unmonitor", "Scenes already monitored can still download."],
      ["secondary:searchAllMonitored", "Whisparr searches now and downloads what it finds."],
    ]);
  });
});
