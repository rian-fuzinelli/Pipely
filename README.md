# Pipely

Pipely is a self-hosted automation tool for repetitive work: watching folders, renaming and moving files,
polling APIs, sending notifications, running scripts and handling CSV files. You draw a flow on a visual canvas,
and Pipely runs it on a trigger, with live progress, full execution history, logs and scheduling.

- **Visual editor:** drag nodes, connect them, configure each one in a form. Every field accepts `{{ }}` expressions.
- **Triggers:** manual, cron schedules, folder changes and incoming webhooks.
- **Nodes:** HTTP Request, File, CSV, Script (Python, PowerShell, Bash), If, Set, Email, Discord, Slack and outgoing webhooks.
- **Execution history:** the input and output of every node, logs, retries with backoff, and retrying from the failed node.
- **Teams:** Admin, Editor and Viewer roles; encrypted credentials.
- **Plugins:** add node types as .NET class libraries (see [docs/plugins.md](docs/plugins.md)).

## Quick start

You need Docker with Docker Compose.

```bash
cp .env.example .env        # then set RABBITMQ_PASSWORD to a strong value
docker compose up -d --build
```

Open <http://localhost:3000>. The first visit asks you to create the Admin account.

| Service | Port | What it is |
|---|---|---|
| `web` | 3000 (`PIPELY_WEB_PORT`) | The UI. It proxies `/api` and `/hubs` to the API. |
| `api` | 8080 | REST API, live updates (SignalR) and incoming webhooks at `/hooks/{flowId}/{path}`. |
| `worker` | — | Runs executions, cron schedules, folder triggers and history cleanup. |
| `rabbitmq` | 5672, 15672 | Execution queue and progress events. |

### Folders

| Variable | Default | Mounted at | Used for |
|---|---|---|---|
| `PIPELY_WATCH_DIR` | `./watch` | `/watch` (Worker) | Folder triggers and File/CSV nodes. Use `/watch/...` paths in flows. |
| `PIPELY_PLUGINS_DIR` | `./plugins` | `/app/plugins` (API and Worker) | One subfolder per plugin. Restart `api` and `worker` after changes. |

On Docker Desktop (Windows and macOS), file events from host folders don't reach containers. Folder triggers
fall back to a full rescan every 60 s, which you can shorten with `Triggers__Folder__ScanInterval` (e.g. `00:00:10`).

## Your first flow

1. **Flows → New flow.** Click **Manual** in the palette, then **HTTP Request**, and drag from the right
   handle of the first node to the left handle of the second.
2. Select the HTTP node and set **URL** to `https://httpbin.org/json`.
3. **Save draft**, **Publish**, then **Run**. Nodes turn green as they finish. Click a node to see its output.
4. **Executions** lists every run. Open one for per-node input, output and logs; a failed run can be retried
   from the node that failed.

Expressions read from earlier nodes: `{{ $json.status }}` is the current item, `{{ $node['http1'].json.body.id }}`
is another node's output, and `{{ $now }}` and `{{ $execution.id }}` are also available.

## Reference flows

These three flows define "MVP done". Each is built through the UI and run end to end by the Playwright suite
in [`web/e2e/reference-flows.spec.ts`](web/e2e/reference-flows.spec.ts):

- **FR1:** a new file in `/watch/fr1/inbox` → File moves it to `/watch/fr1/done/<date>_<name>` → Discord message.
- **FR2:** cron `*/15 * * * *` → HTTP GET → If (status ≠ 200) → Email; otherwise CSV appends a row to `log.csv`.
- **FR3:** webhook POST → Set maps fields → Python script computes a total → outgoing webhook.

## Configuration

Settings are read from `appsettings.json` and environment variables (`Section__Key`).

| Setting | Default | |
|---|---|---|
| `ConnectionStrings__Pipely` | `Data Source=/app/data/pipely.db` | SQLite file shared by the API and the Worker. |
| `DataProtection__KeysPath` | `/app/data/keys` | Keys that encrypt credentials and sign cookies. |
| `RabbitMq__ConnectionString` | from `.env` | |
| `Worker__MaxConcurrency` | `4` | Executions run in parallel per Worker. |
| `Engine__DefaultNodeTimeout` | `00:05:00` | Per node, unless the node sets its own timeout. |
| `Engine__ExecutionTimeout` | `00:30:00` | Per execution. |
| `Triggers__SyncInterval` | `00:00:15` | How often the Worker picks up activated or changed triggers. |
| `Plugins__Path` | `plugins` | |

