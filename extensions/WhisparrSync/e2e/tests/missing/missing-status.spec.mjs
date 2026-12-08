// What a catalogue page says about the instance, in a real containerized host.
//
// The tab draws the same four words whether the connected instance answered
// and reported nothing, or cannot answer at all. Those are different facts and a reader acts on them
// differently: one clears on a retry and the other never will. The page carries the difference in
// its own fields, and this spec is the evidence that a real host and a real instance produce them.
//
// The refusal is read off the extension's own route through the host, because a pill's four words
// are the same string for two of the cases and the field beside them is what tells them apart. The
// stopped case is also driven in the browser, because what the tab states in place of a grid is only
// observable there.
//
// The scene source is stood in for by a container answering to that source's own name on this
// installation's network, so this spec needs no credential on the machine running it.
//
// The catalogue comes from the connected instance, so the cards below come from what this spec
// seeded into it. The source stub decides only whether the library's identifier resolves to a studio
// the instance can be asked about.
//
// If this spec goes red, read the run log for a container-not-running line before debugging the UI.
// A red end-to-end run in this repository is usually the Cove container dying rather than the page
// under test.
import { randomUUID } from "node:crypto";

import { WHISPARR_CATALOGUE_NOT_READ } from "../../../src/WhisparrSync.Ui/src/common/ui/copy.ts";

import { expect, seedCoveStudio, SPEC_BUDGET_MS, test } from "../../lib/connected-fixture.mjs";
import { extensionRoute, STASHDB_ENDPOINT } from "../../lib/contract.mjs";
import { missingCards, missingTab, visit } from "../../lib/steps.mjs";
import { seedHeldStudio } from "../../lib/whisparr-sync-fixtures.mjs";

/** The sentence the tab states when the instance could not be asked, with its slot filled out. */
const CATALOGUE_NOT_READ_SENTENCE = WHISPARR_CATALOGUE_NOT_READ.split("{entity}")[0];

// A real StashDB studio with a real catalogue. The uuid is what Cove stores as its remote id and
// what the extension subtracts ownership on.
const BRAZZERS_EXXTRA = "39cee498-a9ac-4403-910a-1a0157ad22d8";

const REGION_BUDGET_MS = 90_000;

test.describe.configure({ timeout: SPEC_BUDGET_MS });
test.use({ providers: ["stashdb"] });

/** One page of the catalogue, as the extension's own route answers it. */
async function readMissingPage(api, kind, coveId) {
  const answered = await api.get(extensionRoute(`entity/${kind}/${String(coveId)}/missing`));
  expect(
    answered.status,
    `GET the ${kind} catalogue page answered ${String(answered.status)}: ${String(answered.text).slice(0, 300)}`,
  ).toBe(200);
  return answered.json;
}

test("the two reasons a status is unknown are different answers, in a real host", async ({
  page,
  baseUrl,
  connected,
}) => {
  const { api: coveApi, whisparr } = connected;

  let stopped = false;
  try {
    const { studio } = await seedHeldStudio(coveApi, whisparr, {
      name: `Brazzers Exxtra ${randomUUID().slice(0, 8)}`,
      remoteId: BRAZZERS_EXXTRA,
      sceneCount: 2,
    });

    // A connected instance. The catalogue is read, the instance answers, and the page draws cards
    // rather than stating a reason.
    const connectedPage = await readMissingPage(coveApi, "studio", studio.id);
    expect(
      connectedPage.cards.length,
      "a provider and an instance were both configured, so the catalogue should have answered with cards",
    ).toBeGreaterThan(0);

    // The instance stopped. The instance is where the catalogue comes from, so stopping it leaves
    // no catalogue to draw and no card to carry a status. The page says which of the two happened:
    // the scenes could not be read at all, and a retry could still answer.
    //
    // Asked about a second studio, whose catalogue was never read. The extension holds the last
    // catalogue it read for a minute, so the studio above would still draw its held cards and
    // state only that the exclusions could not be read.
    const unread = await seedCoveStudio(coveApi, {
      name: `Unread Studio ${randomUUID().slice(0, 8)}`,
      remoteIds: [{ endpoint: STASHDB_ENDPOINT, remoteId: randomUUID() }],
    });
    await whisparr.stop();
    stopped = true;

    const unreachable = await readMissingPage(coveApi, "studio", unread.id);
    expect(
      unreachable.refusal,
      `a stopped instance is the transient reason, not the permanent one: ${JSON.stringify(unreachable).slice(0, 300)}`,
    ).toBe("whisparrCatalogueNotRead");
    expect(
      unreachable.cards.length,
      "the instance was stopped, so there is nothing to list its scenes from",
    ).toBe(0);

    // The same fact in the browser: a stated reason in place of a grid, never a blank region.
    await visit(
      page,
      baseUrl,
      `/studio/${String(unread.id)}`,
      missingTab(page),
      "the studio detail page with the instance stopped",
    );
    await missingTab(page).click();
    await expect(
      page.getByText(CATALOGUE_NOT_READ_SENTENCE, { exact: false }),
      "the tab drew neither a grid nor a reason, so the reader is told nothing at all",
    ).toBeVisible({ timeout: REGION_BUDGET_MS });
    await expect(
      missingCards(page),
      "the instance was stopped, so the grid has nothing to draw",
    ).toHaveCount(0);
  } finally {
    // Stopping the instance is part of what this spec drives, and the fixture registered a stop for
    // it too. Withdrawing that one keeps the unwind from reporting a container it cannot find, which
    // would read as a teardown fault on a passing run.
    if (stopped) {
      whisparr.stop = async () => {};
    }
  }
});
