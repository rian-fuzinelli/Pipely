import { expect, test, type Page } from "@playwright/test";
import { mkdirSync, readdirSync, readFileSync, rmSync, writeFileSync, existsSync } from "node:fs";
import { join, resolve } from "node:path";
import { FlowBuilder } from "./builder";
import { admin, ensureAdmin, login } from "./helpers";

/**
 * The three reference flows from the spec, built only through the UI and run end to end against the
 * stack started with docker-compose.e2e.yml (fake HTTP services + Mailpit).
 */
const fakesUrl = process.env.PIPELY_FAKES_URL ?? "http://localhost:4100";
const mailpitUrl = process.env.PIPELY_MAILPIT_URL ?? "http://localhost:8125";
const apiUrl = process.env.PIPELY_API_URL ?? "http://localhost:8080";
/** Host folder mounted at /watch in the Worker (PIPELY_WATCH_DIR). */
const watchDir = resolve(process.env.PIPELY_WATCH_DIR ?? "../watch");

test.describe.configure({ mode: "serial", timeout: 180_000 });

test.beforeAll(async ({ request }) => {
  await ensureAdmin(request);
});

async function waitFor<T>(probe: () => Promise<T | undefined>, timeoutMs: number, what: string): Promise<T> {
  const deadline = Date.now() + timeoutMs;
  while (Date.now() < deadline) {
    const value = await probe();
    if (value !== undefined) return value;
    await new Promise((r) => setTimeout(r, 1000));
  }
  throw new Error(`Timed out waiting for ${what}.`);
}

async function captured(name: string): Promise<unknown[]> {
  return (await fetch(`${fakesUrl}/captured/${name}`)).json();
}

async function lastRun(page: Page, flowId: string) {
  const res = await page.request.get(`/api/v1/executions?flowId=${flowId}&pageSize=1`);
  return (await res.json()).items[0] as { id: string; status: string } | undefined;
}

test("FR1: folder → move with date prefix → Discord", async ({ page }) => {
  const inbox = join(watchDir, "fr1", "inbox");
  const done = join(watchDir, "fr1", "done");
  rmSync(join(watchDir, "fr1"), { recursive: true, force: true });
  mkdirSync(inbox, { recursive: true });

  await login(page, admin);
  const flow = await FlowBuilder.create(page, "FR1 inbox to Discord");
  await flow.add("trigger.folder");
  await flow.add("action.file");
  await flow.add("notify.discord");
  await flow.fit();
  await flow.connect("folder1", "file1");
  await flow.connect("file1", "discord1");
  await flow.params("folder1", { Folder: "/watch/fr1/inbox", "Glob filter": "*.txt" });
  await flow.params("file1", {
    operation: "move",
    Path: "{{ $json.path }}",
    "New name (rename) or destination (move)": "/watch/fr1/done/{{ $now.slice(0, 10) }}_{{ $json.name }}",
  });
  await flow.params("discord1", {
    "Webhook URL (prefer a credential with 'url')": "http://fakes:4000/capture/discord",
    Message: "Filed {{ $json.name }}",
  });
  await flow.saveAndPublish();
  await flow.activate();

  // Give the Worker time to pick up the newly active trigger before the file lands.
  await page.waitForTimeout(20_000);
  const file = `report-${Date.now()}.txt`;
  writeFileSync(join(inbox, file), "hello from FR1");

  const today = new Date().toISOString().slice(0, 10);
  const message = await waitFor(async () => {
    const all = (await captured("discord")) as { content?: string }[];
    return all.find((m) => m.content?.includes(file));
  }, 90_000, "the Discord message");

  expect(message.content).toBe(`Filed ${today}_${file}`);
  expect(existsSync(join(inbox, file))).toBe(false);
  expect(readdirSync(done)).toEqual([`${today}_${file}`]);

  // History and logs are visible in the UI.
  const run = (await lastRun(page, flow.flowId))!;
  await page.goto(`/executions/${run.id}`);
  await expect(page.getByTestId("execution-status")).toContainText("Succeeded");
  for (const node of ["folder1", "file1", "discord1"]) {
    await expect(page.getByRole("button", { name: new RegExp(`^${node}`) })).toContainText("Succeeded");
  }
});

