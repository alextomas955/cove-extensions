import { expect } from "@cove-extensions/e2e";
import { visit } from "@cove-extensions/e2e/visit";

export class VideosPage {
  constructor(page, baseUrl) {
    this.page = page;
    this.baseUrl = baseUrl;
    this.renameSelectedButton = page.getByRole("button", { name: "Rename selected" });
  }

  async goto({ search = "" } = {}) {
    await visit(
      this.page,
      `${this.baseUrl}/videos?q=${encodeURIComponent(search)}`,
      this.selectItemButtons.first(),
      "The videos grid",
    );
  }

  /**
   * Finds an untitled video. Cove shows the filename only when there is no title. `has` also matches the
   * elements around several cards, and `last` is the card itself.
   */
  cardByFilename(filename) {
    return this.page
      .locator("div", { has: this.page.getByRole("link", { name: `Open video ${filename}` }) })
      .last();
  }

  async selectCard(filename) {
    const card = this.cardByFilename(filename);
    await card.scrollIntoViewIfNeeded();
    const selectButton = card.getByRole("button", { name: /^(Select|Deselect) item$/ });
    await expect(selectButton).toHaveCount(1);
    await selectButton.click();
  }

  async openRenameDialog() {
    await this.renameSelectedButton.click();
    const dialog = this.page.getByRole("dialog", { name: /^Rename / });
    await expect(dialog).toBeVisible({ timeout: 20_000 });
    return dialog;
  }

  /** Confirms the dialog and returns its text. The rename then runs as a job. */
  async renameSelected() {
    const dialog = await this.openRenameDialog();
    const text = await dialog.innerText();
    await dialog.getByRole("button", { name: "Rename", exact: true }).click();
    return text;
  }

  get selectItemButtons() {
    return this.page.getByRole("button", { name: "Select item" });
  }

  /** Returns how many it selected, which is less than `count` when the grid holds fewer cards. */
  async selectFirstCards(count = 1) {
    const selectButtons = this.selectItemButtons;
    await expect(selectButtons.first()).toBeVisible({ timeout: 15_000 });
    const available = await selectButtons.count();
    const n = Math.min(count, available);
    for (let i = 0; i < n; i++) {
      await selectButtons.nth(i).click();
    }
    return n;
  }
}
