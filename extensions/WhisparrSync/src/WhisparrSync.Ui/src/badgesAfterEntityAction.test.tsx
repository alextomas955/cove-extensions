// @vitest-environment jsdom
import { afterEach, beforeEach, expect, test } from "vitest";
import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

import { jobStatus, libraryStatus, monitoringView } from "./common/lib/testAnswers";
import { callsTo, onRoute } from "./common/lib/testHost";
import { withQueryClient } from "@cove-extensions/ui-shared/testQueryClient";
import { createSetupQueryClient } from "./common/lib/testSetup";
import { STATE_MONITORED, STATE_NOT_ADDED } from "./common/ui/copy";
import { WhisparrVideoCardBadge } from "./library/CardStatusBadge";
import { libraryStatusOn, toggleLibraryStatus } from "./library/libraryToggleStore";
import { WhisparrStudioActions } from "./monitoring/EntityMonitorButton";
import { answerEntityRoutes, answers, pressLinkFiles } from "./monitoring/testMonitorControl";
import type { FollowedJob } from "./common/lib/run";
import type { WhisparrEntityState } from "./wire";

const STATUS = "library/video/status";

function answerBadges(state: WhisparrEntityState): void {
  onRoute(
    "POST",
    STATUS,
    libraryStatus({ kind: "video", rows: [{ coveId: 5, reading: { state, inLibrary: null } }] }),
  );
}

beforeEach(() => {
  answerEntityRoutes();
  if (!libraryStatusOn()) toggleLibraryStatus();
});

afterEach(() => {
  if (libraryStatusOn()) toggleLibraryStatus();
});

// Cove lists a studio's videos under the control on the same page, and neither mounts again.
test("the video badges under a studio's control are read again after an action and after its job", async () => {
  answers.read = () => monitoringView({ monitored: true });
  const ended = Promise.withResolvers<FollowedJob>();
  onRoute("GET", "/api/jobs/job-1", () => ended.promise);
  answerBadges("notAdded");
  render(
    withQueryClient(
      <>
        <WhisparrStudioActions studio={{ id: 1 }} />
        <WhisparrVideoCardBadge video={{ id: 5 }} />
      </>,
      createSetupQueryClient(),
    ),
  );
  expect(await screen.findByText(STATE_NOT_ADDED)).toBeDefined();

  await pressLinkFiles(userEvent.setup());
  await waitFor(() => expect(callsTo("POST", STATUS)).toHaveLength(2));
  expect(await screen.findByText(STATE_NOT_ADDED)).toBeDefined();

  answerBadges("monitored");
  ended.resolve(jobStatus("completed"));
  expect(await screen.findByText(STATE_MONITORED)).toBeDefined();
  expect(callsTo("POST", STATUS)).toHaveLength(3);
});
