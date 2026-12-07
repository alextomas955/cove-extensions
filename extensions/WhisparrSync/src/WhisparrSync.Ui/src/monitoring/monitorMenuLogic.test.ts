import { describe, expect, it } from "vitest";
import type { EntityMonitoringView, MonitorRefusalKind, WhisparrEntityKind } from "../wire";
import {
  ACTION_DID_NOT_REACH_WHISPARR,
  INSTANCE_ANSWER_WAS_TOO_LARGE_TO_READ,
  INSTANCE_HOLDS_NO_SUCH_ENTRY,
  MENU_MONITOR,
  MENU_UNMONITOR,
  MONITORING_COULD_NOT_BE_READ,
  NO_INSTANCE_CONNECTED,
  REFLECT_OWNED_SKIPPED,
  REFLECT_OWNED_SKIPPED_RENAME_SETTING_UNREADABLE,
  REFLECT_OWNED_SKIPPED_RENAMING_ON,
  REFLECT_OWNED_SKIPPED_SETTING_UNREADABLE,
  SCOPE_ALL_SCENES,
  SCOPE_FUTURE_SCENES,
  WAITING_FOR_WHISPARR,
} from "../common/ui/copy";
import {
  bulkMonitorActions,
  controlNotice,
  controlUnavailability,
  describeMonitorRefusal,
  describeReflectOwnedSkip,
  marksTheBackCatalogue,
  monitorMenu,
  monitorRefusalIn,
  reflectOwnedSkipIn,
  refusalNoticeFor,
  routeFor,
  MONITOR_REFUSAL_KINDS,
  SCOPE_ORDER,
  SECONDARY_ACTIONS,
  type MonitorMenu,
  type MonitorMenuItem,
  type MonitorScopeChoice,
  type ReflectOwnedSkip,
  type SecondaryAction,
} from "./monitorMenuLogic";

// The kinds the menu is opened from. A tag has no Whisparr entry.
const ENTITY_KINDS: readonly WhisparrEntityKind[] = ["studio", "performer"];

