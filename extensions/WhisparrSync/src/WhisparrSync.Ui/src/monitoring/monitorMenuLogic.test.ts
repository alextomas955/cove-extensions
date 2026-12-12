import { readFileSync } from "node:fs";
import path from "node:path";
import { describe, expect, it } from "vitest";
import type { EntityMonitoringView, MonitorRefusalKind } from "../wire";
import {
  ACTION_DID_NOT_REACH_WHISPARR,
  INSTANCE_ANSWER_WAS_TOO_LARGE_TO_READ,
  INSTANCE_HOLDS_NO_SUCH_ENTRY,
  MENU_MONITOR,
  MENU_UNMONITOR,
  MONITORING_COULD_NOT_BE_READ,
  SCOPE_ALL_SCENES,
  SCOPE_FUTURE_SCENES,
  WAITING_FOR_WHISPARR,
} from "../common/ui/copy";
import { membersOf } from "../common/lib/totalTableLogic";
import {
  bulkMonitorActions,
  controlNotice,
  controlUnavailability,
  addsTheBackCatalogue,
  monitorMenu,
  routeFor,
  type MonitorMenu,
  type MonitorMenuItem,
  type MonitorScopeChoice,
  type SecondaryAction,
  type SelectableKind,
} from "./monitorMenuLogic";

// The kinds the menu is opened from. A tag has no Whisparr entry.
const ENTITY_KINDS: readonly SelectableKind[] = ["studio", "performer"];

// What each kind must state beneath the control, transcribed by hand from `common/ui/copy.ts`.
// Importing the constants would make this table agree with the record under test.
//
// Typed over the wire union, so a kind added to the enum fails the build here.
const EXPECTED_NOTICE: Record<MonitorRefusalKind, string | null> = {
  none: null,
  notConfigured: null,
  callerMayNotReachThisEntity: null,
  noIdentityInThisNamespace: null,
  severalIdentitiesInThisNamespace: null,
  noQualityProfile: "Whisparr has no quality profile. Add one there and try again.",
  noRootFolder: "Whisparr has no root folder. Add one there and try again.",
  noAgreedRootForThisEntity:
    'Cove doesn\'t know where Whisparr keeps this folder. Enter its path under "Where Whisparr holds your folders" in Settings → Extensions → Whisparr Sync.',
  didNotReachWhisparr: null,
  instanceRefused: "Whisparr would not do this. Nothing here was changed.",
  answerTooLargeToRead: "Whisparr's answer was too large to read. Reload for its current state.",
  instanceHoldsNoSuchEntity: "Whisparr no longer holds this. Reload for its current state.",
  instanceDidNotReportTheChange:
    "Whisparr took the change but doesn't report it. Reload for its current state.",
};

const MONITOR_REFUSAL_KINDS = membersOf(EXPECTED_NOTICE);

// An entity Whisparr monitors is one it holds, so a monitored view is held unless a test says not.
function view(
  over: Partial<EntityMonitoringView> & { kind: SelectableKind },
): EntityMonitoringView & { kind: SelectableKind } {
  return {
    present: over.monitored === true,
    monitored: false,
    refusal: "none",
    scope: null,
    source: null,
    ...over,
  };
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
        const menu = monitorMenu(view({ kind, present, monitored: false }), false, null);
        expect(secondaries(menu.items), `${kind} ${String(present)}`).toEqual([]);
      }
    }
  });

  // An add without monitoring: Whisparr holds the catalogue and wants none of it.
  it("offers all three secondary actions, and no unmonitor, on a held entity it does not monitor", () => {
    for (const kind of ENTITY_KINDS) {
      const menu = monitorMenu(view({ kind, present: true, monitored: false }), false, null);
      expect(secondaries(menu.items), kind).toEqual([
        "addAllMissing",
        "reflectOwned",
        "searchAllMonitored",
      ]);
      expect(
        menu.items.some((item) => item.item === "unmonitor"),
        kind,
      ).toBe(false);
    }
  });

  it("offers all three secondary actions on every monitored entity", () => {
    for (const kind of ENTITY_KINDS) {
      const menu = monitorMenu(view({ kind, monitored: true }), false, null);
      expect(secondaries(menu.items), kind).toEqual([
        "addAllMissing",
        "reflectOwned",
        "searchAllMonitored",
      ]);
    }
  });
});

