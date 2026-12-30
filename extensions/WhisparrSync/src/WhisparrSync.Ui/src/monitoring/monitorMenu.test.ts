import { readFileSync } from "node:fs";
import path from "node:path";
import { describe, expect, it } from "vitest";

import type { EntityMonitoringView, MonitorScope, RefusalKind, WhisparrEntityKind } from "../wire";
import { SCOPE_ALL_SCENES, SCOPE_FUTURE_SCENES, WAITING_FOR_WHISPARR } from "../common/ui/copy";
import { setupStateOf, type SetupState } from "../common/lib/setupState";
import { monitoringView, refusal, SETUP_READY, setupFailing } from "../common/lib/testAnswers";
import { membersOf } from "../common/lib/membersOf";
import { MONITOR_ACTIONS } from "./monitorActions";
import {
  menuState,
  monitorMenu,
  readFailedMenu,
  type MenuReason,
  type MonitorMenu,
  type MonitorMenuItem,
} from "./monitorMenu";

const READY = setupStateOf(SETUP_READY, null);

const WEBHOOK_FAILS = setupStateOf(
  setupFailing({ kind: "callback", reason: "notRegistered" }),
  null,
);

// Whisparr has every entity it monitors.
function view(
  over: Partial<EntityMonitoringView> & { kind: WhisparrEntityKind },
): EntityMonitoringView {
  return { ...monitoringView({ present: over.monitored === true }), ...over };
}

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

function selectedScopes(items: readonly MonitorMenuItem[]): readonly string[] {
  return items.flatMap((item) => (item.selected ? [MONITOR_ACTIONS[item.id].label] : []));
}

const SCOPES = ["monitorNewReleases", "monitorAllScenes"];

const HELD_ROWS = ["addMyScenes", "linkFiles", "searchAllMonitored", "qualityProfile"];

describe("the rows the menu offers", () => {
  // Whisparr can have an entity it does not monitor, and its answer can leave out whether it does.
  it.each([
    ["studio", false, false, SCOPES],
    ["studio", null, false, SCOPES],
    ["studio", true, false, [...SCOPES, ...HELD_ROWS]],
    ["studio", true, true, [...SCOPES, "unmonitor", ...HELD_ROWS]],
    ["performer", false, false, SCOPES],
    ["performer", null, false, SCOPES],
    ["performer", true, false, [...SCOPES, ...HELD_ROWS]],
    ["performer", true, true, [...SCOPES, "unmonitor", ...HELD_ROWS]],
  ] as const)("for a %s, present %s and monitored %s", (kind, present, monitored, ids) =>
    expect(menuFor({ kind, present, monitored }).items.map((item) => item.id)).toEqual(ids),
  );

  // Blank is a studio with no search name, and null is an answer without one.
  it.each(["", "Northwind Shorts"])("the search name after the search, where it is '%s'", (name) =>
    expect(
      menuFor({ kind: "studio", present: true, searchName: name }).items.map((item) => item.id),
    ).toEqual([
      ...SCOPES,
      "addMyScenes",
      "linkFiles",
      "searchAllMonitored",
      "searchName",
      "qualityProfile",
    ]),
  );

  it.each([
    [
      "studio",
      [
        [
          "Monitor new releases",
          "New scenes can download. Older scenes are added without monitoring.",
        ],
        ["Monitor all scenes", "New and older scenes can download."],
        ["Unmonitor", "Scenes already monitored can still download."],
        [
          "Add my scenes",
          "Adds and links your scenes that Whisparr does not have. Nothing is downloaded.",
        ],
        ["Link my files", "Tells Whisparr which of its scenes you have. Nothing is downloaded."],
        ["Search all monitored", "Whisparr searches now and downloads what it finds."],
        ["Quality profile", "For scenes Whisparr adds from now on."],
      ],
      true,
    ],
    [
      "performer",
      [
        [
          "Monitor new releases",
          "New scenes can download. Older scenes are added without monitoring.",
        ],
        ["Monitor all scenes", "New and older scenes can download."],
      ],
      false,
    ],
  ] as const)("name what each does on a %s", (kind, rows, monitored) => {
    const { items } = menuFor({ kind, monitored });

    expect(items.map(({ id }) => [MONITOR_ACTIONS[id].label, MONITOR_ACTIONS[id].detail])).toEqual(
      rows,
    );
    expect(items.map((item) => item.reason)).toEqual(items.map(() => null));
  });
});