function view(
  over: Partial<EntityMonitoringView> & { kind: WhisparrEntityKind },
): EntityMonitoringView {
  return {
    present: false,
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
  it("names each wire enum's members against a hand-written count", () => {
    expect(SCOPE_ORDER).toHaveLength(2);
    expect(SECONDARY_ACTIONS).toHaveLength(3);
  });

  it("offers no secondary action at all until the entity is monitored", () => {
    for (const kind of ENTITY_KINDS) {
      const menu = monitorMenu(view({ kind, monitored: false }), false);
      expect(secondaries(menu.items), kind).toEqual([]);
    }
  });

  it("offers all three secondary actions on every monitored entity", () => {
    for (const kind of ENTITY_KINDS) {
      const menu = monitorMenu(view({ kind, monitored: true }), false);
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
    const menu = monitorMenu(view({ kind: "studio", monitored: false }), false);

    expect(menu.available).toBe(true);
    expect(menu.items.map((item) => item.item)).toEqual(["scope", "scope"]);
  });

  it("holds the scope pair, the unmonitor item and the three actions once it is monitored", () => {
    const menu = monitorMenu(view({ kind: "studio", monitored: true }), false);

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
    const menu = monitorMenu(view({ kind: "studio", monitored: true }), false);

    expect(secondaries(menu.items)).toEqual([
      "addAllMissing",
      "reflectOwned",
      "searchAllMonitored",
    ]);
    expect(menu.items.flatMap((item) => (item.item === "secondary" ? [item.label] : []))).toEqual([
      "Add all missing",
      "Reflect owned",
      "Search all monitored",
    ]);
  });

  it("offers the unmonitor item under the menu's own name for that verb", () => {
    const menu = monitorMenu(view({ kind: "studio", monitored: true }), false);
    const unmonitor = menu.items.find((item) => item.item === "unmonitor");

    expect(unmonitor?.label).toBe(MENU_UNMONITOR);
  });
});

describe("the scope pair", () => {
  it("reads the narrower scope first, whatever the state", () => {
    for (const monitored of [false, true]) {
      const menu = monitorMenu(view({ kind: "studio", monitored }), false);

      expect(scopeLabels(menu.items), String(monitored)).toEqual([
        SCOPE_FUTURE_SCENES,
        SCOPE_ALL_SCENES,
      ]);
    }
  });

  it("pre-selects the narrower scope while the entity is not monitored", () => {
    const menu = monitorMenu(view({ kind: "studio", monitored: false, scope: null }), false);

    expect(selectedScopes(menu.items)).toEqual([SCOPE_FUTURE_SCENES]);
  });

  it("marks the scope the read reported once the entity is monitored", () => {
    const marked = (scope: MonitorScopeChoice) =>
      selectedScopes(monitorMenu(view({ kind: "studio", monitored: true, scope }), false).items);

    expect(marked("allScenes")).toEqual([SCOPE_ALL_SCENES]);
    expect(marked("futureScenes")).toEqual([SCOPE_FUTURE_SCENES]);
  });

  it("marks no scope at all on a monitored entity whose read reported none", () => {
    const menu = monitorMenu(view({ kind: "studio", monitored: true, scope: null }), false);

    expect(selectedScopes(menu.items)).toEqual([]);
    expect(menu.items.every((item) => item.item !== "scope" || !item.selected)).toBe(true);
  });

  it("names each option and nothing else", () => {
    const menu = monitorMenu(view({ kind: "studio" }), false);
    const scopes = menu.items.filter((item) => item.item === "scope");

    expect(scopes.map((item) => Object.keys(item).toSorted())).toEqual([
      ["detail", "item", "label", "reason", "scope", "selected"],
      ["detail", "item", "label", "reason", "scope", "selected"],
    ]);
  });
});

describe("a performer", () => {
  it("is offered one plain monitor item and no scope option at all", () => {
    const menu = monitorMenu(view({ kind: "performer", monitored: false }), false);

    expect(scopeLabels(menu.items)).toEqual([]);
    expect(menu.items.map((item) => item.item)).toEqual(["monitor"]);
  });

  it("names that one item for the verb rather than for a scope it is not offered", () => {
    const menu = monitorMenu(view({ kind: "performer", monitored: false }), false);
    const monitor = menu.items.find((item) => item.item === "monitor");

    expect(monitor?.label).toBe(MENU_MONITOR);
  });
});

describe("a tag", () => {
  it("is offered nothing, because Whisparr holds no entry for one", () => {
    const menu = monitorMenu(view({ kind: "tag" }), false);

    expect(menu.available).toBe(false);
    expect(menu.items).toEqual([]);
  });
});

describe("one refusal, one sentence", () => {
  it("gives every kind the wire enum carries exactly one sentence, or none for a refusal that is not one", () => {
    for (const kind of MONITOR_REFUSAL_KINDS) {
      const sentence = describeMonitorRefusal(kind, { kind: "studio", source: null }).sentence;
      if (kind === "none") {
        expect(sentence).toBeNull();
      } else {
        expect(typeof sentence, kind).toBe("string");
        expect((sentence ?? "").length, kind).toBeGreaterThan(0);
      }
    }
  });

  it("states the kind the server chose and never a second reason beside it", () => {
    for (const kind of MONITOR_REFUSAL_KINDS) {
      const menu = monitorMenu(view({ kind: "studio", refusal: kind }), false);
      expect(menu.reason, kind).toBe(
        describeMonitorRefusal(kind, { kind: "studio", source: null }).sentence,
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
      const menu = monitorMenu(view({ kind: "performer", refusal, source: "thePornDb" }), false);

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
      const menu = monitorMenu(view({ kind: "studio", refusal: kind }), false);
      expect(menu.available, kind).toBe(true);
      expect(menu.items.length, kind).toBeGreaterThan(0);
    }
  });

  it("empties the menu for a refusal that means the entity cannot be monitored here", () => {
    for (const kind of [
      "notConfigured",
      "noIdentityInThisNamespace",
    ] as const satisfies readonly MonitorRefusalKind[]) {
      const menu = monitorMenu(view({ kind: "studio", refusal: kind }), false);
      expect(menu.available, kind).toBe(false);
      expect(menu.items, kind).toEqual([]);
    }
  });
});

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
    "Cove doesn't know where Whisparr keeps this folder. Settle it on the settings page.",
  instanceRefused: "Whisparr would not do this. Nothing here was changed.",
  answerTooLargeToRead: "Whisparr's answer was too large to read. Reload for its current state.",
  instanceHoldsNoSuchEntity: "Whisparr no longer holds this. Reload for its current state.",
  instanceDidNotReportTheChange:
    "Whisparr took the change but doesn't report it. Reload for its current state.",
};

describe("which refusal speaks beneath the control, and which speaks at it", () => {
  // The roster is `readonly MonitorRefusalKind[]`, so a subset of the wire enum type-checks and a
  // kind left out drops silently out of every enumeration below. `EXPECTED_NOTICE` is a record
  // over the union and cannot be a subset, so it is what the roster is measured against.
  it("holds every kind the wire enum declares, with nothing named twice", () => {
    expect([...MONITOR_REFUSAL_KINDS].sort()).toEqual(Object.keys(EXPECTED_NOTICE).sort());
  });

  it("gives a notice to every kind that leaves something to offer, and to no other", () => {
    for (const kind of MONITOR_REFUSAL_KINDS) {
      expect(refusalNoticeFor(kind), kind).toBe(EXPECTED_NOTICE[kind]);
    }

    const speaking = MONITOR_REFUSAL_KINDS.filter((kind) => refusalNoticeFor(kind) !== null);
    expect(speaking).toHaveLength(7);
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
      describeMonitorRefusal("answerTooLargeToRead", { kind: "studio", source: null }).sentence,
    ).toBe(INSTANCE_ANSWER_WAS_TOO_LARGE_TO_READ);
    expect(refusalNoticeFor("answerTooLargeToRead")).toBe(INSTANCE_ANSWER_WAS_TOO_LARGE_TO_READ);
  });

  it("speaks an absent entry as an absence, not as Whisparr declining", () => {
    expect(
      describeMonitorRefusal("instanceHoldsNoSuchEntity", { kind: "studio", source: null })
        .sentence,
    ).toBe(INSTANCE_HOLDS_NO_SUCH_ENTRY);
    expect(refusalNoticeFor("instanceHoldsNoSuchEntity")).toBe(INSTANCE_HOLDS_NO_SUCH_ENTRY);
  });

  it("reads a failure ahead of a refusal notice, and a refusal notice ahead of a skip", () => {
    const skips: readonly (ReflectOwnedSkip | null)[] = [
      "hardLinksOff",
      "hardLinkSettingUnreadable",
      null,
    ];

    for (const failed of [true, false]) {
      for (const skip of skips) {
        for (const refusal of [...MONITOR_REFUSAL_KINDS, null]) {
          const notice = refusal === null ? null : EXPECTED_NOTICE[refusal];
          const expected = failed
            ? ACTION_DID_NOT_REACH_WHISPARR
            : (notice ?? (skip === null ? null : describeReflectOwnedSkip(skip)));

          expect(
            controlNotice({ failed, refusal, skip }),
            `${String(failed)} ${String(refusal)} ${String(skip)}`,
          ).toBe(expected);
        }
      }
    }
  });

  // The precedence is over the sentences, not over the refusals. An implementation stopping at the
  // first non-null refusal would silence every skip, because `none` is what a healthy answer
  // carries.
  it("falls through to the skip where the refusal's own notice is null", () => {
    expect(controlNotice({ failed: false, refusal: "none", skip: "hardLinksOff" })).toBe(
      describeReflectOwnedSkip("hardLinksOff"),
    );
    expect(controlNotice({ failed: false, refusal: "notConfigured", skip: "hardLinksOff" })).toBe(
      describeReflectOwnedSkip("hardLinksOff"),
    );
  });

  // The POST helper resolves an empty object for an empty 2xx body and for an unparseable one, so
  // an answer carrying neither member is a live path.
  it("answers no refusal and no skip for an answer that carries neither", () => {
    const answers: readonly unknown[] = [
      {},
      null,
      7,
      { refusal: "notAKind" },
      { refusal: 7 },
      { skipped: "notASkip" },
    ];

    for (const answer of answers) {
      expect(monitorRefusalIn(answer), JSON.stringify(answer)).toBeNull();
      expect(reflectOwnedSkipIn(answer), JSON.stringify(answer)).toBeNull();
    }

    for (const kind of MONITOR_REFUSAL_KINDS) {
      expect(monitorRefusalIn({ refusal: kind }), kind).toBe(kind);
    }
    for (const skip of ["hardLinksOff", "hardLinkSettingUnreadable"] as const) {
      expect(reflectOwnedSkipIn({ skipped: skip }), skip).toBe(skip);
    }
  });
});

