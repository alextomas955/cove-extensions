// @vitest-environment jsdom
import { test, expect, vi, beforeEach, afterEach } from "vitest";
import { cleanup, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { neverAnswers } from "../common/lib/testHost";
import { monitoringRefused, monitoringView } from "../common/lib/testAnswers";
import { WHISPARR_MONITORED } from "./monitoringCopy";
import { controlName } from "./MonitorTrigger";
import {
  answers,
  answerEntityRoutes,
  studio,
  control,
  glyphs,
  hasClass,
  answered,
  isUnavailable,
} from "./testMonitorControl";

vi.mock("@cove/runtime/api", () => import("../common/lib/testHost"));

beforeEach(answerEntityRoutes);

afterEach(() => {
  cleanup();
  vi.useRealTimers();
  vi.restoreAllMocks();
});

test("the first frame shows a spinner and says what it waits for, and cannot be pressed", async () => {
  const user = userEvent.setup();
  answers.read = neverAnswers;

  render(studio(1));

  expect(glyphs()).toBe(1);
  expect(hasClass(control(), "border-accent")).toBe(false);
  expect(control().getAttribute("aria-label")).toBe("Whisparr. Cove is waiting for Whisparr.");
  expect(isUnavailable(control())).toBe(true);

  await user.click(control());
  expect(screen.queryByRole("menu")).toBeNull();
  // Else the menu would open by itself once the read answers.
  expect(control().getAttribute("aria-expanded")).toBe("false");
});

test("a read answering not-monitored paints the mark and no tick", async () => {
  answers.read = () => monitoringView({ present: false });
  render(studio(1));
  await answered();

  expect(glyphs()).toBe(1);
  expect(hasClass(control(), "border-accent")).toBe(false);
  expect(control().getAttribute("aria-label")).toBe("Whisparr: Not added");
});

test("the monitored state is a border and a tick, and no accent fill on the control itself", async () => {
  answers.read = () => monitoringView({ monitored: true });

  render(studio(1));
  const button = await screen.findByRole("button", { name: WHISPARR_MONITORED });

  // The state lives on the border plus the tick, never on the mark.
  expect(glyphs()).toBe(2);
  expect(hasClass(button, "border-accent")).toBe(true);
  expect(button.title).toBe(WHISPARR_MONITORED);

  // The tint that lifts the border is a layer behind the mark.
  expect(hasClass(button, "bg-accent")).toBe(false);
  expect(hasClass(button, "bg-accent/10")).toBe(false);
  const tint = button.querySelector("span.bg-accent\\/10");
  expect(tint, "the accent tint is not drawn behind the mark").not.toBeNull();
  expect(tint?.parentElement).toBe(button);
});

test.each([
  [null, false, "Whisparr"],
  [null, true, "Whisparr: Unknown"],
  [monitoringView({ present: false }), false, "Whisparr: Not added"],
  // After an add without monitoring, the name says the add took.
  [monitoringView({ present: true }), false, "Whisparr: Unmonitored"],
  [monitoringView({ monitored: true }), false, "Whisparr: Monitored"],
  [
    monitoringView({ monitored: true, scope: "futureScenes" }),
    false,
    "Whisparr: Monitored, new releases",
  ],
  [
    monitoringView({ monitored: true, scope: "allScenes" }),
    false,
    "Whisparr: Monitored, all scenes",
  ],
  [monitoringRefused("notConfigured"), false, "Whisparr: Not connected"],
  // Whisparr was never asked, so the control does not call its state unknown.
  [monitoringRefused("noIdentityInThisNamespace"), false, "Whisparr: No usable ID"],
  [monitoringRefused("severalIdentitiesInThisNamespace"), false, "Whisparr: No usable ID"],
  [monitoringRefused("didNotReachWhisparr"), false, "Whisparr: Unknown"],
])("%o with a failed read %s is named %s", (view, readFailed, name) => {
  expect(controlName(view, readFailed)).toBe(name);
});