History retention (30 days by default) is set in **Settings** by an Admin.

## Backup and restore

Everything Pipely stores is in the `pipely-data` volume: the SQLite database **and the Data Protection keys**.
Without the keys, saved credentials can't be decrypted, so always back up both together.

```bash
docker compose stop api worker
docker run --rm -v pipely_pipely-data:/data -v "$PWD":/backup alpine tar czf /backup/pipely-data.tgz -C /data .
docker compose start api worker
```

To restore, stop `api` and `worker`, extract the archive into the volume the same way (`tar xzf`), and start
them again. Your flow folders (`PIPELY_WATCH_DIR`) and plugins live on the host; back them up separately.

## Security

- **Scripts and plugins run with the Worker's privileges.** A Script node can do anything the Worker container
  can: read `/watch`, reach the network, and read the database in `/app/data`. Give Editor access only to people
  you would trust with a shell on that host, and install only plugins you trust.
- **Credentials** are encrypted at rest with ASP.NET Data Protection and never returned by the API. The keys are
  stored unencrypted in `/app/data/keys`, so protect that volume and its backups.
- **No TLS built in.** Put a reverse proxy (Caddy, nginx, Traefik) in front of `web` and `api` for HTTPS before
  exposing Pipely beyond your network. The auth cookie is `HttpOnly` and `SameSite=Strict`.
- **Webhooks** are public by URL. Set the trigger's optional **Token** to require an `X-Pipely-Token` header.
- **RabbitMQ:** `.env` must set `RABBITMQ_PASSWORD`; compose refuses to start without it. Don't publish ports
  5672 and 15672 beyond localhost in production.

## Development

Requirements: the .NET SDK pinned in [`global.json`](global.json), Node.js 24, and Docker (for RabbitMQ and
the container-based tests).

```bash
docker compose up -d rabbitmq                 # or any RabbitMQ 4
dotnet run --project src/Pipely.Api           # http://localhost:5160
dotnet run --project src/Pipely.Worker
cd web && npm install && npm run dev          # http://localhost:3000, proxies to :5160
```

| Folder | |
|---|---|
| `src/Pipely.Domain` | Flows, versions, executions, node runs and logs. |
| `src/Pipely.Application` | Use cases shared by the API and the Worker. |
| `src/Pipely.Engine` | DAG runner, `{{ }}` expressions (Jint), node registry, plugin loader. |
| `src/Pipely.Nodes` | Built-in nodes. |
| `src/Pipely.Infrastructure` | EF Core + SQLite, Identity, RabbitMQ, credential encryption, cron. |
| `src/Pipely.Api`, `src/Pipely.Worker` | The two .NET hosts. |
| `src/Pipely.Sdk` | The plugin SDK, published as a NuGet package. |
| `web` | Next.js UI. |
| `specs` | Spec, plan and task list. |

### Tests

```bash
dotnet test Pipely.slnx                       # unit and integration (Docker needed for RabbitMQ tests)
cd web && npm run lint && npm run build
```

End-to-end tests run against a fresh stack with fake external services (an HTTP recorder and Mailpit):

```bash
export RABBITMQ_PASSWORD=dev-only PIPELY_E2E_PASSWORD='E2e-Passw0rd-1!'
docker compose -p pipely-e2e -f docker-compose.yml -f docker-compose.e2e.yml up -d --build
cd web && npx playwright install chromium
PIPELY_BASE_URL=http://localhost:3000 npm run e2e
node e2e/bench/manual-start.mjs 100           # manual run start latency
docker compose -p pipely-e2e down -v
```

The first E2E test creates the Admin. On a stack that already has one, set `PIPELY_E2E_PASSWORD` to its password.

### Performance

The requirement is that a manual run starts in under 2 s at p95. Measured with `e2e/bench/manual-start.mjs`
(100 sequential runs; POST `/run` round trip plus queue pickup), docker compose on a 16-core Windows machine:

| | p50 | p95 | p99 |
|---|---|---|---|
| Unconstrained | 14 ms | 19 ms | 20 ms |
| API, Worker and RabbitMQ capped at 1 CPU and 512 MB each | 15 ms | 23 ms | 81 ms |
