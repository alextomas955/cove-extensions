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
    // Each destination on the panel has a folder template, so the search is limited to the named region.
    this.folderTemplateInput = page
      .getByRole("region", { name: "Where files go" })
      .getByRole("textbox", { name: "Folder template" });
    this.saveChangesButton = page.getByRole("button", { name: "Save changes" });
    this.unsavedChangesIndicator = page.getByText("Unsaved changes");
    this.renameAllButton = page.getByRole("button", { name: "Rename all files" });
    this.renameAllDialog = page.getByRole("dialog", { name: "Rename all files?" });
    this.renameAllConfirmButton = this.renameAllDialog.getByRole("button", {
      name: "Rename all files",
    });
    // Shows that the run ended, not that it was correct.
    this.renameAllFeedback = page.getByText(/Rename finished\./);
    // The message about a rename has a link to this section with the same name.
    this.undoLastRenameButton = page
      .locator("#rename-undo-section")
      .getByRole("button", { name: "Undo last rename" });
    // The button in the dialog, whose text holds the count.
    this.undoConfirmButton = page.getByRole("button", { name: /^Undo \d+ renames?$/ });
    // Shown in place of the undo button.
    this.noRenameToUndoText = page.getByText("No rename to undo.");
    this.autoRenameOnUpdateSwitch = page.getByRole("switch", { name: "Auto-rename on update" });
    this.dryRunButton = page.getByRole("button", { name: "Dry run" });
    this.dryRunDialog = page.getByRole("dialog", { name: "Dry run" });
    // Enabled only after the scan has found a file to rename.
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

  /** The row of a kind. Every row has the same two buttons. */
  kindRow(kindLabel) {
    return this.page.getByRole("group", { name: kindLabel, exact: true });
  }

  /** Does not save. */
  async setKindFolder(kindLabel, template) {
    const row = this.kindRow(kindLabel);
    const ownFolder = row.getByRole("button", { name: "Own folder" });
    if (await ownFolder.isVisible()) {
      await ownFolder.click();
    }
    await row.getByRole("textbox", { name: `${kindLabel} folder template` }).fill(template);
  }

  /** Does not save. */
  async excludeKind(kindLabel) {
    await this.kindRow(kindLabel).getByRole("button", { name: "Exclude" }).click();
  }

  /** Does not save. */
  async includeKind(kindLabel) {
    await this.kindRow(kindLabel).getByRole("button", { name: "Include" }).click();
  }

  /** Saves first when there are unsaved edits, because the panel disables the button while there are. */
  async renameAll() {
    if (await this.unsavedChangesIndicator.isVisible()) {
      await this.save();
    }
    await this.renameAllButton.click();
    await this.renameAllConfirmButton.click();
    await this.renameAllFeedback.waitFor({ state: "visible", timeout: 60_000 });
  }

  /** Does not save. */
  async enableAutoRenameOnUpdate() {
    await this.autoRenameOnUpdateSwitch.waitFor({ state: "visible", timeout: 10_000 });
    const isChecked = await this.autoRenameOnUpdateSwitch.getAttribute("aria-checked");
    if (isChecked !== "true") {
      await this.autoRenameOnUpdateSwitch.click();
    }
  }

  async save() {
    // The save bar is there only while there are unsaved edits. A click alone would wait for the whole test.
    await this.saveChangesButton.waitFor({ state: "visible", timeout: 10_000 });
    await this.saveChangesButton.click();
    await this.unsavedChangesIndicator.waitFor({ state: "hidden", timeout: 10_000 });
  }

  /** Another test on this Cove can have saved the same value, and typing it again gives nothing to save. */
  async ensureFilenameTemplate(template) {
    if ((await this.filenameTemplateInput.inputValue()) === template) return;
    await this.setFilenameTemplate(template);
    await this.save();
  }

  async openDryRun() {
    await this.dryRunButton.click();
    await this.dryRunDialog.waitFor({ state: "visible", timeout: 10_000 });
  }

  liveVideoSampleCard() {
    return this.page.getByRole("figure", { name: "Video", exact: true });
  }

  /**
   * Wait for this text, not for a missing undo button. The button is also missing while the panel still
   * loads.
   */
  async waitForNoRenameToUndo() {
    await this.noRenameToUndoText.waitFor({ state: "visible", timeout: 30_000 });
  }

  async undoLastRename() {
    await this.undoLastRenameButton.waitFor({ state: "visible", timeout: 10_000 });
    await this.undoLastRenameButton.click();
    await this.undoConfirmButton.waitFor({ state: "visible", timeout: 5_000 });
    await this.undoConfirmButton.click();
    // The change can be visible in the API a moment later, so the caller polls.
  }
}
