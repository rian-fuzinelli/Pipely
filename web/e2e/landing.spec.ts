import { expect, test, type Page } from "@playwright/test";

const result = (page: Page) => page.getByTestId("playground-result");
const tab = (page: Page, name: string) => page.getByRole("tablist", { name: "Playground examples" }).getByRole("tab", { name });
const editor = (page: Page) => page.locator("#playground textarea");

test.beforeEach(async ({ page }) => {
  await page.goto("./");
});

test("the hero says what Pipely is and links to the playground", async ({ page }) => {
  await expect(page.getByRole("heading", { level: 1 })).toContainText("Every chore runs through a pipe.");
  await page.getByRole("link", { name: "Try the engine below" }).click();
  await expect(page).toHaveURL(/#playground$/);
});

test("each example runs on arrival and routes items to the right outlet", async ({ page }) => {
  const expected: Record<string, [string, string]> = {
    "Sort incoming files": ['"kb": 2840', "notes.txt"],
    "Write a message": ['"total": 149.7', '"message": "Grace ordered 1 × PL-010"'],
    "Read earlier nodes": ['"batchStart": 4182', '"assignee": null'],
  };

  for (const [name, [inTrue, anywhere]] of Object.entries(expected)) {
    await tab(page, name).click();
    await expect(result(page)).toContainText(anywhere);
    await expect(result(page).locator("section").first()).toContainText(inTrue);
  }
});

test("editing the If condition changes the routing, and Restore brings the example back", async ({ page }) => {
  const restore = page.getByRole("button", { name: "Restore", exact: true });
  await expect(result(page).locator("section").first()).toContainText("(2)");
  await expect(restore).toBeDisabled();

  await page.getByRole("button", { name: /^If/ }).click();
  await editor(page).fill('{ "condition": "{{ $json.kb > 1000000 }}" }');
  await page.getByRole("button", { name: "Run", exact: true }).click();

  await expect(result(page).locator("section").first()).toContainText("(0)");
  await expect(result(page).locator("section").nth(1)).toContainText("(3)");
  await expect(restore).toBeEnabled();

  await restore.click();
  await expect(editor(page)).toHaveValue(/kb > 100/);
  await expect(restore).toBeDisabled();
});

test("errors name the node and the problem", async ({ page }) => {
  await page.getByRole("button", { name: /^Items/ }).click();
  await editor(page).fill("[{ oops");
  await page.getByRole("button", { name: "Run", exact: true }).click();
  await expect(result(page).getByRole("alert")).toContainText("Items is not valid JSON");

  await page.getByRole("button", { name: "Restore", exact: true }).click();
  await page.getByRole("button", { name: /^If/ }).click();
  await editor(page).fill('{ "condition": "{{ $json.size }}" }');
  await page.getByRole("button", { name: "Run", exact: true }).click();
  await expect(result(page).getByRole("alert")).toContainText("If failed");
  await expect(result(page).getByRole("alert")).toContainText("Parameter 'condition' must be true or false.");
});

test("an endless expression is stopped after 1 s", async ({ page }) => {
  await page.getByRole("button", { name: /^Set/ }).click();
  await editor(page).fill('{ "fields": [{ "name": "x", "value": "{{ (() => { while (true) {} })() }}" }] }');
  await page.getByRole("button", { name: "Run", exact: true }).click();
  await expect(result(page).getByRole("alert")).toContainText("ran longer than 1 s", { timeout: 5000 });
});

test("tabs move with the arrow keys", async ({ page }) => {
  await tab(page, "Sort incoming files").focus();
  await page.keyboard.press("ArrowRight");
  await expect(tab(page, "Write a message")).toHaveAttribute("aria-selected", "true");
  await expect(tab(page, "Write a message")).toBeFocused();
});

test("the expression field resolves as you type", async ({ page }) => {
  const field = page.getByLabel("Message", { exact: true });
  await field.fill("{{ $json.size * 2 }}");
  await expect(page.getByTestId("expression-result")).toHaveText("→ 364800");
  await field.fill("{{ $json. }}");
  await expect(page.getByTestId("expression-result")).toContainText("failed");
});

test("commands can be copied", async ({ page, context }) => {
  await context.grantPermissions(["clipboard-read", "clipboard-write"]);
  const block = page.locator("#start figure").first();
  await block.getByRole("button", { name: /^Copy/ }).click();
  await expect(block.getByRole("button", { name: /^Copy/ })).toContainText("Copied");
  expect(await page.evaluate(() => navigator.clipboard.readText())).toContain("cp .env.example .env");
});
