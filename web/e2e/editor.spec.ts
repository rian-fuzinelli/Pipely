import { expect, test } from "@playwright/test";
import { admin, connect, ensureAdmin, login, viewer } from "./helpers";

test.describe.configure({ mode: "serial" });

test.beforeAll(async ({ request }) => {
  await ensureAdmin(request);
  const users = await (await request.get("/api/v1/users")).json();
  if (!users.some((u: { email: string }) => u.email === viewer.email)) {
    expect((await request.post("/api/v1/users", { data: { ...viewer, role: "Viewer" } })).ok()).toBeTruthy();
  }
});

test("admin builds, publishes and runs a three-node flow live", async ({ page }) => {
  await login(page, admin);

  await page.getByRole("button", { name: "New flow" }).click();
  await expect(page).toHaveURL(/\/flows\/[0-9a-f-]+$/);
  await page.getByLabel("Flow name").fill("E2E three nodes");

  // Drop three nodes from the palette, then wire them up.
  await page.getByTestId("palette-trigger.manual").click();
  await page.getByTestId("palette-logic.set").click();
  await page.getByTestId("palette-logic.set").click();
  await page.getByRole("button", { name: "Fit View" }).click();

  await connect(page, "manual1", "set1");
  await connect(page, "set1", "set2");
  await expect(page.locator(".react-flow__edge")).toHaveCount(2);

  for (const [id, field] of [["set1", "a"], ["set2", "b"]]) {
    await page.getByTestId(`node-${id}`).click();
    await page.getByLabel("Fields", { exact: true }).fill(`[{"name":"${field}","value":1}]`);
  }

  // An invalid node blocks publishing and is highlighted on the canvas.
  await page.getByTestId("node-set1").click();
  await page.getByLabel("Retries").fill("9");
  await page.getByRole("button", { name: "Publish" }).click();
  await expect(page.getByText("The flow has errors")).toBeVisible();
  await expect(page.getByTestId("node-set1")).toContainText("Retry attempts must be between 0 and 5");
  await page.getByLabel("Retries").fill("0");
  await page.getByRole("button", { name: "Save draft" }).click();
  await expect(page.getByTestId("save-state")).not.toHaveText("Unsaved changes");

  await page.getByRole("button", { name: "Publish" }).click();
  await expect(page.getByText(/Published version \d+/)).toBeVisible();

  await page.getByRole("button", { name: "Run" }).click();
  for (const id of ["manual1", "set1", "set2"]) {
    await expect(page.getByTestId(`node-${id}`)).toHaveAttribute("data-status", "Succeeded");
  }

  // Parameters persisted: reload and check the Set node still has its fields.
  await page.reload();
  await page.getByTestId("node-set2").click();
  await expect(page.getByLabel("Fields", { exact: true })).toHaveValue(/"name": "b"/);
});

test("history lists the run and its detail shows node output", async ({ page }) => {
  await login(page, admin);
  await page.getByRole("link", { name: "Executions" }).click();
  await page.getByTestId("execution-row").first().getByRole("link").first().click();
  await expect(page.getByTestId("execution-status")).toContainText("Succeeded");
  await page.getByRole("button", { name: /set2/ }).click();
  await expect(page.getByText('"b": 1')).toBeVisible();
});

test("a failed execution can be retried from the failure", async ({ page, request }) => {
  await ensureAdmin(request);
  const flow = await (await request.post("/api/v1/flows", { data: { name: "E2E failing", tags: ["e2e"] } })).json();
  const definition = {
    nodes: [
      { id: "manual1", type: "trigger.manual", name: "Manual", typeVersion: 1, position: { x: 0, y: 0 } },
      { id: "http1", type: "action.http", name: "HTTP", typeVersion: 1, position: { x: 250, y: 0 }, parameters: { method: "GET", url: "http://127.0.0.1:1/nope" } },
    ],
    edges: [{ from: "manual1", fromPort: "main", to: "http1", toPort: "main" }],
  };
  expect((await request.put(`/api/v1/flows/${flow.id}`, { data: { name: flow.name, tags: ["e2e"], definition } })).ok()).toBeTruthy();
  expect((await request.post(`/api/v1/flows/${flow.id}/publish`)).ok()).toBeTruthy();
  const run = await (await request.post(`/api/v1/flows/${flow.id}/run`, { data: { items: [] } })).json();

  await login(page, admin);
  await page.goto(`/executions/${run.id}`);
  await expect(page.getByTestId("execution-status")).toContainText("Failed");
  await page.getByRole("button", { name: "Retry from failure" }).click();
  await expect(page.getByText("Retry of")).toBeVisible();
  await expect(page.getByRole("link", { name: run.id.slice(0, 8) })).toBeVisible();
});

test("viewer sees flows but no editing controls", async ({ page }) => {
  await login(page, viewer);
  await expect(page.getByTestId("role")).toHaveText("Viewer");
  await expect(page.getByTestId("flow-row").first()).toBeVisible();
  await expect(page.getByRole("button", { name: "New flow" })).toHaveCount(0);
  await expect(page.getByRole("button", { name: "Rename" })).toHaveCount(0);
  await expect(page.getByRole("link", { name: "Users" })).toHaveCount(0);

  await page.getByTestId("flow-row").first().getByRole("link").click();
  await expect(page.getByRole("button", { name: "Publish" })).toHaveCount(0);
  await expect(page.getByTestId("palette-logic.set")).toHaveCount(0);
});

test("admin screens load and settings persist", async ({ page }) => {
  await login(page, admin);

  await page.getByRole("link", { name: "Credentials" }).click();
  await page.getByRole("button", { name: "New credential" }).click();
  await page.getByLabel("Name", { exact: true }).fill("E2E token");
  await page.getByLabel("Token", { exact: true }).fill("secret-value");
  await page.getByRole("button", { name: "Save" }).click();
  await expect(page.getByTestId("credential-row").filter({ hasText: "E2E token" })).toBeVisible();
  await expect(page.getByText("secret-value")).toHaveCount(0);

  await page.getByRole("link", { name: "Schedules" }).click();
  await expect(page.getByRole("heading", { name: "Schedules" })).toBeVisible();

  await page.getByRole("link", { name: "Users" }).click();
  await expect(page.getByTestId("user-row").filter({ hasText: viewer.email })).toBeVisible();

  await page.getByRole("link", { name: "Settings" }).click();
  const days = page.getByLabel(/History retention/);
  await days.fill("45");
  await page.getByRole("button", { name: "Save" }).click();
  await expect(page.getByText("Saved.")).toBeVisible();
  await page.reload();
  await expect(page.getByLabel(/History retention/)).toHaveValue("45");
});
