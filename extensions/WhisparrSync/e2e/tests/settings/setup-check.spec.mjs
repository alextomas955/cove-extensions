// The setup check against a live instance whose own settings are changed under it.
//
// Renaming must be off and hard links on, or Whisparr moves or copies the files Cove hands it. Cove
// reads both settings in its setup check, and refuses every request that changes Whisparr until the
// check passes. The fixture starts from an instance that passes every check, and the spec breaks one
// setting at a time, so the check that reads it is the only one that fails.
//
// The sentences are imported from the shipped copy module because here they locate the row, the
// notice and the control. The wire spellings of the reason and the problem code are written out,
// because those are what is asserted.
//
// If this spec goes red, read the run log for a container-not-running line before debugging the
// product. A red end-to-end run in this repository is usually the Cove container dying.
import {
  SCOPE_FUTURE_SCENES,
  SETUP_CHECK_NAME,
  SETUP_FAILURE,
  SETUP_READY,
  SETUP_STATE_LABEL,
  setupIncompleteReason,
  WHISPARR_IN_WHISPARR_NOT_MONITORED,
} from "../../../src/WhisparrSync.Ui/src/common/ui/copy.ts";
import { expect, SPEC_BUDGET_MS, test } from "../../lib/connected-fixture.mjs";
import { extensionRoute } from "../../lib/contract.mjs";
import { monitorStudio, renameOnImport, setHardLinks } from "../../lib/reflect-owned-steps.mjs";
import { checkSetupAgain, visit } from "../../lib/steps.mjs";

const CONTROL_BUDGET_MS = 60_000;

test.describe.configure({ timeout: SPEC_BUDGET_MS });

// Cove needs a metadata server for the instance's source, or that check warns and the checklist
// never reads as every check passed.
test.use({ providers: ["stashdb"] });

/**
 * Where the menu's notice renders relative to the control the host mounted inside its clipped hero.
 *
 * The escape is read as an ascent to the body rather than as a parent check: with the menu open the
 * notice is a flow sibling of the `role="menu"` element inside the one anchored container, so its
 * own parent is that container and the container is the child of the body.
 */
const readNoticeEscape = (page, sentence, controlName) =>
  page.evaluate(
    ([text, name]) => {
      const trigger = Array.from(document.querySelectorAll("button")).find((button) =>
        (button.getAttribute("aria-label") ?? "").startsWith(name),
      );
      const notice = Array.from(document.querySelectorAll('[role="status"]')).find((node) =>
        (node.textContent ?? "").includes(text),
      );
      if (trigger === undefined || notice === undefined) return null;

      const ascent = (node) => {
        const chain = [];
        let root = node;
        while (root.parentElement !== null && root.parentElement !== document.body) {
          root = root.parentElement;
          chain.push(String(root.className).slice(0, 140));
        }
        const classes = String(root.className).split(/\s+/);
        return {
          depthBelowBody: chain.length,
          chain,
          rootClassName: String(root.className).slice(0, 140),
          rootIsAnchoredContainer: ["fixed", "z-50", "w-72"].every((one) => classes.includes(one)),
        };
      };

      const clipping = [];
      let insideAClipper = false;
      for (let node = trigger.parentElement; node !== null; node = node.parentElement) {
        const style = getComputedStyle(node);
        const clips =
          style.overflow === "hidden" ||
          style.overflowX === "hidden" ||
          style.overflowY === "hidden";
        if (!clips) continue;
        clipping.push(String(node.className).slice(0, 140));
        if (node.contains(notice)) insideAClipper = true;
      }

      const rectangle = (node) => {
        const measured = node.getBoundingClientRect();
        return {
          top: Math.round(measured.top),
          bottom: Math.round(measured.bottom),
          left: Math.round(measured.left),
          right: Math.round(measured.right),
        };
      };
      const menu = document.querySelector('[role="menu"]');

      return {
        noticeAscent: ascent(notice),
        triggerAscent: ascent(trigger),
        insideAClipper,
        clipping,
        notice: rectangle(notice),
        menu: menu === null ? null : rectangle(menu),
        menuOverflowY: menu === null ? null : getComputedStyle(menu).overflowY,
        viewport: { width: window.innerWidth, height: window.innerHeight },
      };
    },
    [sentence, controlName],
  );

/**
 * Runs the check again and asserts that only the named check fails, and that its row says so.
 * Asserting the whole non-passed set also proves a setting restored before this reads as passed.
 */
async function expectOnlyFailing(page, baseUrl, kind, reason) {
  const failed = await checkSetupAgain(page, baseUrl);
  expect(
    failed.items.filter((item) => item.state !== "passed"),
    `with ${kind} broken, the fresh check read ${JSON.stringify(failed)}`,
  ).toEqual([expect.objectContaining({ kind, state: "failed", reason })]);
  expect(failed.ready).toBe(false);

  const row = page.getByRole("listitem").filter({ hasText: SETUP_CHECK_NAME[kind] });
  await expect(row, `the checklist shows no single row for ${kind}`).toHaveCount(1);
  await expect(row).toContainText(SETUP_STATE_LABEL.failed);
  await expect(
    row,
    "the failed row does not say what to change in Whisparr, so a reader cannot fix it",
  ).toContainText(SETUP_FAILURE[reason]);
  return row;
}

