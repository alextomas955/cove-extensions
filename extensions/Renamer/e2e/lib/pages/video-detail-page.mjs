import { visit } from "@cove-extensions/e2e/visit";

// Page Object for a video's detail page and its "Edit" tab, which is how a user changes an item's
// metadata through the UI.
export class VideoDetailPage {
  constructor(page, baseUrl) {
    this.page = page;
    this.baseUrl = baseUrl;
    this.editTab = page.getByRole("tab", { name: "Edit" });
    this.titleInput = page.getByRole("textbox", { name: "Title" });
    // Exact, because the page also carries a "Save for Later" button.
    this.saveButton = page.getByRole("button", { name: "Save", exact: true });
  }

  async goto(videoId) {
    await visit(
      this.page,
      `${this.baseUrl}/video/${videoId}`,
      this.editTab,
      "The video detail page",
    );
  }

  async openEditTab() {
    await this.editTab.click();
    await this.titleInput.waitFor({ state: "visible", timeout: 10_000 });
  }

  /** Sets the item's title through the Edit tab's own form and waits for the host's write. */
  async setTitle(title) {
    await this.titleInput.fill(title);
    const putResponse = this.page.waitForResponse(
      (res) => res.url().includes("/api/videos/") && res.request().method() === "PUT",
    );
    await this.saveButton.click();
    await putResponse;
  }
}