describe("an action already on its way", () => {
  it("disables every item and says what is being waited for", () => {
    for (const kind of ENTITY_KINDS) {
      for (const monitored of [false, true]) {
        const menu = monitorMenu(view({ kind, monitored }), true);

        expect(menu.items.length, `${kind} ${String(monitored)}`).toBeGreaterThan(0);
        for (const item of menu.items) {
          expect(item.reason, `${kind} ${item.label}`).toBe(WAITING_FOR_WHISPARR);
        }
      }
    }
  });
});

describe("the verbs this build carries out", () => {
  function secondaryItem(action: SecondaryAction): MonitorMenuItem {
    const menu = monitorMenu(view({ kind: "studio", monitored: true }), false);
    const item = menu.items.find((entry) => entry.item === "secondary" && entry.action === action);
    if (item === undefined) throw new Error(`the menu offers no ${action} row`);
    return item;
  }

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
      const offer = bulkMonitorActions(kind, true);

      expect(
        offer.actions.filter(
          (action) =>
            action.key === "secondary:addAllMissing" || action.key === "secondary:reflectOwned",
        ),
        kind,
      ).toEqual([]);
    }
  });

  it("offers a selection nothing and says why when no instance is connected", () => {
    for (const kind of ENTITY_KINDS) {
      expect(bulkMonitorActions(kind, false), kind).toEqual({
        actions: [],
        reason: NO_INSTANCE_CONNECTED,
      });
    }
  });

  // The search is the one row here that makes Whisparr download, so it does not sit where the
  // cursor lands on the way to a cheaper one.
  it("offers the search verb to a selection, after the rows that only set flags", () => {
    for (const kind of ENTITY_KINDS) {
      const offer = bulkMonitorActions(kind, true);
      const keys = offer.actions.map((action) => action.key);

      expect(keys.at(-1), kind).toBe("secondary:searchAllMonitored");
      expect(
        keys.filter((key) => key === "secondary:searchAllMonitored"),
        kind,
      ).toHaveLength(1);
    }
  });

  it("states one sentence per skip reason", () => {
    expect(describeReflectOwnedSkip("hardLinksOff")).toBe(REFLECT_OWNED_SKIPPED);
    expect(describeReflectOwnedSkip("hardLinkSettingUnreadable")).toBe(
      REFLECT_OWNED_SKIPPED_SETTING_UNREADABLE,
    );
    expect(describeReflectOwnedSkip("renamingOn")).toBe(REFLECT_OWNED_SKIPPED_RENAMING_ON);
    expect(describeReflectOwnedSkip("renameSettingUnreadable")).toBe(
      REFLECT_OWNED_SKIPPED_RENAME_SETTING_UNREADABLE,
    );
  });
});

