import { visit } from "@cove-extensions/e2e/visit";

export class VideoDetailPage {
  constructor(page, baseUrl) {
    this.page = page;
    this.baseUrl = baseUrl;
    this.editTab = page.getByRole("tab", { name: "Edit" });
    this.titleInput = page.getByRole("textbox", { name: "Title" });
    // Exact, because the page also has a "Save for Later" button.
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

  async setTitle(title) {
    await this.titleInput.fill(title);
    const putResponse = this.page.waitForResponse(
      (res) => res.url().includes("/api/videos/") && res.request().method() === "PUT",
    );
    await this.saveButton.click();
    await putResponse;
  }
}
