import { expect, type Page } from "@playwright/test";
import { connect } from "./helpers";

/** Drives the flow editor the way a user would: palette clicks, handle drags and the config panel. */
export class FlowBuilder {
  constructor(
    private page: Page,
    readonly flowId: string,
  ) {}

  /** Creates a flow, first deleting earlier ones with the same name so reruns on one stack stay independent. */
  static async create(page: Page, name: string) {
    const existing = (await (await page.request.get("/api/v1/flows")).json()) as { id: string; name: string }[];
    for (const old of existing.filter((f) => f.name === name)) await page.request.delete(`/api/v1/flows/${old.id}`);
    await page.goto("/flows");
    await page.getByRole("button", { name: "New flow" }).click();
    await expect(page).toHaveURL(/\/flows\/[0-9a-f-]+$/);
    await page.getByLabel("Flow name").fill(name);
    return new FlowBuilder(page, page.url().split("/").pop()!);
  }

  /** Adds a node from the palette. Ids are predictable: `<last type segment><n>`, e.g. `http1`. */
  async add(type: string) {
    await this.page.getByTestId(`palette-${type}`).click();
    return this;
  }

  async fit() {
    await this.page.getByRole("button", { name: "Fit View" }).click();
  }

  async connect(from: string, to: string, port = "main") {
    const edges = this.page.locator(".react-flow__edge");
    const before = await edges.count();
    await connect(this.page, from, to, port);
    await expect(edges).toHaveCount(before + 1);
  }

  async select(nodeId: string) {
    await this.page.getByTestId(`node-${nodeId}`).click();
    await expect(this.page.getByTestId("config-panel")).toContainText(`id: ${nodeId}`);
  }

  /** Sets parameters by field label. Enum fields are selects; everything else is typed. */
  async params(nodeId: string, values: Record<string, string>) {
    await this.select(nodeId);
    const panel = this.page.getByTestId("config-panel");
    for (const [label, value] of Object.entries(values)) {
      const field = panel.getByLabel(label, { exact: true });
      const kind = await field.evaluate((e) => (e instanceof HTMLInputElement && e.type === "checkbox" ? "checkbox" : e.tagName));
      if (kind === "SELECT") await field.selectOption(value);
      else if (kind === "checkbox") await field.setChecked(value === "true");
      else await field.fill(value);
    }
  }

  /** `option` is the credential's label in the picker: `<name> (<type>)`. */
  async credential(nodeId: string, option: string) {
    await this.select(nodeId);
    await this.page.getByTestId("config-panel").getByLabel("Credential").selectOption({ label: option });
  }

  async saveAndPublish() {
    await this.page.getByRole("button", { name: "Save draft" }).click();
    await expect(this.page.getByTestId("save-state")).not.toHaveText("Unsaved changes");
    await this.page.getByRole("button", { name: "Publish" }).click();
    await expect(this.page.getByText(/Published version \d+/)).toBeVisible();
  }

  async activate() {
    await this.page.goto("/flows");
    const row = this.page.getByTestId("flow-row").filter({ has: this.page.locator(`a[href="/flows/${this.flowId}"]`) });
    await row.getByRole("button", { name: "Activate" }).click();
    await expect(row).toContainText("Active");
  }
}
