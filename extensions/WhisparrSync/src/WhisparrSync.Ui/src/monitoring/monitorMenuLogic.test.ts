import { readFileSync } from "node:fs";
import path from "node:path";
import { describe, expect, it } from "vitest";

import type { EntityMonitoringView, MonitorRefusalKind, MonitorScope } from "../wire";
import { SCOPE_ALL_SCENES, SCOPE_FUTURE_SCENES, WAITING_FOR_WHISPARR } from "../common/ui/copy";
import { setupStateOf, type SetupState } from "../common/lib/setupLogic";
import { monitoringView, SETUP_READY, setupFailing } from "../common/lib/testAnswers";
import { membersOf } from "../common/lib/totalTableLogic";
import {
  menuState,
  monitorConfirmation,
  monitorMenu,
  monitorMenuItemKey,
  readFailedMenu,
  routeFor,
  type MenuReason,
  type MonitorMenu,
  type MonitorMenuItem,
  type SelectableKind,
} from "./monitorMenuLogic";

const READY = setupStateOf(SETUP_READY, null);

const WEBHOOK_FAILS = setupStateOf(
  setupFailing({ kind: "callback", subject: null, reason: "notRegistered", agreement: null }),
  null,
);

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

/** The rows as the menu orders them, each by its key. */
function keysOf(items: readonly MonitorMenuItem[]): readonly string[] {
  return items.map(monitorMenuItemKey);
}

function selectedScopes(items: readonly MonitorMenuItem[]): readonly string[] {
  return items.flatMap((item) => (item.item === "scope" && item.selected ? [item.label] : []));
}

const SECONDARY_KEYS = [
  "secondary:addAllMissing",
  "secondary:reflectOwned",
  "secondary:searchAllMonitored",
];

describe("the rows the menu offers", () => {
  // The scopes read in one order whatever the state. Whisparr can hold an entity it does not
  // monitor, and its answer can leave out whether it does.
  it.each([
    ["studio", false, false, ["scope:futureScenes", "scope:allScenes"]],
    ["studio", null, false, ["scope:futureScenes", "scope:allScenes"]],
    ["studio", true, false, ["scope:futureScenes", "scope:allScenes", ...SECONDARY_KEYS]],
    [
      "studio",
      true,
      true,
      ["scope:futureScenes", "scope:allScenes", "unmonitor", ...SECONDARY_KEYS],
    ],
    // A performer expresses no scope, so it is offered no choice of one.
    ["performer", false, false, ["monitor"]],
    ["performer", null, false, ["monitor"]],
    ["performer", true, false, ["monitor", ...SECONDARY_KEYS]],
    ["performer", true, true, ["unmonitor", ...SECONDARY_KEYS]],
  ] as const)("for a %s, present %s and monitored %s", (kind, present, monitored, keys) => {
    expect(keysOf(menuFor({ kind, present, monitored }).items)).toEqual(keys);
  });

  // Every row can be pressed once the setup passes.
  it.each([
    [
      "studio",
      [
        [
          "Monitor new releases",
          "New scenes can download. Older scenes go on Whisparr's exclusion list.",
        ],
        ["Monitor all scenes", "New and older scenes can download."],
        ["Unmonitor", "Scenes already monitored can still download."],
        [
          "Add my scenes",
          "Adds and links your scenes that Whisparr does not have. Nothing is downloaded.",
        ],
        ["Link my files", "Tells Whisparr which of its scenes you have. Nothing is downloaded."],
        ["Search all monitored", "Whisparr searches now and downloads what it finds."],
      ],
      true,
    ],
    ["performer", [["Monitor", "New and older scenes can download."]], false],
  ] as const)("name what each does on a %s", (kind, rows, monitored) => {
    const { items } = menuFor({ kind, monitored });

    expect(items.map(({ label, detail }) => [label, detail])).toEqual(rows);
    expect(items.map((item) => item.reason)).toEqual(items.map(() => null));
  });
});

describe("the scope pair", () => {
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

// How strongly each refused read is stated, and whether a new read can answer differently. Typed over
// the wire union, so a kind added to the enum fails the build here.
const REFUSED_READS: Record<
  Exclude<MonitorRefusalKind, "none">,
  readonly [MenuReason["kind"], offersReadAgain: boolean]
> = {
  notConfigured: ["problem", false],
  callerMayNotReachThisEntity: ["permission", false],
  noIdentityInThisNamespace: ["problem", false],
  severalIdentitiesInThisNamespace: ["problem", false],
  noQualityProfile: ["problem", false],
  noRootFolder: ["problem", false],
  noAgreedRootForThisEntity: ["problem", false],
  noRootFolderInThisLibraryPath: ["problem", false],
  chosenQualityProfileGone: ["problem", false],
  didNotReachWhisparr: ["problem", true],
  instanceRefused: ["problem", true],
  answerTooLargeToRead: ["problem", false],
  metadataSourceNotRead: ["problem", false],
  instanceHoldsNoSuchEntity: ["problem", false],
  instanceDidNotReportTheChange: ["problem", false],
};

describe("a refused read", () => {
  it.each(membersOf(REFUSED_READS))("of kind %s offers no row", (refusal) => {
    const menu = menuFor({ kind: "studio", refusal });
    const [kind, offersReadAgain] = REFUSED_READS[refusal];

    expect(menu.items).toEqual([]);
    expect(menu.reason?.kind).toBe(kind);
    expect(menu.offersReadAgain).toBe(offersReadAgain);
  });

  it("is stated as a read, against the entity and the source its answer named", () => {
    const sentence = (refusal: MonitorRefusalKind) =>
      menuFor({ kind: "performer", refusal, source: "thePornDb" }).reason?.sentence;

    expect(sentence("callerMayNotReachThisEntity")).toBe(
      "Your Cove account does not have access to this performer.",
    );
    expect(sentence("severalIdentitiesInThisNamespace")).toBe(
      'This performer has more than one ThePornDB ID. Remove the wrong ones under "Remote IDs" in the performer\'s Edit dialog.',
    );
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
      "Whisparr refused the request. The reason is in Whisparr's System → Log Files.",
    );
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

describe("an action already on its way", () => {
  it("disables every item and says what is being waited for", () => {
    for (const kind of ["studio", "performer"] as const) {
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
    for (const kind of ["studio", "performer"] as const) {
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
    for (const kind of ["studio", "performer"] as const) {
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

  it.each([
    ["scope", true, "scope"],
    ["scope", false, "monitor"],
    ["monitor", false, "monitor"],
    ["unmonitor", true, "unmonitor"],
  ] as const)(
    "carries the %s row of an entity monitored: %s out at %s",
    (item, monitored, route) => {
      const kind = item === "monitor" ? "performer" : "studio";
      const row = menuFor({ kind, monitored }).items.find((one) => one.item === item);

      expect(row && routeFor(row, monitored)).toBe(route);
    },
  );

  it.each([
    ["addAllMissing", "add-all-missing"],
    ["reflectOwned", "reflect-owned"],
    ["searchAllMonitored", "search-all-monitored"],
  ] as const)("carries %s out at its own route", (action, route) => {
    const row = menuFor({ kind: "studio", monitored: true }).items.find(
      (one) => one.item === "secondary" && one.action === action,
    );

    expect(row && routeFor(row, true)).toBe(route);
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
});
