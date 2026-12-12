// @vitest-environment jsdom
import { afterEach, beforeEach, expect, test, vi } from "vitest";
import { cleanup, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { callsTo, jsonResponse, onRoute, resetHost } from "../common/lib/testHost";
import { withQueryClient } from "../common/lib/testQueryClient";
import { SETUP_READY } from "../common/lib/testSetup";
import type { SetupCheckView } from "../wire";

vi.mock("@cove/runtime/api", () => import("../common/lib/testHost"));

const { SetupChecklistSection } = await import("./SetupChecklistSection");
const { useSetupCheck } = await import("./useSetupCheck");

function Checklist() {
  return <SetupChecklistSection setup={useSetupCheck()} />;
}

beforeEach(() => {
  resetHost();
});

afterEach(cleanup);

// The connection passed, two Whisparr roots were compared and one agreed with no Cove library path,
// and the checks after it ran. Each sentence below is copied from the copy table, so a row drawn
// from the wrong reason reads differently.
const ONE_ROOT_OUTSIDE: SetupCheckView = {
  ready: false,
  checkedAtUtc: "2026-12-01T09:00:00Z",
  items: [
    { kind: "connection", state: "passed", subject: null, reason: null, agreement: null },
    { kind: "metadataSource", state: "passed", subject: null, reason: null, agreement: null },
    { kind: "rootFolders", state: "passed", subject: "/data/media", reason: null, agreement: null },
    {
      kind: "rootFolders",
      state: "failed",
      subject: "/mnt/other",
      reason: "rootNotInCoveLibrary",
      agreement: "nothingResolved",
    },
    { kind: "renaming", state: "failed", subject: null, reason: "renamingOn", agreement: null },
    { kind: "hardLinks", state: "passed", subject: null, reason: null, agreement: null },
    { kind: "libraryWritable", state: "passed", subject: "/data", reason: null, agreement: null },
    { kind: "callback", state: "failed", subject: null, reason: "notRegistered", agreement: null },
  ],
};

const UNREACHABLE: SetupCheckView = {
  ready: false,
  checkedAtUtc: "2026-12-01T09:00:00Z",
  items: [
    { kind: "connection", state: "failed", subject: null, reason: "unreachable", agreement: null },
    { kind: "metadataSource", state: "notRun", subject: null, reason: null, agreement: null },
  ],
};

function rows(): string[] {
  return within(screen.getByRole("list"))
    .getAllByRole("listitem")
    .map((row) => row.textContent);
}

test("lists one row per check, with the subject and what to change for each that failed", async () => {
  onRoute("GET", "setup", ONE_ROOT_OUTSIDE);
  render(withQueryClient(<Checklist />));

  await screen.findByRole("list");
  expect(rows()).toEqual([
    "PassedWhisparr connection",
    "PassedMetadata source",
    "PassedRoot folder/data/media",
    "FailedRoot folder/mnt/other" +
      'Cove can\'t work out the path Whisparr uses for the library folder that holds this root folder. Enter it under "Where Whisparr holds your folders". ' +
      "Whisparr holds no file of the right size at any path Cove asked it about.",
    "FailedFile renaming" +
      'Whisparr renames the files it imports. In Whisparr\'s Media Management settings, turn off "Rename Scenes" and "Rename Movies". Then press "Check again".',
    "PassedHard links",
    "PassedLibrary write access/data",
    "FailedImport webhook" +
      'Whisparr does not have the import webhook. Press "Register in Whisparr" below.',
  ]);
  expect(screen.queryByText("Every check passed. Whisparr Sync is set up.")).toBeNull();
});

test("a root that matched nothing while a library folder held no scanned video says how to go on", async () => {
  onRoute("GET", "setup", {
    ready: false,
    checkedAtUtc: "2026-12-01T09:00:00Z",
    items: [
      {
        kind: "rootFolders",
        state: "failed",
        subject: "/data/media",
        reason: "rootNotInCoveLibrary",
        agreement: "noFileToProbeWith",
      },
    ],
  } satisfies SetupCheckView);
  render(withQueryClient(<Checklist />));

  await screen.findByRole("list");
  expect(rows()).toEqual([
    "FailedRoot folder/data/media" +
      'No Cove library path matches this Whisparr root folder yet. Cove can check a library folder only once it holds a scanned video. If this root is one of Cove\'s library folders, put one video in it and scan the library. Then press "Check again".',
  ]);
});

// No library path's reading explains the root, so the folder section has no row for it.
test("a root no library path holds says where to add it, and not to state a path", async () => {
  onRoute("GET", "setup", {
    ready: false,
    checkedAtUtc: "2026-12-01T09:00:00Z",
    items: [
      {
        kind: "rootFolders",
        state: "failed",
        subject: "/mnt/other",
        reason: "rootNotInCoveLibrary",
        agreement: null,
      },
    ],
  } satisfies SetupCheckView);
  render(withQueryClient(<Checklist />));

  await screen.findByRole("list");
  expect(rows()).toEqual([
    "FailedRoot folder/mnt/other" +
      'No Cove library path holds this Whisparr root folder. Add the folder as a library path in Cove under Settings → Library → Paths & Storage, or remove the root folder in Whisparr. Then press "Check again".',
  ]);
});

test("a warning row says what to change, and the setup still reads as set up", async () => {
  onRoute("GET", "setup", {
    ready: true,
    checkedAtUtc: "2026-12-01T09:00:00Z",
    items: [
      { kind: "connection", state: "passed", subject: null, reason: null, agreement: null },
      {
        kind: "metadataServer",
        state: "warning",
        subject: null,
        reason: "noMetadataServer",
        agreement: null,
      },
      {
        kind: "monitorNewItems",
        state: "warning",
        subject: null,
        reason: "monitorNewItemsOff",
        agreement: null,
      },
    ],
  } satisfies SetupCheckView);
  render(withQueryClient(<Checklist />));

  expect(
    await screen.findByText(
      "Whisparr Sync is set up. Read each warning below: it names a setting you may want to change.",
    ),
  ).toBeTruthy();
  expect(rows()).toEqual([
    "PassedWhisparr connection",
    "WarningCove metadata server" +
      'Cove has no metadata server for the metadata source Whisparr uses. Without one, the scenes Whisparr imports reach Cove without their details. Add the server and its API key under Settings → Data Sources & Data → Metadata Servers. Then press "Check again".',
    "WarningMonitor New Items" +
      'Whisparr\'s "Monitor New Items" setting is off. Whisparr adds the new scenes it finds for a studio or performer you monitor, but does not monitor them, so it does not download them. In Whisparr, go to Settings → General and turn on "Monitor New Items". Then press "Check again".',
  ]);
  expect(screen.queryByText("Every check passed. Whisparr Sync is set up.")).toBeNull();
});

test("says a check after a failed one was not run", async () => {
  onRoute("GET", "setup", UNREACHABLE);
  render(withQueryClient(<Checklist />));

  await screen.findByRole("list");
  expect(rows()).toEqual([
    "FailedWhisparr connection" +
      "Cove can't reach Whisparr at the saved address. Check the address and that Whisparr is running.",
    "Not checkedMetadata source" + "Not checked, because an earlier check failed.",
  ]);
});

test("says so when every check passed", async () => {
  onRoute("GET", "setup", SETUP_READY);
  render(withQueryClient(<Checklist />));

  expect(await screen.findByText("Every check passed. Whisparr Sync is set up.")).toBeTruthy();
  expect(rows().every((row) => row.startsWith("Passed"))).toBe(true);
});

test("Check again takes a fresh reading and lists it in place of the held one", async () => {
  const user = userEvent.setup();
  onRoute("GET", "setup", UNREACHABLE);
  onRoute("POST", "setup/check", SETUP_READY);
  render(withQueryClient(<Checklist />));
  await screen.findByRole("list");

  await user.click(screen.getByRole("button", { name: "Check again" }));

  expect(await screen.findByText("Every check passed. Whisparr Sync is set up.")).toBeTruthy();
  expect(callsTo("POST", "setup/check")).toHaveLength(1);
  // The fresh reading replaces the held one, so the list is not read a second time.
  expect(callsTo("GET", "setup")).toHaveLength(1);
});

test("a Check again that failed says so and keeps the last result on screen", async () => {
  const user = userEvent.setup();
  onRoute("GET", "setup", UNREACHABLE);
  onRoute("POST", "setup/check", () => jsonResponse({ title: "Internal Server Error" }, 500));
  render(withQueryClient(<Checklist />));
  await screen.findByRole("list");

  await user.click(screen.getByRole("button", { name: "Check again" }));

  expect(
    await screen.findByText("Cove couldn't run the checks again. The list shows the last result."),
  ).toBeTruthy();
  expect(rows()[0]).toContain("Failed");
});

test("a setup read that failed says the setup could not be checked", async () => {
  onRoute("GET", "setup", () => Promise.reject(new Error("nothing answered")));
  render(withQueryClient(<Checklist />));

  expect(
    await screen.findByText("Cove couldn't check the Whisparr Sync setup. Try again shortly."),
  ).toBeTruthy();
  expect(screen.queryByRole("list")).toBeNull();
});

// With no list on screen, a sentence about the last result would point at nothing.
test("a Check again that failed with no result on screen adds nothing about a list", async () => {
  const user = userEvent.setup();
  onRoute("GET", "setup", () => Promise.reject(new Error("nothing answered")));
  onRoute("POST", "setup/check", () => jsonResponse({ title: "Internal Server Error" }, 500));
  render(withQueryClient(<Checklist />));
  await screen.findByText("Cove couldn't check the Whisparr Sync setup. Try again shortly.");

  await user.click(screen.getByRole("button", { name: "Check again" }));

  // Settled once the control row is no longer busy.
  await waitFor(() => {
    expect(callsTo("POST", "setup/check")).toHaveLength(1);
    expect(document.querySelector('[aria-busy="true"]')).toBeNull();
  });
  expect(screen.queryByText(/The list shows the last result/)).toBeNull();
});
