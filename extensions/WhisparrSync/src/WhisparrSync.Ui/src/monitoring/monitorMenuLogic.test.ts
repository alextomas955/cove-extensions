import { readFileSync } from "node:fs";
import path from "node:path";
import { describe, expect, it } from "vitest";
import type { EntityMonitoringView, MonitorRefusalKind } from "../wire";
import {
  ACTION_DID_NOT_REACH_WHISPARR,
  INSTANCE_ANSWER_WAS_TOO_LARGE_TO_READ,
  INSTANCE_HOLDS_NO_SUCH_ENTRY,
  SCOPE_ALL_SCENES,
  SCOPE_FUTURE_SCENES,
  WAITING_FOR_WHISPARR,
} from "../common/ui/copy";
import { membersOf } from "../common/lib/totalTableLogic";
import {
  bulkMonitorActions,
  controlNotice,
  monitorConfirmation,
  monitorMenu,
  routeFor,
  type MonitorMenuItem,
  type MonitorScopeChoice,
  type SecondaryAction,
  type SelectableKind,
} from "./monitorMenuLogic";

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
    'Cove has no ID for this studio from the metadata source Whisparr uses. Add it under "Remote IDs" in the studio\'s Edit dialog.',
  severalIdentitiesInThisNamespace:
    'This studio has IDs from the metadata source Whisparr uses that disagree. Remove the wrong ones under "Remote IDs" in the studio\'s Edit dialog.',
  noQualityProfile: "Whisparr has no quality profile. Add one in Whisparr's Settings → Profiles.",
  noRootFolder: "Whisparr has no root folder. Add one in Whisparr's Settings → Media Management.",
  noAgreedRootForThisEntity:
    'Cove does not know this folder\'s path in Whisparr. Enter it under "Folder paths in Whisparr" in Settings → Extensions → Whisparr Sync.',
  didNotReachWhisparr: "Cove could not reach Whisparr. Check that Whisparr is running.",
  instanceRefused:
    "Whisparr refused the change. Nothing was changed. The reason is in Whisparr's System → Log Files.",
  answerTooLargeToRead: "Whisparr's answer is too large for Cove to read. Reload the page.",
  instanceHoldsNoSuchEntity: "This is no longer in Whisparr. Reload the page.",
  instanceDidNotReportTheChange:
    "Whisparr accepted the change but does not show it yet. Reload the page.",
};

// A read changed nothing, so only the refusal that says so after an action reads differently.
const EXPECTED_READ_NOTICE: Record<MonitorRefusalKind, string | null> = {
  ...EXPECTED_NOTICE,
  callerMayNotReachThisEntity: "Your Cove account does not have access to this studio.",
};

const MONITOR_REFUSAL_KINDS = membersOf(EXPECTED_NOTICE);

function sentenceOf(notice: { sentence: string } | null): string | null {
  return notice?.sentence ?? null;
}

const A_STUDIO_WITH_NO_SOURCE = { kind: "studio", source: null } as const;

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
  it("offers all three secondary actions on a held entity it does not monitor", () => {
    for (const kind of ENTITY_KINDS) {
      const menu = monitorMenu(view({ kind, present: true, monitored: false }), false, null);
      expect(secondaries(menu.items), kind).toEqual([
        "addAllMissing",
        "reflectOwned",
        "searchAllMonitored",
      ]);
    }
  });

  // Always offered, so the rows below it do not move under the pointer once the entity is monitored.
  it.each([
    ["studio", "Whisparr does not monitor this studio."],
    ["performer", "Whisparr does not monitor this performer."],
  ] as const)("offers an unavailable unmonitor row on a %s it does not monitor", (kind, reason) => {
    for (const present of [false, true, null]) {
      const menu = monitorMenu(view({ kind, present, monitored: false }), false, null);
      const unmonitor = menu.items.find((item) => item.item === "unmonitor");

      expect(unmonitor?.reason, String(present)).toBe(reason);
    }
  });

  it("states what each secondary action does", () => {
    const menu = monitorMenu(view({ kind: "studio", monitored: true }), false, null);

    expect(menu.items.flatMap((item) => (item.item === "secondary" ? [item.detail] : []))).toEqual([
      "Adds the scenes Cove has that Whisparr does not. Nothing is downloaded.",
      "Links the files you own to the scenes Whisparr has. Nothing is copied or moved.",
      "Whisparr searches for every monitored scene and downloads what it finds.",
    ]);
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
  it("holds the two scope options and the unmonitor item while it is not monitored", () => {
    const menu = monitorMenu(view({ kind: "studio", monitored: false }), false, null);

    expect(menu.items.map((item) => item.item)).toEqual(["scope", "scope", "unmonitor"]);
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
      "Add my scenes",
      "Link my files",
      "Search all monitored",
    ]);
  });

  it("offers the unmonitor item under the menu's own name for that verb", () => {
    const menu = monitorMenu(view({ kind: "studio", monitored: true }), false, null);
    const unmonitor = menu.items.find((item) => item.item === "unmonitor");

    expect(unmonitor?.label).toBe("Unmonitor");
    expect(unmonitor?.reason).toBeNull();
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
    expect(menu.items.map((item) => item.item)).toEqual(["monitor", "unmonitor"]);
  });

  it("names that one item for the verb rather than for a scope it is not offered", () => {
    const menu = monitorMenu(view({ kind: "performer", monitored: false }), false, null);
    const monitor = menu.items.find((item) => item.item === "monitor");

    expect(monitor?.label).toBe("Monitor");
  });
});