test("renaming on or hard links off in Whisparr each fail only their own check, Cove refuses to change Whisparr, and restoring both passes", async ({
  page,
  baseUrl,
  connected,
}) => {
  const { api, instance, studio, studioMonitored } = connected;

  // ---- Renaming is broken. Its sentence is the longer of the two, so the notice bound below is
  // measured against the longer notice. ----
  await renameOnImport(instance, true);
  await expectOnlyFailing(page, baseUrl, "renaming", "renamingOn");
  const blockSentence = setupIncompleteReason("renaming");

  // The server refuses on its own, whatever the page offers.
  const refused = await api.post(extensionRoute(`entity/studio/${String(studio.id)}/monitor`), {
    scope: null,
  });
  expect(
    { status: refused.status, code: refused.json?.code ?? null },
    `monitoring the studio with renaming on answered ${refused.text.slice(0, 300)}`,
  ).toEqual({ status: 409, code: "SETUP_INCOMPLETE" });
  expect(
    await studioMonitored(),
    "the refused request still monitored the studio in Whisparr",
  ).toBe(false);

  // The control that would change Whisparr is disabled and says why.
  const control = page
    .getByRole("button", { name: new RegExp(`^${WHISPARR_IN_WHISPARR_NOT_MONITORED}`) })
    .first();
  await visit(page, baseUrl, `/studio/${String(studio.id)}`, control, "the studio detail page");
  await control.click();
  const menu = page.getByRole("menu", { name: WHISPARR_IN_WHISPARR_NOT_MONITORED });
  await expect(menu, "the control opened no menu").toBeVisible({ timeout: CONTROL_BUDGET_MS });
  // A disabled row is named for its label followed by the reason.
  const monitorRow = menu.getByRole("menuitemradio", {
    name: new RegExp(`^${SCOPE_FUTURE_SCENES}`),
  });
  await expect(monitorRow, "the monitor row is pressable while a setup check fails").toBeDisabled();
  await expect(monitorRow).toHaveAttribute("title", `${SCOPE_FUTURE_SCENES}, ${blockSentence}`);
  await expect(
    page.getByRole("status").filter({ hasText: blockSentence }),
    "the open menu states no reason, so a reader sees dead rows and not why",
  ).toBeVisible();

  // The notice renders through a portal because the host clips its entity hero. Whether the
  // escape works is the hero's own geometry, which only a rendered page has.
  const escape = await readNoticeEscape(page, blockSentence, WHISPARR_IN_WHISPARR_NOT_MONITORED);
  expect(escape, "neither the control nor its notice could be found in the page").not.toBeNull();
  expect(
    escape.clipping.length,
    "the host's entity hero has no clipping ancestor above the control on this image, so the portal guards against nothing",
  ).toBeGreaterThan(0);
  expect(
    escape.insideAClipper,
    `the notice renders inside a clipping ancestor of the control (${JSON.stringify(escape.clipping)})`,
  ).toBe(false);
  expect(
    escape.noticeAscent,
    "the notice does not reach the body through the anchored container it shares with the menu",
  ).toMatchObject({ depthBelowBody: 1, rootIsAnchoredContainer: true });
  // The same ascent applied to the control, which the host mounts inside its hero. A check that
  // reported an escape for every node would report one here too.
  expect(escape.triggerAscent.depthBelowBody).toBeGreaterThan(1);
  expect(
    escape.notice.top >= 0 &&
      escape.notice.left >= 0 &&
      escape.notice.bottom <= escape.viewport.height &&
      escape.notice.right <= escape.viewport.width,
    `the notice is drawn at ${JSON.stringify(escape.notice)} in a ${JSON.stringify(escape.viewport)} viewport, so part of it is off screen. The menu: ${JSON.stringify(escape.menu)}`,
  ).toBe(true);
  expect(
    escape.menu.top >= 0 && escape.menu.bottom <= escape.viewport.height,
    `the menu is drawn at ${JSON.stringify(escape.menu)} in a ${JSON.stringify(escape.viewport)} viewport`,
  ).toBe(true);
  expect(escape.menuOverflowY, "a row past the menu's bound cannot be scrolled to").toBe("auto");

  // ---- Renaming is restored and hard links are broken. ----
  await renameOnImport(instance, false);
  await setHardLinks(instance, false);
  const row = await expectOnlyFailing(page, baseUrl, "hardLinks", "hardLinksOff");

  // ---- Hard links are restored, and Check again makes it ready. ----
  await setHardLinks(instance, true);
  const passed = await checkSetupAgain(page, baseUrl);
  expect(
    passed.ready,
    `after restoring both settings the check read ${JSON.stringify(passed)}`,
  ).toBe(true);
  await expect(page.getByText(SETUP_READY, { exact: true })).toBeVisible({
    timeout: CONTROL_BUDGET_MS,
  });
  await expect(row).toContainText(SETUP_STATE_LABEL.passed);
  await expect(row).not.toContainText(SETUP_FAILURE.hardLinksOff);

  // The same control now changes Whisparr.
  await monitorStudio(page, baseUrl, studio, studioMonitored);
});