describe("the scope pair", () => {
  // An unmonitored entity in Whisparr can carry a date gate.
  it("offers the scopes as two ways to start while the entity is not monitored, whatever scope the read reported", () => {
    for (const scope of [null, "futureScenes", "allScenes"] as const) {
      const menu = menuFor({ kind: "studio", present: true, monitored: false, scope });

      expect(menu.items.length, String(scope)).toBeGreaterThan(0);
      for (const item of menu.items) expect(item.selected, String(scope)).toBeUndefined();
    }
  });

  it.each(["studio", "performer"] as const)(
    "marks the scope the read of a monitored %s reported",
    (kind) => {
      const marked = (scope: MonitorScope) =>
        selectedScopes(menuFor({ kind, monitored: true, scope }).items);

      expect(marked("allScenes")).toEqual([SCOPE_ALL_SCENES]);
      expect(marked("futureScenes")).toEqual([SCOPE_FUTURE_SCENES]);
    },
  );

  it("marks no scope at all on a monitored entity whose read reported none", () => {
    const menu = menuFor({ kind: "studio", monitored: true, scope: null });

    expect(selectedScopes(menu.items)).toEqual([]);
  });
});

// Whether a new read can answer differently. The kinds left out are about a scene or a change, and no
// read of a studio or performer answers them.
const REFUSED_READS: Record<
  Exclude<
    RefusalKind,
    | "none"
    | "libraryMayHaveScene"
    | "startDateHasNoTag"
    | "downloadsPaused"
    | "videoIsMovie"
    | "fileIsAtTheWantedQuality"
    | "qualityProfileAllowsNoUpgrades"
    | `scene${string}`
    | `whisparr${string}`
  >,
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
  it.each(membersOf(REFUSED_READS))("of kind %s offers no row", (refused) => {
    const menu = menuFor({ kind: "studio", refusal: refusal(refused) });
    const [kind, offersReadAgain] = REFUSED_READS[refused];

    expect(menu.items).toEqual([]);
    expect(menu.reason?.kind).toBe(kind);
    expect(menu.offersReadAgain).toBe(offersReadAgain);
  });

  it("is stated as a read, against the entity and the source its answer named", () => {
    const sentence = (kind: RefusalKind) =>
      menuFor({ kind: "performer", refusal: refusal(kind), source: "thePornDb" }).reason?.sentence;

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
    const refused = view({ kind: "studio", refusal: refusal("instanceRefused") });

    const menu = monitorMenu(
      refused,
      false,
      setupStateOf(setupFailing({ kind: "connection", reason: "keyRejected" }), null),
      true,
    );
    expect(menu.reason).toEqual({ kind: "problem", sentence: keyRefused });
    expect(menu.offersReadAgain).toBe(false);

    expect(monitorMenu(refused, false, WEBHOOK_FAILS, true).reason?.sentence).toBe(
      "Whisparr refused the request. The reason is in Whisparr's System → Log Files.",
    );
  });

  it("says that Whisparr is too old in place of not connected", () =>
    expect(
      monitorMenu(
        view({ kind: "studio", refusal: refusal("notConfigured") }),
        false,
        setupStateOf(setupFailing({ kind: "connection", reason: "versionTooOld" }), null),
        true,
      ),
    ).toEqual({
      reason: {
        kind: "problem",
        sentence: "Whisparr is too old for Whisparr Sync. Update Whisparr to the latest version.",
      },
      items: [],
      offersReadAgain: false,
    }));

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

describe("an account that cannot change Whisparr", () =>
  it("is offered no row and is told which permission it needs", () => {
    for (const setup of [READY, WEBHOOK_FAILS]) {
      expect(menuFor({ kind: "studio", monitored: true }, { setup, canChange: false })).toEqual({
        reason: {
          kind: "permission",
          sentence:
            "Your Cove account cannot change Whisparr. It needs permission to use Whisparr Sync.",
        },
        items: [],
        offersReadAgain: false,
      });
    }
  }));

