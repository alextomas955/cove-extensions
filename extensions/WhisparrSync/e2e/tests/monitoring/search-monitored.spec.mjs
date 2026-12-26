// Whether a real Whisparr takes the search this product asks for. The evidence is the instance's
// own command roster, because the route answers whether or not a command was started.
import { ACTION_SEARCH_ALL_MONITORED } from "../../../src/WhisparrSync.Ui/src/monitoring/monitoringCopy.ts";
import { expect, SPEC_BUDGET_MS, test } from "../../lib/connected-fixture.mjs";
import { monitorStudio } from "../../lib/page-steps.mjs";
import { confirmAction, monitoredMenu } from "../../lib/steps.mjs";
import {
  searching,
  whisparrAcquisitionSurface,
  whisparrActivity,
} from "../../lib/whisparr-instance.mjs";

const GESTURE_BUDGET_MS = 60_000;

test.describe.configure({ timeout: SPEC_BUDGET_MS });

test("the menu asks the instance to search what the entity monitors, and the instance records it", async ({
  page,
  baseUrl,
  connected,
}) => {
  const { instance, studio, studioMonitored } = connected;

  // With neither, the search has nowhere to look and can download nothing.
  expect(await whisparrAcquisitionSurface(instance)).toEqual({ indexers: 0, downloadClients: 0 });

  await monitorStudio(page, baseUrl, studio, studioMonitored);
  const searches = async () => searching((await whisparrActivity(instance)).commandNames);
  expect(await searches(), "a search was on the roster before the press").toEqual([]);

  await monitoredMenu(page)
    .getByRole("menuitem", { name: ACTION_SEARCH_ALL_MONITORED, exact: true })
    .click();
  await confirmAction(page, ACTION_SEARCH_ALL_MONITORED);

  await expect.poll(searches, { timeout: GESTURE_BUDGET_MS }).not.toEqual([]);
});
