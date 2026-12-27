import { visit } from "@cove-extensions/e2e/visit";

export class RenamerSettingsPage {
  constructor(page, baseUrl) {
    this.page = page;
    this.baseUrl = baseUrl;
    this.filenameTemplateInput = page.getByRole("textbox", { name: "Filename template" });
    this.presetButtons = page
      .getByText("Presets", { exact: true })
      .locator("..")
      .getByRole("button");
    // Scoped to the default destination's own block: every destination on the panel draws a
    // folder-template input, so the page-wide name is not unique once any rule exists. That block
    // nests inside the "Filename & folder" card and both render a <section>, so the handle is the
    // accessible name only the inner one carries.
    this.folderTemplateInput = page
      .getByRole("region", { name: "Where files go" })
      .getByRole("textbox", { name: "Folder template" });
    this.saveChangesButton = page.getByRole("button", { name: "Save changes" });
    this.unsavedChangesIndicator = page.getByText("Unsaved changes");
    this.renameAllButton = page.getByRole("button", { name: "Rename all files" });
    // Its accept button carries the same name as the button that opens it.
    this.renameAllDialog = page.getByRole("dialog", { name: "Rename all files?" });
    this.renameAllConfirmButton = this.renameAllDialog.getByRole("button", {
      name: "Rename all files",
    });
    // The whole-library run's success banner: a poll target that says the rename job settled, never
    // a correctness proof. Matched on the opening sentence alone, so a spec's own seeding decides
    // nothing about the locator.
    this.renameAllFeedback = page.getByText(/Rename finished\./);
    this.undoLastRenameButton = page.getByRole("button", { name: "Undo last rename" });
    // The in-app (React) confirm modal's accept button - dynamic label ("Undo 1 rename",
    // "Undo 3 renames"), not a native browser dialog.
    this.undoConfirmButton = page.getByRole("button", { name: /^Undo \d+ renames?$/ });
    // The branch that replaces the whole status-line-plus-button row, so it is what a withheld undo
    // control looks like to a user.
    this.noRenameToUndoText = page.getByText("No rename to undo.");
    // Always visible: the switch sits directly under "Run & automation", with no sub-section header
    // to expand first.
    this.autoRenameOnUpdateSwitch = page.getByRole("switch", { name: "Auto-rename on update" });
    this.dryRunButton = page.getByRole("button", { name: "Dry run" });
    this.dryRunDialog = page.getByRole("dialog", { name: "Dry run" });
    // Enabled only once the scan lands with a will-change count.
    this.dryRunRenameButton = this.dryRunDialog.getByRole("button", {
      name: /^Rename \d+ files?$/,
    });
  }

  async goto() {
    await visit(
      this.page,
      `${this.baseUrl}/settings/renamer`,
      this.filenameTemplateInput,
      "The Renamer settings panel",
    );
  }

  async setFilenameTemplate(template) {
    await this.filenameTemplateInput.fill(template);
  }

  async setFolderTemplate(template) {
    await this.folderTemplateInput.fill(template);
  }

  /**
   * One row of the "Per kind" list, by the label the panel shows for that kind ("Videos", "Images",
   * "Audio", "Text documents"). Every row draws the same two buttons, so a row's controls are only
   * unambiguous through the row group that names them.
   */
  kindRow(kindLabel) {
    return this.page.getByRole("group", { name: kindLabel, exact: true });
  }

  /** Gives the kind a folder of its own and fills in its template. Does not save. */
  async setKindFolder(kindLabel, template) {
    const row = this.kindRow(kindLabel);
    const ownFolder = row.getByRole("button", { name: "Own folder" });
    if (await ownFolder.isVisible()) {
      await ownFolder.click();
    }
    await row.getByRole("textbox", { name: `${kindLabel} folder template` }).fill(template);
  }

  /** Stops the kind being renamed at all. Does not save. */
  async excludeKind(kindLabel) {
    await this.kindRow(kindLabel).getByRole("button", { name: "Exclude" }).click();
  }

  /** Renames the kind again, with whatever folder it had before it was excluded. Does not save. */
  async includeKind(kindLabel) {
    await this.kindRow(kindLabel).getByRole("button", { name: "Include" }).click();
  }

  /**
   * Clicks "Rename all files", confirms, and waits for the in-panel success banner. Saves first when
   * the panel is dirty, because the panel disables the button while there are unsaved edits: a whole-library
   * rename runs the saved rules, not the in-flight ones. The banner only says the scan and rename
   * jobs settled; the caller proves disk and DB state itself.
   */
  async renameAll() {
    if (await this.unsavedChangesIndicator.isVisible()) {
      await this.save();
    }
    await this.renameAllButton.click();
    await this.renameAllConfirmButton.click();
    await this.renameAllFeedback.waitFor({ state: "visible", timeout: 60_000 });
  }

  /** Enables the "Auto-rename on update" switch without saving - call save() after. */
  async enableAutoRenameOnUpdate() {
    await this.autoRenameOnUpdateSwitch.waitFor({ state: "visible", timeout: 10_000 });
    const isChecked = await this.autoRenameOnUpdateSwitch.getAttribute("aria-checked");
    if (isChecked !== "true") {
      await this.autoRenameOnUpdateSwitch.click();
    }
  }

  async save() {
    // The panel draws its save bar only while it holds unsaved edits, so the button is absent
    // rather than disabled when there is nothing to save. A click alone takes no timeout of its
    // own, so it would spend the whole test on a control that is never coming.
    await this.saveChangesButton.waitFor({ state: "visible", timeout: 10_000 });
    await this.saveChangesButton.click();
    await this.unsavedChangesIndicator.waitFor({ state: "hidden", timeout: 10_000 });
  }

  /**
   * Leaves the panel holding {@link template}, saved. Reads the field first because a worker's
   * instance is shared: a sibling spec may already have saved this value, and re-entering it
   * produces no edit, no save bar and nothing to save.
   */
  async ensureFilenameTemplate(template) {
    if ((await this.filenameTemplateInput.inputValue()) === template) return;
    await this.setFilenameTemplate(template);
    await this.save();
  }

  /** Opens the Dry run modal and waits for its dialog shell to mount (the scan runs inside it). */
  async openDryRun() {
    await this.dryRunButton.click();
    await this.dryRunDialog.waitFor({ state: "visible", timeout: 10_000 });
  }

  /**
   * The video live-preview card. Each preview card is named after the sample it shows, so this is
   * that sample's card rather than whatever element happens to hold the word.
   */
  liveVideoSampleCard() {
    return this.page.getByRole("group", { name: "Video", exact: true });
  }

  /**
   * Waits until the panel has settled on its "No rename to undo." branch.
   *
   * A caller asserting that the undo control is withheld waits on this sentence, never on the
   * control's absence alone: the section renders a "Checking for a recent rename…" spinner until
   * its /last-batch fetch resolves, and the control is absent throughout that window too, so an
   * immediate absence check passes on a panel that has not yet decided.
   */
  async waitForNoRenameToUndo() {
    await this.noRenameToUndoText.waitFor({ state: "visible", timeout: 30_000 });
  }

  /** Clicks "Undo last rename" and confirms the in-app modal. Throws if the button isn't present. */
  async undoLastRename() {
    await this.undoLastRenameButton.waitFor({ state: "visible", timeout: 10_000 });
    await this.undoLastRenameButton.click();
    await this.undoConfirmButton.waitFor({ state: "visible", timeout: 5_000 });
    await this.undoConfirmButton.click();
    // The undo mutation lands after this click resolves. That read-after-write gap is absorbed by
    // the caller's pollUntil, not here.
  }
}
