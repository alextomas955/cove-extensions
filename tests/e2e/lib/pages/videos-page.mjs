// Shared Page Object for Cove's /videos grid. The core is extension-agnostic; "Rename selected" is
// Renamer's own affordance and lives here so a second extension can add its own beside it.
import { expect } from "@cove-extensions/e2e";
import { visit } from "@cove-extensions/e2e/visit";

export class VideosPage {
  constructor(page, baseUrl) {
    this.page = page;
    this.baseUrl = baseUrl;
    this.renameSelectedButton = page.getByRole("button", { name: "Rename selected" });
  }

  /**
   * Opens the grid and waits for its first card. With `search`, it holds only the videos that Cove
   * finds for that text.
   */
  async goto({ search = "" } = {}) {
    await visit(
      this.page,
      `${this.baseUrl}/videos?q=${encodeURIComponent(search)}`,
      this.selectItemButtons.first(),
      "The videos grid",
    );
  }

  /**
   * Locates a video card by its currently-displayed filename. Each card carries a link named "Open
   * video <title>", and Cove falls back to the filename only for a video that has none, so this
   * finds the untitled videos a seed creates and a titled one has to be found by its title instead.
   *
   * `has:` alone can match an ancestor `div` wrapping several cards, which on a worker-shared
   * instance holding other tests' media yields one "Select item" button per card inside it.
   * `.last()` is the innermost matching `div`, which is the card itself.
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

  /**
   * Clicks "Rename selected", accepts the confirm() preview it raises, and returns the text of that
   * preview. The rename then runs as a job, so the caller proves the outcome from the API and disk.
   */
  async renameSelected() {
    const [message] = await Promise.all([
      this.page.waitForEvent("dialog", { timeout: 20_000 }).then(async (dialog) => {
        await dialog.accept();
        return dialog.message();
      }),
      this.renameSelectedButton.click(),
    ]);
    return message;
  }

  /**
   * Every unselected card's "Select item" button, in DOM order. Exposed so a caller can wait for
   * the grid to hold the number of cards it seeded: the contents arrive from a client-side fetch,
   * so a count taken too early is a count of however much had rendered.
   */
  get selectItemButtons() {
    return this.page.getByRole("button", { name: "Select item" });
  }

  /**
   * Selects the first {@link count} grid cards, whatever their accessible names show. Returns the
   * number of cards actually clicked, clamped to what the grid held.
   */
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