describe("the state beside the menu's heading", () => {
  it.each([
    ["monitored", view({ kind: "studio", monitored: true })],
    ["unmonitored", view({ kind: "studio", present: true })],
    ["notAdded", view({ kind: "studio", present: false })],
    ["statusUnknown", view({ kind: "studio", refusal: refusal("didNotReachWhisparr") })],
    [null, view({ kind: "studio", refusal: refusal("notConfigured") })],
    [null, view({ kind: "studio", refusal: refusal("noIdentityInThisNamespace") })],
    [null, view({ kind: "studio", refusal: refusal("severalIdentitiesInThisNamespace") })],
    [null, view({ kind: "studio", refusal: refusal("callerMayNotReachThisEntity") })],
  ] as const)("is %s for %o", (state, answer) => expect(menuState(answer, false)).toBe(state));

  it("is unknown after a read that got no answer, and absent before one", () => {
    expect(menuState(null, true)).toBe("statusUnknown");
    expect(menuState(null, false)).toBeNull();
  });
});

describe("an action already on its way", () =>
  it("disables every item and says what is being waited for", () => {
    for (const kind of ["studio", "performer"] as const) {
      for (const monitored of [false, true]) {
        const menu = menuFor({ kind, monitored }, { inFlight: true });

        expect(menu.items.length, `${kind} ${String(monitored)}`).toBeGreaterThan(0);
        for (const item of menu.items) {
          expect(item.reason, `${kind} ${item.id}`).toBe(WAITING_FOR_WHISPARR);
        }
      }
    }
  }));

describe("a setup check that fails", () => {
  const SETUP_FAILED =
    "Whisparr Sync setup is not finished. The Import webhook check failed. Finish the setup in Settings → Extensions → Whisparr Sync.";

  it("disables every item with its reason, ahead of an action on its way", () => {
    for (const kind of ["studio", "performer"] as const) {
      for (const inFlight of [false, true]) {
        const menu = menuFor(
          { kind, present: true, monitored: true },
          { inFlight, setup: WEBHOOK_FAILS },
        );

        expect(menu.items.length, kind).toBeGreaterThan(0);
        for (const item of menu.items) {
          expect(item.reason, `${kind} ${item.id}`).toBe(SETUP_FAILED);
        }
        expect(menu.reason, kind).toEqual({ kind: "problem", sentence: SETUP_FAILED });
      }
    }
  });

  it("states a check still on its way as a wait", () =>
    expect(menuFor({ kind: "studio" }, { setup: setupStateOf(undefined, null) }).reason?.kind).toBe(
      "busy",
    ));
});

describe("the verbs this build carries out", () => {
  // An item without a mounted route answers 404, and a route without an item cannot be reached. The
  // wire document is emitted from the shipped route registrations.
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

  function offeredVerbs(): string[] {
    const verbs = new Set<string>();
    for (const kind of ["studio", "performer"] as const) {
      for (const item of menuFor({ kind, present: true, monitored: true, searchName: "" }).items) {
        verbs.add(MONITOR_ACTIONS[item.id].route);
      }
    }
    return [...verbs].sort();
  }

  it("reaches every verb the server mounts and no other", () =>
    expect(offeredVerbs()).toEqual(mountedVerbs()));
});

const NEW_RELEASES_FOR_ONE =
  "New scenes download when your indexers offer them. Whisparr adds older scenes without monitoring them. For this it needs a tag name in its settings. If there is none, Cove fills one in. Older scenes that Whisparr already monitors can still download.";

describe("the rows that are confirmed before they are sent", () =>
  it.each([
    ["monitorNewReleases", "studio", NEW_RELEASES_FOR_ONE],
    ["monitorNewReleases", "performer", NEW_RELEASES_FOR_ONE],
    ["unmonitor", "studio", null],
    ["addMyScenes", "studio", null],
    ["linkFiles", "studio", null],
    [
      "searchAllMonitored",
      "studio",
      "Whisparr searches for every scene it monitors for this studio and downloads what it finds. That can include better files for scenes you have.",
    ],
  ] as const)("%s of a %s", (id, kind, confirmation) =>
    expect(MONITOR_ACTIONS[id].confirmation?.(1, kind) ?? null).toBe(confirmation),
  ));