describe("one refusal, one sentence", () => {
  // A studio whose answer named no source. The next test pins the sentences that name one.
  it("gives every kind the wire enum carries its own sentence, or none for a refusal that is not one", () => {
    for (const kind of MONITOR_REFUSAL_KINDS) {
      expect(monitorMenu(view({ kind: "studio", refusal: kind }), false, null).reason, kind).toBe(
        EXPECTED_READ_NOTICE[kind],
      );
    }
  });

  it.each([
    [
      "noIdentityInThisNamespace",
      'Cove has no ThePornDB ID for this performer. Whisparr finds performers only by ThePornDB ID. Add the ThePornDB ID under "Remote IDs" in the performer\'s Edit dialog.',
    ],
    [
      "severalIdentitiesInThisNamespace",
      'This performer has more than one ThePornDB ID. Remove the wrong ones under "Remote IDs" in the performer\'s Edit dialog.',
    ],
    ["callerMayNotReachThisEntity", "Your Cove account does not have access to this performer."],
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
      expect(menu.items.length, kind).toBeGreaterThan(0);
    }
  });

  it("offers no row, only the sentence, for a refusal that means the entity cannot be monitored here", () => {
    for (const kind of [
      "notConfigured",
      "callerMayNotReachThisEntity",
      "noIdentityInThisNamespace",
      "severalIdentitiesInThisNamespace",
    ] as const satisfies readonly MonitorRefusalKind[]) {
      const menu = monitorMenu(view({ kind: "studio", refusal: kind }), false, null);
      expect(menu, kind).toEqual({
        reason: EXPECTED_READ_NOTICE[kind],
        items: [],
        readAgain: null,
      });
    }
  });

  it("offers only a read again, held while a read is on its way, when the read did not reach Whisparr", () => {
    const unreached = view({ kind: "studio", refusal: "didNotReachWhisparr" });
    expect(monitorMenu(unreached, false, null)).toEqual({
      reason: EXPECTED_READ_NOTICE.didNotReachWhisparr,
      items: [],
      readAgain: { label: "Try again", reason: null, detail: null },
    });
    expect(monitorMenu(unreached, true, null).readAgain?.reason).toBe(WAITING_FOR_WHISPARR);
  });
});

describe("what an action refusal states", () => {
  it("gives every refused action its sentence, stated against the entity the action was for", () => {
    for (const kind of MONITOR_REFUSAL_KINDS) {
      const notice = controlNotice({
        failed: false,
        refusal: kind,
        monitoredScope: null,
        run: null,
        about: A_STUDIO_WITH_NO_SOURCE,
      });
      expect(sentenceOf(notice), kind).toBe(EXPECTED_NOTICE[kind]);
      if (notice !== null) expect(notice.kind, kind).toBe("error");
    }
  });

  it("speaks this extension's own read bound as this extension's, not as Whisparr declining", () => {
    expect(
      monitorMenu(view({ kind: "studio", refusal: "answerTooLargeToRead" }), false, null).reason,
    ).toBe(INSTANCE_ANSWER_WAS_TOO_LARGE_TO_READ);
    expect(
      controlNotice({
        failed: false,
        refusal: "answerTooLargeToRead",
        monitoredScope: null,
        run: null,
        about: A_STUDIO_WITH_NO_SOURCE,
      })?.sentence,
    ).toBe(INSTANCE_ANSWER_WAS_TOO_LARGE_TO_READ);
  });

  it("speaks an absent entry as an absence, not as Whisparr declining", () => {
    expect(
      monitorMenu(view({ kind: "studio", refusal: "instanceHoldsNoSuchEntity" }), false, null)
        .reason,
    ).toBe(INSTANCE_HOLDS_NO_SUCH_ENTRY);
    expect(
      controlNotice({
        failed: false,
        refusal: "instanceHoldsNoSuchEntity",
        monitoredScope: null,
        run: null,
        about: A_STUDIO_WITH_NO_SOURCE,
      })?.sentence,
    ).toBe(INSTANCE_HOLDS_NO_SUCH_ENTRY);
  });

  it("reads a failure ahead of a refusal notice", () => {
    for (const failed of [true, false]) {
      for (const refusal of [...MONITOR_REFUSAL_KINDS, null]) {
        const notice = refusal === null ? null : EXPECTED_NOTICE[refusal];
        const expected = failed ? ACTION_DID_NOT_REACH_WHISPARR : notice;

        expect(
          sentenceOf(
            controlNotice({
              failed,
              refusal,
              monitoredScope: null,
              run: null,
              about: A_STUDIO_WITH_NO_SOURCE,
            }),
          ),
          `${String(failed)} ${String(refusal)}`,
        ).toBe(expected);
      }
    }
  });
});

