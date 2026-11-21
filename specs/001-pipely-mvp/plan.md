# Plano — Pipely MVP

> Spec aprovada: [spec.md](spec.md). Quando este plano for aprovado, começa o **kickoff** do `dev-lifecycle`.

## Branch e entrega

- **Repositório:** monorepo em `Pipely/`, com `git init` e branches `main` e `develop`.
- **Branch base:** `develop`. Uma branch por fatia (em inglês).
- **Fatias de PR** (são 7 PRs, em sequência, e cada um deixa o build verde):
  1. `feat/foundation`: solution, Domain, EF Core + SQLite, Auth e papéis, Docker Compose.
  2. `feat/execution-engine`: SDK, motor DAG, expressões, retry/timeout, consumidor RabbitMQ.
  3. `feat/builtin-nodes`: os 15 nós do MVP e o cofre de credenciais.
  4. `feat/triggers-scheduling`: Quartz, monitoramento de pasta, webhooks, retenção.
  5. `feat/plugins`: carregamento de plugins via `AssemblyLoadContext` e catálogo de nós.
  6. `feat/web-editor`: Next.js com editor visual, execução ao vivo e histórico/logs.
  7. `feat/reference-flows`: os 3 fluxos-referência rodando como testes E2E.

## Abordagem técnica

Usamos uma **Clean Architecture enxuta** com 3 processos: **Web** (Next.js), **API** (ASP.NET Core Minimal APIs + SignalR) e **Worker** (.NET Worker Service).

O Worker hospeda três peças:
- o **executor**, que consome `pipely.executions`;
- os **gatilhos** Quartz.NET e FileSystemWatcher, que publicam `ExecutionRequested`;
- o job de retenção.

A API recebe as chamadas de webhook e as execuções manuais e as publica na fila. Ela também assina `pipely.events` e repassa os eventos à UI via SignalR. Os dois processos compartilham o mesmo arquivo SQLite (modo WAL), mas só o Worker grava `NodeRun` e `LogEntry`.

O motor percorre o DAG em ordem topológica. Antes de executar cada nó, ele persiste o `NodeRun`, e isso permite retomar a execução e reexecutar a partir do nó que falhou.

**Expressões:** usamos **Jint** (engine JavaScript em .NET, sandbox com limite de tempo e memória) para avaliar `{{ }}`. A alternativa era criar uma linguagem própria. Ela foi descartada porque daria mais trabalho e seria menos poderosa, e o Jint fecha o risco que ficou aberto na spec.

## Arquivos afetados (por camada)