describe("the studio menu", () => {
  it("holds exactly the two scope options while it is not monitored", () => {
    const menu = monitorMenu(view({ kind: "studio", monitored: false }), false, null);

    expect(menu.available).toBe(true);
    expect(menu.items.map((item) => item.item)).toEqual(["scope", "scope"]);
  });

  it("holds the scope pair, the unmonitor item and the three actions once it is monitored", () => {
    const menu = monitorMenu(view({ kind: "studio", monitored: true }), false, null);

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
    const menu = monitorMenu(view({ kind: "studio", monitored: true }), false, null);

    expect(menu.items.flatMap((item) => (item.item === "secondary" ? [item.label] : []))).toEqual([
      "Add all missing",
      "Reflect owned",
      "Search all monitored",
    ]);
  });

  it("offers the unmonitor item under the menu's own name for that verb", () => {
    const menu = monitorMenu(view({ kind: "studio", monitored: true }), false, null);
    const unmonitor = menu.items.find((item) => item.item === "unmonitor");

    expect(unmonitor?.label).toBe(MENU_UNMONITOR);
  });
});

describe("the scope pair", () => {
  it("reads the narrower scope first, whatever the state", () => {
    for (const monitored of [false, true]) {
      const menu = monitorMenu(view({ kind: "studio", monitored }), false, null);

      expect(scopeLabels(menu.items), String(monitored)).toEqual([
        SCOPE_FUTURE_SCENES,
        SCOPE_ALL_SCENES,
      ]);
    }
  });

  // A held entity can carry a date gate while unmonitored, so the read's scope is not enough.
  it("marks no scope while the entity is not monitored, whatever scope the read reported", () => {
    for (const scope of [null, "futureScenes", "allScenes"] as const) {
      const menu = monitorMenu(
        view({ kind: "studio", present: true, monitored: false, scope }),
        false,
        null,
      );

      expect(selectedScopes(menu.items), String(scope)).toEqual([]);
    }
  });

  it("marks the scope the read reported once the entity is monitored", () => {
    const marked = (scope: MonitorScopeChoice) =>
      selectedScopes(
        monitorMenu(view({ kind: "studio", monitored: true, scope }), false, null).items,
      );

    expect(marked("allScenes")).toEqual([SCOPE_ALL_SCENES]);
    expect(marked("futureScenes")).toEqual([SCOPE_FUTURE_SCENES]);
  });

  it("marks no scope at all on a monitored entity whose read reported none", () => {
    const menu = monitorMenu(view({ kind: "studio", monitored: true, scope: null }), false, null);

    expect(selectedScopes(menu.items)).toEqual([]);
    expect(menu.items.every((item) => item.item !== "scope" || !item.selected)).toBe(true);
  });
});

describe("a performer", () => {
  it("is offered one plain monitor item and no scope option at all", () => {
    const menu = monitorMenu(view({ kind: "performer", monitored: false }), false, null);

    expect(scopeLabels(menu.items)).toEqual([]);
    expect(menu.items.map((item) => item.item)).toEqual(["monitor"]);
  });

  it("names that one item for the verb rather than for a scope it is not offered", () => {
    const menu = monitorMenu(view({ kind: "performer", monitored: false }), false, null);
    const monitor = menu.items.find((item) => item.item === "monitor");

    expect(monitor?.label).toBe(MENU_MONITOR);
  });
});

describe("one refusal, one sentence", () => {
  // A studio whose answer named no source. The next test pins the sentences that name one.
  it("gives every kind the wire enum carries its own sentence, or none for a refusal that is not one", () => {
    const expected: Record<MonitorRefusalKind, string | null> = {
      ...EXPECTED_NOTICE,
      notConfigured:
        "No Whisparr instance is connected. Connect one under Settings → Extensions → Whisparr Sync.",
      callerMayNotReachThisEntity: "Your account can't see this studio, so Cove left it alone.",
      noIdentityInThisNamespace:
        "Cove has no link for this studio from the source your Whisparr uses. Link it to that source in Cove first.",
      severalIdentitiesInThisNamespace:
        "This studio has conflicting links from the source your Whisparr uses. Keep the right one and remove the others, on its page in Cove.",
      didNotReachWhisparr: "Couldn't reach Whisparr. Check that it is running.",
    };

    for (const kind of MONITOR_REFUSAL_KINDS) {
      expect(monitorMenu(view({ kind: "studio", refusal: kind }), false, null).reason, kind).toBe(
        expected[kind],
      );
    }
  });

  it.each([
    [
      "noIdentityInThisNamespace",
      "Cove has no ThePornDB link for this performer, and your Whisparr finds performers only by ThePornDB. Link it to ThePornDB in Cove first.",
    ],
    [
      "severalIdentitiesInThisNamespace",
      "This performer has more than one ThePornDB link, naming different performers. Keep the right one and remove the others, on its page in Cove.",
    ],
    [
      "callerMayNotReachThisEntity",
      "Your account can't see this performer, so Cove left it alone.",
    ],
  ] as const)(
    "states %s against the entity and the source its answer named",
    (refusal, sentence) => {
      const menu = monitorMenu(
        view({ kind: "performer", refusal, source: "thePornDb" }),
        false,
        null,
      );

      expect(menu.reason).toBe(sentence);
    },
  );

  it("keeps the control usable for a refusal that was one attempt failing", () => {
    for (const kind of [
      "noQualityProfile",
      "noRootFolder",
      "noAgreedRootForThisEntity",
      "instanceRefused",
    ] as const) {
      const menu = monitorMenu(view({ kind: "studio", refusal: kind }), false, null);
      expect(menu.available, kind).toBe(true);
      expect(menu.items.length, kind).toBeGreaterThan(0);
    }
  });

  it("empties the menu for a refusal that means the entity cannot be monitored here", () => {
    for (const kind of [
      "notConfigured",
      "noIdentityInThisNamespace",
      "didNotReachWhisparr",
    ] as const satisfies readonly MonitorRefusalKind[]) {
      const menu = monitorMenu(view({ kind: "studio", refusal: kind }), false, null);
      expect(menu.available, kind).toBe(false);
      expect(menu.items, kind).toEqual([]);
    }
  });
});