test("FR2: cron → HTTP → If → Email on failure, CSV row otherwise", async ({ page }) => {
  const logDir = join(watchDir, "fr2");
  rmSync(logDir, { recursive: true, force: true });
  mkdirSync(logDir, { recursive: true });
  await fetch(`${mailpitUrl}/api/v1/messages`, { method: "DELETE" });

  await login(page, admin);

  // SMTP credential pointing at Mailpit, created through the UI.
  await page.goto("/credentials");
  await page.getByRole("button", { name: "New credential" }).click();
  await page.getByLabel("Name", { exact: true }).fill("FR2 Mailpit");
  await page.getByRole("combobox", { name: "Type" }).selectOption("smtp");
  await page.getByLabel("Host", { exact: true }).fill("mailpit");
  await page.getByLabel("Port", { exact: true }).fill("1025");
  await page.getByRole("combobox", { name: "Use TLS" }).selectOption("false");
  await page.getByLabel("From address", { exact: true }).fill("pipely@example.test");
  await page.getByRole("button", { name: "Save" }).click();
  await expect(page.getByTestId("credential-row").filter({ hasText: "FR2 Mailpit" })).toBeVisible();

  const flow = await FlowBuilder.create(page, "FR2 health check");
  for (const type of ["trigger.cron", "action.http", "logic.if", "notify.email", "action.csv"]) await flow.add(type);
  await flow.fit();
  await flow.connect("cron1", "http1");
  await flow.connect("http1", "if1");
  await flow.connect("if1", "email1", "true");
  await flow.connect("if1", "csv1", "false");
  await flow.params("cron1", { "Cron expression": "*/15 * * * *" });
  await flow.params("http1", { URL: "http://fakes:4000/health", "Fail on 4xx/5xx": "false" });
  await flow.params("if1", { Condition: "{{ $json.status != 200 }}" });
  await flow.params("email1", {
    "To (comma separated)": "ops@example.test",
    Subject: "Health check failed with {{ $json.status }}",
    Body: "Checked at {{ $now }}",
  });
  await flow.credential("email1", "FR2 Mailpit (smtp)");
  await flow.params("csv1", {
    operation: "append",
    Path: "/watch/fr2/log.csv",
    "Columns (write/append; default: fields of the first item)": '["status"]',
  });
  await flow.saveAndPublish();

  // The schedule is listed with its next runs.
  await flow.activate();
  await page.goto("/schedules");
  await expect(page.getByTestId("schedule-row").filter({ hasText: "FR2 health check" })).toContainText("*/15 * * * *");

  // Healthy: one CSV row, no email. Runs are started from the editor rather than waiting 15 minutes.
  const runAndWait = async () => {
    await page.goto(`/flows/${flow.flowId}`);
    await page.getByRole("button", { name: "Run" }).click();
    await expect(page.getByTestId("node-if1")).toHaveAttribute("data-status", "Succeeded");
    await expect(page.getByRole("link", { name: /Last run/ })).toContainText("Succeeded");
  };

  await fetch(`${fakesUrl}/control`, { method: "POST", body: JSON.stringify({ status: 200 }) });
  await runAndWait();
  expect(readFileSync(join(logDir, "log.csv"), "utf8").trim().split(/\r?\n/)).toEqual(["status", "200"]);

  // Unhealthy: an email, and the CSV is untouched.
  await fetch(`${fakesUrl}/control`, { method: "POST", body: JSON.stringify({ status: 503 }) });
  await runAndWait();
  const mail = await waitFor(async () => {
    const list = await (await fetch(`${mailpitUrl}/api/v1/messages`)).json();
    return list.messages?.[0] as { Subject: string; To: { Address: string }[] } | undefined;
  }, 15_000, "the alert email");
  expect(mail.Subject).toBe("Health check failed with 503");
  expect(mail.To[0].Address).toBe("ops@example.test");
  expect(readFileSync(join(logDir, "log.csv"), "utf8").trim().split(/\r?\n/)).toHaveLength(2);
});

test("FR3: webhook → Set → Python script → outgoing webhook", async ({ page, request }) => {
  await login(page, admin);
  const flow = await FlowBuilder.create(page, "FR3 order intake");
  for (const type of ["trigger.webhook", "logic.set", "action.script", "notify.webhook"]) await flow.add(type);
  await flow.fit();
  await flow.connect("webhook1", "set1");
  await flow.connect("set1", "script1");
  await flow.connect("script1", "webhook2");
  await flow.params("webhook1", { Path: "orders" });
  await flow.params("set1", {
    Fields: JSON.stringify([
      { name: "customer", value: "{{ $json.body.customer }}" },
      { name: "qty", value: "{{ $json.body.qty }}" },
      { name: "price", value: "{{ $json.body.price }}" },
    ]),
    "Keep only these fields": "true",
  });
  await flow.params("script1", {
    language: "python",
    Script: [
      "import json, sys",
      "items = json.load(sys.stdin)",
      "for item in items:",
      "    item['total'] = round(float(item['qty']) * float(item['price']), 2)",
      "    item['processedBy'] = 'python'",
      "print(json.dumps(items))",
    ].join("\n"),
  });
  await flow.params("webhook2", { "URL (or attach a credential with 'url')": "http://fakes:4000/capture/fr3" });
  await flow.saveAndPublish();
  await flow.activate();

  const res = await request.post(`${apiUrl}/hooks/${flow.flowId}/orders`, { data: { customer: "Ada", qty: 3, price: 2.5, ignored: true } });
  expect(res.status()).toBe(202);

  const payload = await waitFor(async () => {
    const all = (await captured("fr3")) as Record<string, unknown>[];
    return all.find((p) => p.customer === "Ada");
  }, 30_000, "the outgoing webhook");
  expect(payload).toMatchObject({ customer: "Ada", total: 7.5, processedBy: "python" });
  expect(payload).not.toHaveProperty("ignored");
});

test("a folder trigger whose folder is missing shows its error in the UI", async ({ page }) => {
  await login(page, admin);
  const flow = await FlowBuilder.create(page, "Missing folder");
  await flow.add("trigger.folder");
  await flow.add("logic.set");
  await flow.fit();
  await flow.connect("folder1", "set1");
  await flow.params("folder1", { Folder: "/watch/does-not-exist" });
  await flow.params("set1", { Fields: '[{"name":"x","value":1}]' });
  await flow.saveAndPublish();
  await flow.activate();

  // The Worker reports the error on its next trigger sync (every 15 s).
  const row = page.getByTestId("flow-row").filter({ has: page.locator(`a[href="/flows/${flow.flowId}"]`) });
  await expect(async () => {
    await page.reload();
    await expect(row.getByTestId("trigger-error")).toBeVisible({ timeout: 1000 });
  }).toPass({ timeout: 45_000 });

  await page.goto(`/flows/${flow.flowId}`);
  await expect(page.getByRole("alert").filter({ hasText: "Trigger is not running" })).toBeVisible();
});
