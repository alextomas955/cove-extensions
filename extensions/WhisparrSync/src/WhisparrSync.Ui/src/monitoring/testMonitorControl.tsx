/** The Whisparr control of a studio or performer page over a host that answers its routes. */
import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { expect } from "vitest";

import { hostCalls, onRoute, resetHost, type RouteAnswer } from "../common/lib/testHost";
import { monitoringView } from "../common/lib/testAnswers";
import { withQueryClient } from "../common/lib/testQueryClient";
import type { Sent } from "../common/lib/testRoutes";
import { createSetupQueryClient } from "../common/lib/testSetup";
import type { AddAllMissingEnqueued } from "../wire";
import { WhisparrPerformerActions, WhisparrStudioActions } from "./EntityMonitorButton";
import { ACTION_REFLECT_OWNED } from "./monitoringCopy";

// Each answer is a function called at request time, not a promise created ahead of one. A promise
// that settles before anything reads it is reported as unhandled.
type Answer<Given> = () => Given | Promise<Given>;
interface EntityAnswers {
  read: Answer<RouteAnswer<"GET", "entity/studio/1/monitoring">>;
  change: Answer<RouteAnswer<"POST", "entity/studio/1/monitor">>;
  job: Answer<RouteAnswer<"POST", "entity/studio/1/add-all-missing">>;
}

/** What the routes of every mounted entity answer. A test sets the ones it is about. */
export const answers: EntityAnswers = {
  read: () => monitoringView(),
  change: () => monitoringView(),
  job: () => STARTED,
};

const ENTITIES_MOUNTED = [
  "studio/1",
  "studio/42",
  "performer/1",
  "performer/7",
  "performer/42",
] as const;
const CHANGES = ["monitor", "unmonitor", "scope", "search-all-monitored"] as const;
const JOBS = ["reflect-owned", "add-all-missing"] as const;

export const STARTED: Sent<AddAllMissingEnqueued> = {
  jobId: "job-1",
  refusal: "none",
  goneQualityProfile: null,
  libraryPath: null,
};
export const DECLINED: Sent<AddAllMissingEnqueued> = {
  jobId: null,
  refusal: "instanceRefused",
  goneQualityProfile: null,
  libraryPath: null,
};

export function answerEntityRoutes(): void {
  resetHost();
  answers.read = () => monitoringView();
  answers.change = () => monitoringView({ monitored: true, scope: "allScenes" });
  answers.job = () => STARTED;
  for (const entity of ENTITIES_MOUNTED) {
    onRoute("GET", `entity/${entity}/monitoring`, () => answers.read());
    for (const verb of CHANGES) onRoute("POST", `entity/${entity}/${verb}`, () => answers.change());
    for (const verb of JOBS) onRoute("POST", `entity/${entity}/${verb}`, () => answers.job());
  }
}

export function studio(id: number) {
  return withQueryClient(<WhisparrStudioActions studio={{ id }} />, createSetupQueryClient());
}

export function control(): HTMLButtonElement {
  return screen.getByRole<HTMLButtonElement>("button", {
    name: (name) => name.startsWith("Whisparr"),
  });
}

export const MONITOR = "Monitor";
export const UNMONITOR = "Unmonitor";

export const REFUSED =
  "Whisparr refused the change. The reason is in Whisparr's System → Log Files.";
export const NOT_FINISHED = "Cove could not finish the change. Try again.";

// The mark or the spinner, and the tick when the entity is monitored.
export function glyphs(): number {
  return control().querySelectorAll("svg").length;
}

// Whole-class match. A substring check reports an absent class as present: the host's action-row
// string already carries `hover:border-accent`, so a substring test for the monitored border
// passes on the unmonitored control too.
export function hasClass(element: Element, cls: string): boolean {
  return element.classList.contains(cls);
}

export async function answered(): Promise<void> {
  await waitFor(() => {
    expect(control().getAttribute("aria-disabled")).toBeNull();
  });
}

// What each live region states. The regions stay mounted while they have nothing to say. A box reads
// as its heading and its body, joined as the two sentences they are.
export function notices(): string[] {
  return screen
    .queryAllByRole("status")
    .map((region) => {
      const box = within(region).queryByRole("region");
      if (box === null) return region.textContent;
      const heading = within(box).getByRole("heading").textContent;
      const body = within(box).queryByRole("paragraph")?.textContent;
      return body === undefined ? heading : `${heading}. ${body}`;
    })
    .filter((text) => text !== "");
}

// The panel of a problem that can be asked again, which holds no menu.
export function askAgainPanel(): HTMLElement {
  return screen.getByRole("group", { name: "Whisparr: Unknown" });
}

export function noticeRegion(): HTMLElement {
  const region = screen.getAllByRole("status").find((one) => one.textContent !== "");
  if (region === undefined) throw new Error("no region states a sentence");
  return region;
}

export function isUnavailable(row: HTMLElement): boolean {
  return row.getAttribute("aria-disabled") === "true";
}

export async function confirm(
  label: string,
  user: ReturnType<typeof userEvent.setup>,
): Promise<void> {
  await user.click(within(screen.getByRole("dialog")).getByRole("button", { name: label }));
}

export function posted(): string[] {
  return hostCalls.filter((call) => call.method === "POST").map((call) => call.route);
}

export function reads(): number {
  return hostCalls.filter((call) => call.method === "GET" && call.route.endsWith("/monitoring"))
    .length;
}

export async function openMenu(user: ReturnType<typeof userEvent.setup>): Promise<void> {
  await answered();
  await user.click(control());
}

export async function pressReflectOwned(user: ReturnType<typeof userEvent.setup>): Promise<void> {
  await openMenu(user);
  await user.click(screen.getByRole("menuitem", { name: ACTION_REFLECT_OWNED }));
}

export const NEEDS_CONFIGURE =
  "Your Cove account cannot change Whisparr. It needs permission to configure extensions.";

// Cove mounts its studio and performer pages under a key with the id.
export const PAGES = [
  ["studio", (id: number) => <WhisparrStudioActions key={id} studio={{ id }} />],
  ["performer", (id: number) => <WhisparrPerformerActions key={id} performer={{ id }} />],
] as const;
