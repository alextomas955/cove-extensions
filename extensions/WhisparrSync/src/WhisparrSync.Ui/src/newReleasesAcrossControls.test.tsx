// @vitest-environment jsdom
import { expect, test, vi } from "vitest";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { withQueryClient } from "@cove-extensions/ui-shared/testQueryClient";

import {
  FULL_ACCESS,
  jobStatus,
  missingPage,
  monitoringView,
  SETUP_READY,
  trackResult,
} from "./common/lib/testAnswers";
import { onRoute } from "./common/lib/testHost";
import { createSetupQueryClient } from "./common/lib/testSetup";
import { WhisparrPerformerMissingTab } from "./missing/MissingTab";
import { WhisparrPerformerActions } from "./monitoring/EntityMonitorButton";

vi.mock("@cove/runtime/components", () => import("./missing/testCoveList"));

const NEVER_FINISHED = "Monitor new releases did not finish. The job was cancelled.";

test.each([
  ["runs", "Monitor all scenes", jobStatus("running")],
  ["did not finish", "Monitor all scenes", jobStatus("cancelled", { summary: NEVER_FINISHED })],
  ["runs", "Unmonitor", jobStatus("running")],
] as const)(
  "the tab drops its line about a new releases job that %s once %s is chosen on the page",
  async (_, choice, status) => {
    const user = userEvent.setup();
    const monitoring = "entity/performer/7/monitoring";
    onRoute("GET", "entity/performer/7/missing", missingPage({ refusal: "entityNotInWhisparr" }));
    onRoute("GET", monitoring, monitoringView({ kind: "performer", present: false }));
    onRoute("POST", "entity/performer/7/missing/track", trackResult({ jobId: "job-2" }));
    onRoute("GET", "job-status/job-2", status);
    onRoute("POST", "entity/performer/7/monitor", monitoringView({ kind: "performer" }));
    onRoute("POST", "entity/performer/7/unmonitor", monitoringView({ kind: "performer" }));
    render(
      withQueryClient(
        <>
          <WhisparrPerformerActions performer={{ id: 7 }} />
          <WhisparrPerformerMissingTab entityId={7} />
        </>,
        createSetupQueryClient(SETUP_READY, FULL_ACCESS),
      ),
    );
    const confirm = async (label: string) => {
      await user.click(within(screen.getByRole("dialog")).getByRole("button", { name: label }));
    };
    const line =
      /^(Whisparr reads the scenes of this performer first|Monitor new releases did not)/;

    await user.click(await screen.findByRole("button", { name: "Add to Whisparr…" }));
    await user.click(await screen.findByRole("menuitem", { name: /^Monitor new releases/ }));
    await confirm("Monitor new releases");
    expect(await screen.findByText(line)).toBeDefined();

    await user.click(screen.getByRole("button", { name: /^Whisparr:/ }));
    await user.click(await screen.findByRole("menuitem", { name: choice }));
    if (choice === "Monitor all scenes") await confirm(choice);

    await waitFor(() => expect(screen.queryByText(line)).toBeNull());
  },
);
