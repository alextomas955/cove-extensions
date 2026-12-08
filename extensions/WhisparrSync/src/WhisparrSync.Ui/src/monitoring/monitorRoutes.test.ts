// The entity verbs the rules module offers, against the entity verbs the server mounts. Whether a
// route exists is a fact about the server that the browser cannot see: an item wired to a route
// nobody mounted posts into a 404, and a route with no item is a verb no reader can reach. Both
// read as nothing happening.
//
// The wire document is emitted from the shipped route registrations, so it is the one place that
// knows. In its own file because the rendering tests run under jsdom, where the filesystem is not
// reachable.
import { readFileSync } from "node:fs";
import path from "node:path";
import { test, expect } from "vitest";

import type { EntityMonitoringView } from "../wire";
import { monitorMenu, routeFor, type SelectableKind } from "./monitorMenuLogic";

const wireDocument = path.resolve(
  import.meta.dirname,
  "..",
  "..",
  "..",
  "..",
  "wire",
  "openapi.json",
);

function mountedVerbs(): string[] {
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
      const view: EntityMonitoringView & { kind: SelectableKind } = {
        kind,
        present: true,
        monitored,
        refusal: "none",
        scope: null,
        source: null,
      };
      for (const item of monitorMenu(view, false).items) {
        verbs.add(routeFor(item, monitored));
      }
    }
  }
  return [...verbs].sort();
}

test("the menu reaches every verb the server mounts and no other", () => {
  expect(offeredVerbs()).toEqual(mountedVerbs());
});