| Camada | Caminho | Responsabilidade |
|---|---|---|
| Solution | `Pipely.slnx`, `Directory.Build.props`, `Directory.Packages.props` | Gerenciamento central de pacotes, .NET 10, nullable, warnings como erro |
| SDK | `src/Pipely.Sdk/` | `INodeExecutor`, `NodeContext`, `NodeResult`, `[PipelyNode]`, JSON Schema dos parâmetros. Sem outras dependências; publicado como NuGet |
| Domain | `src/Pipely.Domain/` | Entidades (`User`, `Flow`, `FlowVersion`, `Credential`, `Execution`, `NodeRun`, `LogEntry`), enums e `FlowDefinition` com validação (1 gatilho, sem ciclos) |
| Application | `src/Pipely.Application/` | Casos de uso por feature (vertical slices): Flows, Executions, Credentials, Users, Schedules; interfaces de fila e repositório |
| Engine | `src/Pipely.Engine/` | `FlowRunner` (DAG, retry, timeout, cancelamento, retomada), `ExpressionEvaluator` (Jint), `NodeRegistry` |
| Nodes | `src/Pipely.Nodes/` | Nós nativos: Manual, Cron, Folder, Webhook, Http, File, Csv, Script, If, Set, Email, WebhookOut, Discord, Slack |
| Infrastructure | `src/Pipely.Infrastructure/` | `PipelyDbContext` (SQLite WAL) e migrations, RabbitMQ (`RabbitMQ.Client`), Data Protection do cofre, `PluginLoader` (`AssemblyLoadContext`), ScriptRunner (`Process` com timeout e encerramento da árvore de processos) |
| API | `src/Pipely.Api/` | Endpoints `/api/v1/*` e `/hooks/*`, ProblemDetails, auth por cookie com Identity + policies por papel, `ExecutionHub` (SignalR), consumidor de `pipely.events` |
| Worker | `src/Pipely.Worker/` | `ExecutionConsumer`, `SchedulerHostedService` (Quartz com job store em SQLite), `FolderWatcherService` (debounce de 2 s), `RetentionJob`, `OrphanRecoveryService` |
| Web | `web/` | Next.js (App Router) + TypeScript + **React Flow** (canvas) + TanStack Query + `@microsoft/signalr` + Tailwind/shadcn. Telas: Login, Fluxos, Editor, Execuções, Agendamentos, Credenciais, Usuários |
| Testes | `tests/Pipely.*.Tests/` | xUnit v3, Testcontainers (RabbitMQ), WebApplicationFactory, Playwright para E2E |
| Deploy | `docker-compose.yml`, `src/*/Dockerfile`, `web/Dockerfile` | Serviços web, api, worker e rabbitmq; volumes `data/`, `plugins/` e `watch/` |

## Riscos e mitigação

| Risco | Mitigação |
|---|---|
| Disputa de escrita no SQLite entre API e Worker | WAL, `busy_timeout` de 5 s, escritas curtas e só o Worker grava os dados de execução |
| Script ou plugin comprometendo o host | Só Editor/Admin podem usar; timeout com encerramento da árvore de processos; risco documentado. O container roda com usuário não-root |
| Plugin quebrado derrubando o Worker | Carga isolada em try/catch, plugin marcado como inválido e erro registrado |
| Expressão maliciosa ou lenta | Jint com `TimeoutInterval` de 1 s, `LimitMemory` e sem acesso a CLR |
| Mensagem processada duas vezes (redelivery) | Execução idempotente: se já houver `NodeRun` `Succeeded` para o nó, ele é pulado |
| Watcher do Windows/Docker perdendo eventos em volumes montados | Varredura periódica a cada 60 s como fallback |
| Complexidade do editor visual | Usar React Flow (sem canvas próprio); os formulários são gerados a partir do JSON Schema |

## Rollback e reversibilidade

- Migrations do EF Core com `Down()` testado (sequência Up → Down → Up em teste de integração).
- Projeto novo, sem dados de produção: reverter o PR basta.
- Fazer backup do volume `data/` antes de atualizar a versão (documentado no README).

## Estratégia de testes

- **Unitários:** validação de `FlowDefinition`, ordenação do DAG, `ExpressionEvaluator`, política de retry/backoff, cada nó nativo (com fakes de HTTP e sistema de arquivos), roteamento do If.
- **Integração:** EF Core com SQLite real; RabbitMQ via Testcontainers (publicar → consumir → `Succeeded`); retomada após o Worker morrer; autorização por papel na API; o cofre nunca vaza segredos.
- **E2E:** Playwright monta FR1, FR2 e FR3 pela UI e valida o histórico.
- **Cobertura:** ≥ 90% em Engine e Domain; 100% em retry, retomada e mascaramento de credenciais.

## Observabilidade / performance

- Serilog com JSON estruturado, `ExecutionId` e `NodeId` no contexto; OpenTelemetry (traces API → RabbitMQ → Worker).
- Health checks: `/health` (SQLite, RabbitMQ).
- Listas paginadas (execuções e logs); índices em `Execution(FlowId, StartedAt)`, `NodeRun(ExecutionId)` e `LogEntry(ExecutionId, Timestamp)`.
- Concorrência do Worker via `prefetch` = `MaxConcurrency` (padrão 4).
