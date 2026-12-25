# Pipely

[![CI](https://github.com/rian-fuzinelli/pipely/actions/workflows/ci.yml/badge.svg)](https://github.com/rian-fuzinelli/pipely/actions/workflows/ci.yml)

**[See the home page and try the playground](https://rian-fuzinelli.github.io/Pipely/)**, which runs in your browser. The full app is self-hosted: see [Quick start](#quick-start).

![Pipely's home page: a flow that files a new report and tells the team on Discord](docs/screenshots/home.png)

Pipely is a self-hosted automation tool for repetitive work: watching folders, renaming and moving files,
polling APIs, sending notifications, running scripts and handling CSV files. You draw a flow on a visual canvas,
and Pipely runs it on a trigger, with live progress, full execution history, logs and scheduling.

- **Visual editor:** drag nodes, connect them, configure each one in a form. Every field accepts `{{ }}` expressions.
- **Triggers:** manual, cron schedules, folder changes and incoming webhooks.
- **Nodes:** HTTP Request, File, CSV, Script (Python, PowerShell, Bash), If, Set, Email, Discord, Slack and outgoing webhooks.
- **Execution history:** the input and output of every node, logs, retries with backoff, and retrying from the failed node.
- **Teams:** Admin, Editor and Viewer roles; encrypted credentials.
- **Plugins:** add node types as .NET class libraries (see [docs/plugins.md](docs/plugins.md)).

| Playground | Interface pieces |
|---|---|
| ![The playground running Items, Set and If, with items routed to two outlets](docs/screenshots/playground.png) | ![A node with its states, the lamp legend, an expression field and a run timeline](docs/screenshots/interface.png) |

## Quick start

You need Docker with Docker Compose.

```bash
git clone https://github.com/rian-fuzinelli/pipely.git && cd pipely
cp .env.example .env        # then set RABBITMQ_PASSWORD to a strong value
docker compose up -d --build
```

Open <http://localhost:3000>. The first visit asks you to create the Admin account.

| Service | Port | What it is |
|---|---|---|
| `web` | 3000 (`PIPELY_WEB_PORT`) | The UI and the single entry point: it forwards `/api`, `/hubs` and `/hooks` to the API. |
| `api` | 8080, localhost only | REST API, live updates (SignalR) and incoming webhooks at `/hooks/{flowId}/{path}`. |
| `worker` | — | Runs executions, cron schedules, folder triggers and history cleanup. |
| `rabbitmq` | 5672, 15672, localhost only | Execution queue and progress events. |
| `caddy` | 80, 443 (profile `proxy`) | Optional HTTPS front door; see [HTTPS](#https). |

Every service has a health check, and `docker compose ps` shows `healthy` once it's ready. Webhook URLs use the
UI's address, e.g. `http://your-host:3000/hooks/<flowId>/orders`.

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

## How a flow runs

```mermaid
flowchart LR
    T[Button, schedule, folder or webhook] --> S[(SQLite)]
    T --> Q[[RabbitMQ]]
    Q --> W[Worker]
    W --> S
    W -- progress --> A[API] -- SignalR --> U[Browser]
```

1. **Represented** as a graph in JSON: nodes with a type and parameters, and edges between their ports. The editor changes a
   draft; publishing creates a numbered version that never changes, and an execution always points to one version.
2. **Validated** when it is published: exactly one trigger, no cycles, known node types, parameters that match each node's
   JSON Schema, and valid schedules. Errors are shown on the node that caused them.
3. **Executed** by the Worker, which walks the graph in topological order. The execution is saved first and then queued, and
   the message is only confirmed when the run ends. Up to `Worker__MaxConcurrency` executions run at the same time.
4. **Monitored** through the input, output, logs and attempts of each node, saved as they happen and sent to the browser.

**When something fails:** a node is retried as configured, with exponential backoff. If the Worker stops, the execution is
delivered again and continues after the last node that finished. The node that was interrupted runs again, so an action such
as an HTTP POST can happen twice. If the queue is down, the run is marked as failed right away.

**One Worker only:** the API and the Worker share a SQLite file, so there is no database server to operate, but both must be
on the same host. At startup the Worker queues unfinished executions again, so a second one would repeat work in progress.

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
| `RateLimits__AuthPerMinute` | `10` | Login and setup requests per client IP. |
| `RateLimits__WebhooksPerMinute` | `120` | Webhook requests per client IP. |
| `ForwardedHeaders__Enabled` | `false` | Trust `X-Forwarded-*`; set through `PIPELY_TRUST_PROXY`. |
| `DataProtection__CertificatePath` | empty | PFX that encrypts the key ring; set through `PIPELY_KEYS_CERT`. |

History retention (30 days by default) is set in **Settings** by an Admin.

## HTTPS

The `proxy` profile adds [Caddy](https://caddyserver.com), which obtains and renews a certificate automatically.
Point a DNS name at the host, open ports 80 and 443, and add to `.env`:

```bash
PIPELY_DOMAIN=pipely.example.com
PIPELY_TRUST_PROXY=true      # the API trusts X-Forwarded-* from Caddy: real client IPs, Secure cookies
PIPELY_WEB_BIND=127.0.0.1    # Caddy becomes the only way in
```

```bash
docker compose --profile proxy up -d
```

Caddy sends `/api`, `/hubs` and `/hooks` straight to the API (WebSockets included) and everything else to the
UI, and adds HSTS. Set `PIPELY_TRUST_PROXY=true` only when a proxy you control is in front; otherwise a client
could spoof its IP through `X-Forwarded-For`.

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

### Encrypting the keys

By default the Data Protection keys are plain XML in the volume, and ASP.NET logs a warning about it. To encrypt
them with a certificate, create one and keep it **outside** the data volume and its backups:

```bash
mkdir -p secrets
openssl req -x509 -newkey rsa:3072 -nodes -days 3650 -subj "/CN=Pipely keys" -keyout secrets/keys.key -out secrets/keys.crt
openssl pkcs12 -export -inkey secrets/keys.key -in secrets/keys.crt -out secrets/keys.pfx -passout pass:<choose-one>
rm secrets/keys.key secrets/keys.crt
```

Then set `PIPELY_KEYS_CERT=/app/secrets/keys.pfx` and `PIPELY_KEYS_CERT_PASSWORD` in `.env` and restart. Keys
created from then on are encrypted; restoring a backup now needs the volume **and** `keys.pfx`. Keys created
before you turned this on stay readable in plain XML until they expire (90 days).

## Security

- **Scripts and plugins run with the Worker's privileges.** A Script node can do anything the Worker container
  can: read `/watch`, reach the network, and read the database in `/app/data`. Give Editor access only to people
  you would trust with a shell on that host, and install only plugins you trust.
- **Credentials** are encrypted with ASP.NET Data Protection and never returned by the API. Encrypt the keys
  themselves with a certificate ([Encrypting the keys](#encrypting-the-keys)), or protect the volume and its backups.
- **Use HTTPS** before exposing Pipely beyond your network ([HTTPS](#https)). The auth cookie is `HttpOnly`,
  `SameSite=Strict`, and `Secure` behind the proxy.
- **Rate limits per client IP:** login and setup allow 10 requests a minute, and webhooks 120; above that the
  API answers 429. Change them with `RateLimits__AuthPerMinute` and `RateLimits__WebhooksPerMinute`. Accounts
  are also locked for a few minutes after 5 wrong passwords.
- **Webhooks** are public by URL. Set the trigger's optional **Token** to require an `X-Pipely-Token` header.
- **Internal ports:** the API and RabbitMQ listen on localhost only. `.env` must set `RABBITMQ_PASSWORD`;
  compose refuses to start without it.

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

## License

[MIT](LICENSE)