describe("the choices that mark the back catalogue", () => {
  it("marks the back catalogue at the wider scope and at the performer's one plain item", () => {
    const studio = monitorMenu(view({ kind: "studio" }), false);
    const marking = studio.items.filter(marksTheBackCatalogue);
    expect(marking.map((item) => item.label)).toEqual([SCOPE_ALL_SCENES]);

    const performer = monitorMenu(view({ kind: "performer" }), false);
    expect(performer.items.filter(marksTheBackCatalogue).map((item) => item.item)).toEqual([
      "monitor",
    ]);
  });

  it("marks neither the narrower scope, the unmonitor item nor a secondary one", () => {
    const menu = monitorMenu(view({ kind: "studio", monitored: true }), false);
    const marking = menu.items
      .filter((item) => item.item !== "scope" || item.scope !== "allScenes")
      .filter(marksTheBackCatalogue);

    expect(marking).toEqual([]);
  });

  it("carries the mark on every offered action", () => {
    const offer = bulkMonitorActions("studio", true);

    expect(
      offer.actions.map((action) => `${action.key}:${String(action.marksTheBackCatalogue)}`),
    ).toEqual([
      "scope:futureScenes:false",
      "scope:allScenes:true",
      "unmonitor:false",
      "secondary:searchAllMonitored:false",
    ]);

    const performer = bulkMonitorActions("performer", true);

    expect(
      performer.actions.map((action) => `${action.key}:${String(action.marksTheBackCatalogue)}`),
    ).toEqual(["monitor:true", "unmonitor:false", "secondary:searchAllMonitored:false"]);
  });
});

describe("no count reaches this layer", () => {
  it("reads nothing off the view but the five fields the read carries", () => {
    const menu = monitorMenu(view({ kind: "studio", monitored: true }), false);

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