describe("which refusal speaks beneath the control, and which speaks at it", () => {
  it("gives a notice to every kind that leaves something to offer, and to no other", () => {
    const noticeFor = (refusal: MonitorRefusalKind) =>
      controlNotice({ failed: false, refusal, run: null });
    for (const kind of MONITOR_REFUSAL_KINDS) {
      expect(noticeFor(kind), kind).toBe(EXPECTED_NOTICE[kind]);
    }

    const speaking = MONITOR_REFUSAL_KINDS.filter((kind) => noticeFor(kind) !== null);
    expect([...speaking].sort()).toEqual([
      "answerTooLargeToRead",
      "instanceDidNotReportTheChange",
      "instanceHoldsNoSuchEntity",
      "instanceRefused",
      "noAgreedRootForThisEntity",
      "noQualityProfile",
      "noRootFolder",
    ]);
  });

  it("speaks this extension's own read bound as this extension's, not as Whisparr declining", () => {
    expect(
      monitorMenu(view({ kind: "studio", refusal: "answerTooLargeToRead" }), false, null).reason,
    ).toBe(INSTANCE_ANSWER_WAS_TOO_LARGE_TO_READ);
    expect(controlNotice({ failed: false, refusal: "answerTooLargeToRead", run: null })).toBe(
      INSTANCE_ANSWER_WAS_TOO_LARGE_TO_READ,
    );
  });

  it("speaks an absent entry as an absence, not as Whisparr declining", () => {
    expect(
      monitorMenu(view({ kind: "studio", refusal: "instanceHoldsNoSuchEntity" }), false, null)
        .reason,
    ).toBe(INSTANCE_HOLDS_NO_SUCH_ENTRY);
    expect(controlNotice({ failed: false, refusal: "instanceHoldsNoSuchEntity", run: null })).toBe(
      INSTANCE_HOLDS_NO_SUCH_ENTRY,
    );
  });

  it("reads a failure ahead of a refusal notice", () => {
    for (const failed of [true, false]) {
      for (const refusal of [...MONITOR_REFUSAL_KINDS, null]) {
        const notice = refusal === null ? null : EXPECTED_NOTICE[refusal];
        const expected = failed ? ACTION_DID_NOT_REACH_WHISPARR : notice;

        expect(
          controlNotice({ failed, refusal, run: null }),
          `${String(failed)} ${String(refusal)}`,
        ).toBe(expected);
      }
    }
  });
});

describe("what the control says about a run the last action started", () => {
  it.each([
    [{ state: "running" } as const, "Started. Its progress is in Cove's job list."],
    [{ state: "completed", summary: "3 linked, 0 refused." } as const, "3 linked, 0 refused."],
    [{ state: "completed", summary: null } as const, "Finished. Cove's job list has the result."],
    [
      { state: "stopped" } as const,
      "The run stopped before it finished. Cove's job list says why.",
    ],
  ])("states %o as its own line", (run, expected) => {
    expect(controlNotice({ failed: false, refusal: "none", run })).toBe(expected);
  });

  it("lets a refusal and a failure speak ahead of the run", () => {
    const run = { state: "running" } as const;

    expect(controlNotice({ failed: true, refusal: "none", run })).toBe(
      ACTION_DID_NOT_REACH_WHISPARR,
    );
    expect(controlNotice({ failed: false, refusal: "instanceRefused", run })).toBe(
      EXPECTED_NOTICE.instanceRefused,
    );
  });
});

describe("an action already on its way", () => {
  it("disables every item and says what is being waited for", () => {
    for (const kind of ENTITY_KINDS) {
      for (const monitored of [false, true]) {
        const menu = monitorMenu(view({ kind, monitored }), true, null);

        expect(menu.items.length, `${kind} ${String(monitored)}`).toBeGreaterThan(0);
        for (const item of menu.items) {
          expect(item.reason, `${kind} ${item.label}`).toBe(WAITING_FOR_WHISPARR);
        }
      }
    }
  });
});