describe("what the control says about a run the last action started", () => {
  it.each([
    [
      { state: "running" } as const,
      {
        kind: "success",
        sentence: "The job started. Its progress is in Settings → Operations → Jobs.",
      },
    ],
    [
      { state: "completed", summary: "3 files linked, 1 failed." } as const,
      { kind: "muted", sentence: "3 files linked, 1 failed." },
    ],
    [
      { state: "completed", summary: null } as const,
      {
        kind: "muted",
        sentence: "The job finished. The result is in Settings → Operations → Jobs.",
      },
    ],
    [
      { state: "stopped" } as const,
      {
        kind: "warning",
        sentence:
          "The job stopped before it finished. The reason is in Settings → Operations → Jobs.",
      },
    ],
  ])("states %o as its own line", (run, expected) => {
    expect(
      controlNotice({
        failed: false,
        refusal: "none",
        monitoredScope: null,
        run,
        about: A_STUDIO_WITH_NO_SOURCE,
      }),
    ).toEqual(expected);
  });

  it("lets a refusal and a failure speak ahead of the run", () => {
    const run = { state: "running" } as const;

    expect(
      controlNotice({
        failed: true,
        refusal: "none",
        monitoredScope: null,
        run,
        about: A_STUDIO_WITH_NO_SOURCE,
      }),
    ).toEqual({ kind: "error", sentence: ACTION_DID_NOT_REACH_WHISPARR });
    expect(
      sentenceOf(
        controlNotice({
          failed: false,
          refusal: "instanceRefused",
          monitoredScope: null,
          run,
          about: A_STUDIO_WITH_NO_SOURCE,
        }),
      ),
    ).toBe(EXPECTED_NOTICE.instanceRefused);
  });
});

describe("what the control says about a change that started no run", () => {
  it.each([
    ["futureScenes", "Monitored: new releases."],
    ["allScenes", "Monitored: all scenes."],
  ] as const)("states the scope %s it left as the press's result", (scope, sentence) => {
    expect(
      controlNotice({
        failed: false,
        refusal: null,
        monitoredScope: scope,
        run: null,
        about: A_STUDIO_WITH_NO_SOURCE,
      }),
    ).toEqual({ kind: "success", sentence });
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
  const SETUP_FAILED = "Whisparr Sync setup is not finished.";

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

// Copied from the copy table for one entity, so a row confirmed with the wrong sentence fails.
const ALL_SCENES_FOR_ONE =
  "Whisparr monitors every scene it has that you do not own, including older ones. Each one downloads when your indexers offer it. To get older scenes now, select Search all monitored.";
const NOT_UNDONE = "Selecting Monitor new releases later does not undo this.";
const NEW_RELEASES_FOR_ONE =
  "Whisparr adds this studio if it does not have it. Cove links the files you own to it. Whisparr adds every older scene to its exclusion list. Selecting Monitor all scenes later does not remove them.";
const SEARCH_FOR_ONE =
  "Whisparr searches for every scene it monitors for this studio and downloads what it finds. That uses indexer traffic and disk.";

describe("the rows that are confirmed before they are sent", () => {
  it("confirms the two scopes and the search on a studio, and nothing else", () => {
    const menu = monitorMenu(view({ kind: "studio", monitored: true }), false, null);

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
      "Search all monitored": SEARCH_FOR_ONE,
    });
  });

  // A performer has no narrower scope to go back to.
  it("confirms a performer's one plain monitor item with no word about narrowing a scope", () => {
    const menu = monitorMenu(view({ kind: "performer" }), false, null);
    const monitor = menu.items.find((item) => item.item === "monitor");
    if (monitor === undefined) throw new Error("the performer menu offers no monitor row");

    expect(monitorConfirmation(monitor, 1, "performer")).toBe(ALL_SCENES_FOR_ONE);
  });

  it("confirms the same rows of a selection, counting what it covers", () => {
    expect(
      bulkMonitorActions("studio").map((action) => [
        action.key,
        monitorConfirmation(action.row, 2, "studio")?.startsWith("This covers 2 studios.") ?? null,
      ]),
    ).toEqual([
      ["scope:futureScenes", true],
      ["scope:allScenes", true],
      ["unmonitor", null],
      ["secondary:searchAllMonitored", true],
    ]);
  });
});

describe("a selection's rows", () => {
  it("carry the details the entity menu states for the same rows", () => {
    expect(bulkMonitorActions("studio").map((action) => [action.key, action.detail])).toEqual([
      [
        "scope:futureScenes",
        "Whisparr adds every older scene to its exclusion list. Selecting Monitor all scenes later does not remove them.",
      ],
      [
        "scope:allScenes",
        "Whisparr monitors the whole back catalogue and downloads each scene when your indexers offer it.",
      ],
      ["unmonitor", "Scenes already monitored stay monitored and can still download."],
      [
        "secondary:searchAllMonitored",
        "Whisparr searches for every monitored scene and downloads what it finds.",
      ],
    ]);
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
