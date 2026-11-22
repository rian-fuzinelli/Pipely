import { expect, type APIRequestContext, type Page } from "@playwright/test";

import { randomUUID } from "node:crypto";

/**
 * Test-only accounts for a throwaway stack. The password is random per run unless PIPELY_E2E_PASSWORD
 * is set (needed to rerun against a stack whose Admin already exists).
 */
const password = process.env.PIPELY_E2E_PASSWORD ?? `E2e-${randomUUID()}-A1!`;
export const admin = { email: "admin@pipely.test", password };
export const viewer = { email: "viewer@pipely.test", password };

export async function login(page: Page, user: { email: string; password: string }) {
  await page.goto("/login");
  await page.getByLabel("Email").fill(user.email);
  await page.getByLabel("Password").fill(user.password);
  await page.getByRole("button", { name: /sign in|create admin/i }).click();
  await expect(page).toHaveURL(/\/flows$/);
}

/** Ensures the Admin exists (first-run setup on a fresh stack) and returns an authenticated API context. */
export async function ensureAdmin(request: APIRequestContext) {
  const setup = await (await request.get("/api/v1/auth/setup")).json();
  if (setup.required) {
    expect((await request.post("/api/v1/auth/setup", { data: admin })).ok()).toBeTruthy();
  } else {
    expect((await request.post("/api/v1/auth/login", { data: admin })).ok()).toBeTruthy();
  }
}

/** Drags from one node's output handle to another node's input handle on the React Flow canvas. */
export async function connect(page: Page, from: string, to: string, port = "main") {
  const source = page.getByTestId(`node-${from}`).locator(`.react-flow__handle.source[data-handleid="${port}"]`);
  const target = page.getByTestId(`node-${to}`).locator(`.react-flow__handle.target`);
  const a = (await source.boundingBox())!;
  const b = (await target.boundingBox())!;
  await page.mouse.move(a.x + a.width / 2, a.y + a.height / 2);
  await page.mouse.down();
  await page.mouse.move(b.x + b.width / 2, b.y + b.height / 2, { steps: 10 });
  await page.mouse.up();
}