describe("a setup check that fails", () => {
  const SETUP_FAILED = "Whisparr Sync is not set up.";

  // The server refuses every verb until the setup passes, and a wait clears on its own, so the setup
  // reason is the one each row states.
  it("disables every item with its reason, ahead of an action on its way", () => {
    for (const kind of ENTITY_KINDS) {
      for (const inFlight of [false, true]) {
        const menu = monitorMenu(
          view({ kind, present: true, monitored: true }),
          inFlight,
          SETUP_FAILED,
        );

        expect(menu.items.length, kind).toBeGreaterThan(0);
        for (const item of menu.items) {
          expect(item.reason, `${kind} ${item.label}`).toBe(SETUP_FAILED);
        }
      }
    }
  });
});

describe("the verbs this build carries out", () => {
  function secondaryItem(action: SecondaryAction): MonitorMenuItem {
    const menu = monitorMenu(view({ kind: "studio", monitored: true }), false, null);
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
        for (const item of monitorMenu(view({ kind, present: true, monitored }), false, null)
          .items) {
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

describe("the choices that mark the back catalogue", () => {
  it("asks for the back catalogue at the wider scope and at the performer's one plain item", () => {
    const studio = monitorMenu(view({ kind: "studio" }), false, null);
    const marking = studio.items.filter(addsTheBackCatalogue);
    expect(marking.map((item) => item.label)).toEqual([SCOPE_ALL_SCENES]);

    const performer = monitorMenu(view({ kind: "performer" }), false, null);
    expect(performer.items.filter(addsTheBackCatalogue).map((item) => item.item)).toEqual([
      "monitor",
    ]);
  });

  it("marks neither the narrower scope, the unmonitor item nor a secondary one", () => {
    const menu = monitorMenu(view({ kind: "studio", monitored: true }), false, null);
    const marking = menu.items
      .filter((item) => item.item !== "scope" || item.scope !== "allScenes")
      .filter(addsTheBackCatalogue);

    expect(marking).toEqual([]);
  });

  it("carries the mark on every offered action", () => {
    expect(
      bulkMonitorActions("studio").map(
        (action) => `${action.key}:${String(action.addsTheBackCatalogue)}`,
      ),
    ).toEqual([
      "scope:futureScenes:false",
      "scope:allScenes:true",
      "unmonitor:false",
      "secondary:searchAllMonitored:false",
    ]);

    expect(
      bulkMonitorActions("performer").map(
        (action) => `${action.key}:${String(action.addsTheBackCatalogue)}`,
      ),
    ).toEqual(["monitor:true", "unmonitor:false", "secondary:searchAllMonitored:false"]);
  });
});

describe("no count reaches this layer", () => {
  it("reads nothing off the view but the five fields the read carries", () => {
    const menu = monitorMenu(view({ kind: "studio", monitored: true }), false, null);

    for (const text of menu.items.map((item) => item.label)) {
      expect(/\d/.test(text), text).toBe(false);
    }
  });
});

describe("why the control cannot be pressed", () => {
  const offered: MonitorMenu = { available: true, reason: null, items: [] };
  const withheld: MonitorMenu = {
    available: false,
    reason: "No instance is connected.",
    items: [],
  };

  it("states the read failed, whatever the menu says", () => {
    for (const menu of [null, offered, withheld]) {
      expect(controlUnavailability({ status: "failed", outage: false }, menu)).toBe(
        MONITORING_COULD_NOT_BE_READ,
      );
    }
  });

  // Dimmed while the read runs, and nothing stated: there is no fact yet to state, and the reader
  // would hear a reason that the next moment withdraws.
  it("names nothing while the read is still running", () => {
    for (const menu of [null, offered, withheld]) {
      expect(controlUnavailability({ status: "reading", outage: false }, menu)).toBeNull();
    }
  });

  it("names nothing before the read answered, because no menu withholds anything yet", () => {
    expect(controlUnavailability({ status: "content", outage: false }, null)).toBeNull();
  });

  it("passes the menu's own reason on where the menu withholds itself", () => {
    expect(controlUnavailability({ status: "content", outage: false }, withheld)).toBe(
      withheld.reason,
    );
    expect(controlUnavailability({ status: "content", outage: false }, offered)).toBeNull();
  });

  // A dimmed control with nothing to hear is the one state this rule exists to prevent.
  it("falls back to the read sentence where the menu withholds itself and names no reason", () => {
    expect(
      controlUnavailability({ status: "content", outage: false }, { ...withheld, reason: null }),
    ).toBe(MONITORING_COULD_NOT_BE_READ);
  });
});
