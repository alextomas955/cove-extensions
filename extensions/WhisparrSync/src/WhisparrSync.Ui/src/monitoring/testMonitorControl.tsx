/** The Whisparr control of a studio or performer page over scripted answers. */
import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { expect } from "vitest";

import { hostCalls, onRoute, type RouteAnswer } from "../common/lib/testHost";
import { monitoringView, qualityProfiles, refusal, SCENE_COUNT } from "../common/lib/testAnswers";
import { withQueryClient } from "@cove-extensions/ui-shared/testQueryClient";
import { createSetupQueryClient } from "../common/lib/testSetup";
import { drawnLogo } from "../common/ui/testLogo";
import type { AddMyScenesEnqueued } from "../wire";
import { WhisparrPerformerActions, WhisparrStudioActions } from "./EntityMonitorButton";
import { ACTION_LINK_MY_FILES } from "./monitoringCopy";

// Called at request time. A promise that settles before anything reads it is reported as unhandled.
type Answer<Given> = () => Given | Promise<Given>;
interface EntityAnswers {
  read: Answer<RouteAnswer<"GET", "entity/studio/1/monitoring">>;
  change: Answer<RouteAnswer<"POST", "entity/studio/1/monitor">>;
  job: Answer<RouteAnswer<"POST", "entity/studio/1/add-my-scenes">>;
  profiles: Answer<RouteAnswer<"GET", "adding/quality-profiles">>;
}

export const answers: EntityAnswers = {
  read: () => monitoringView(),
  change: () => monitoringView(),
  job: () => STARTED,
  profiles: () => qualityProfiles(),
};

const ENTITIES_MOUNTED = [
  "studio/1",
  "studio/42",
  "performer/1",
  "performer/7",
  "performer/42",
] as const;
const CHANGES = ["monitor", "unmonitor", "search-all-monitored"] as const;

export const STARTED: AddMyScenesEnqueued = {
  jobId: "job-1",
  refusal: refusal("none"),
};
export const DECLINED: AddMyScenesEnqueued = {
  jobId: null,
  refusal: refusal("instanceRefused"),
};

export function answerEntityRoutes(): void {
  answers.read = () => monitoringView();
  answers.change = () => monitoringView({ monitored: true, scope: "allScenes" });
  answers.job = () => STARTED;
  answers.profiles = () => qualityProfiles();
  onRoute("GET", "adding/quality-profiles", () => answers.profiles());
  for (const kind of ["studio", "performer"] as const) {
    onRoute("POST", `entity/${kind}/scene-count`, SCENE_COUNT);
  }
  for (const entity of ENTITIES_MOUNTED) {
    onRoute("GET", `entity/${entity}/monitoring`, () => answers.read());
    for (const verb of CHANGES) onRoute("POST", `entity/${entity}/${verb}`, () => answers.change());
    onRoute("POST", `entity/${entity}/add-my-scenes`, () => answers.job());
    onRoute("POST", `entity/${entity}/link-files`, async () => {
      const started = await answers.job();
      return "refusal" in started ? { ...started, refusal: started.refusal.kind } : started;
    });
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

export const UNMONITOR = "Unmonitor";

export const REFUSED =
  "Whisparr refused the change. The reason is in Whisparr's System → Log Files.";
export const NOT_FINISHED = "Cove could not finish the change. Try again.";

/** Which logo the button draws, and whether it has the bookmark of a monitored entity. */
export function drawn(): string {
  const logo = drawnLogo(control());
  return control().querySelector(".lucide-bookmark") === null ? logo : `${logo} with bookmark`;
}

export async function answered(): Promise<void> {
  await waitFor(() => expect(control().getAttribute("aria-disabled")).toBeNull());
}

// The regions stay mounted while they have nothing to say.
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

/** What was sent to change something. The count in a question only reads. */
export function posted(): string[] {
  return hostCalls
    .filter((call) => call.method === "POST" && !call.route.endsWith("/scene-count"))
    .map((call) => call.route);
}

export function reads(): number {
  return hostCalls.filter((call) => call.method === "GET" && call.route.endsWith("/monitoring"))
    .length;
}

export async function openMenu(user: ReturnType<typeof userEvent.setup>): Promise<void> {
  await answered();
  await user.click(control());
}

export async function pressLinkFiles(user: ReturnType<typeof userEvent.setup>): Promise<void> {
  await openMenu(user);
  await user.click(screen.getByRole("menuitem", { name: ACTION_LINK_MY_FILES }));
}

export const NEEDS_USE =
  "Your Cove account cannot change Whisparr. It needs permission to use Whisparr Sync.";

// Cove mounts these pages under a key with the id.
export const PAGES = [
  ["studio", (id: number) => <WhisparrStudioActions key={id} studio={{ id }} />],
  ["performer", (id: number) => <WhisparrPerformerActions key={id} performer={{ id }} />],
] as const;
