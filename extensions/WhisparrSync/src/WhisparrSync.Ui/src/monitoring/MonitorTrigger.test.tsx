// @vitest-environment jsdom
import { test, expect, vi, beforeEach, afterEach } from "vitest";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { neverAnswers } from "../common/lib/testHost";
import { monitoringRefused, monitoringView } from "../common/lib/testAnswers";
import { controlName } from "./MonitorTrigger";
import {
  answers,
  answerEntityRoutes,
  studio,
  control,
  drawn,
  answered,
  isUnavailable,
} from "./testMonitorControl";

beforeEach(answerEntityRoutes);

afterEach(() => {
  vi.restoreAllMocks();
});

test("the first frame turns the logo's ring and says what it waits for, and cannot be pressed", async () => {
  const user = userEvent.setup();
  answers.read = neverAnswers;

  render(studio(1));

  expect(drawn()).toBe("waiting");
  expect(control().getAttribute("aria-label")).toBe("Whisparr. Cove is waiting for Whisparr.");
  expect(isUnavailable(control())).toBe(true);

  await user.click(control());
  expect(screen.queryByRole("menu")).toBeNull();
  // Else the menu would open by itself once the read answers.
  expect(control().getAttribute("aria-expanded")).toBe("false");
});

test.each([
  ["Whisparr: Not added", monitoringView({ present: false }), "outline"],
  ["Whisparr: Unmonitored", monitoringView({ present: true }), "colour"],
  ["Whisparr: Monitored", monitoringView({ monitored: true }), "colour with bookmark"],
  ["Whisparr: Not connected", monitoringRefused("notConfigured"), "outline"],
  ["Whisparr: No usable ID", monitoringRefused("noIdentityInThisNamespace"), "outline"],
  ["Whisparr: Unknown", monitoringRefused("didNotReachWhisparr"), "outline"],
])("%s draws the logo of its state", async (name, view, drawing) => {
  answers.read = () => view;
  render(studio(1));
  await answered();

  expect(control().title).toBe(name);
  expect(drawn()).toBe(drawing);
});

test.each([
  [null, false, "Whisparr"],
  [null, true, "Whisparr: Unknown"],
  [monitoringView({ present: false }), false, "Whisparr: Not added"],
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
])("%o with a failed read %s is named %s", (view, readFailed, name) =>
  expect(controlName(view, readFailed)).toBe(name),
);
