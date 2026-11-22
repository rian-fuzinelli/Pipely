# Tarefas — Pipely MVP

> Memória entre sessões. Ao abrir uma nova sessão, leia este arquivo, a [spec.md](spec.md) e o [plan.md](plan.md), e faça checkout da branch da fatia atual.
> Legenda: `[ ]` pendente · `[~]` em andamento · `[x]` feita.

**Branch atual:** — (MVP concluído; todas as fatias em `main`)

> Regras: tarefa ≤ ~1h; build, lint e testes verdes antes do `[x]`; checagem de KISS/YAGNI/DRY/SoC; **1 tarefa = 1 commit** (conventional commit, em inglês). Cada fatia termina com o fechamento: CI verde → push → rascunho de PR → pausa para aprovação.

## Fase 0 — Repositório

- [x] `git init`, `.gitignore` (.NET + Node), branches `main` e `develop` — pronto quando: `git branch` lista as duas.

## Fatia 1 — `feat/foundation`

- [x] Criar `Pipely.slnx`, `Directory.Build.props` (net10.0, nullable, TreatWarningsAsErrors) e `Directory.Packages.props` — pronto quando: `dotnet build` passa sem projetos.
- [x] Criar os projetos Sdk, Domain, Application, Engine, Nodes, Infrastructure, Api e Worker, além de `tests/` com as referências do plano — pronto quando: `dotnet build` verde e nenhuma referência proibida (Domain não depende de nada).
- [x] Entidades e enums do Domain — pronto quando: testes unitários de criação e invariantes passam.
- [x] `FlowDefinition` com validação (1 gatilho, sem ciclos, arestas válidas) — pronto quando: testes cobrem DAG válido, ciclo, 0 ou 2 gatilhos e aresta órfã.
- [x] `PipelyDbContext` em SQLite (WAL, busy_timeout), configurações, índices e migration inicial — pronto quando: teste de integração Up → Down → Up passa.
- [x] Auth: Identity + cookie, setup do primeiro Admin, policies Admin/Editor/Viewer — pronto quando: testes de API garantem 401 sem login, 403 para Viewer em escrita e setup só uma vez.
- [x] Endpoints de usuários (Admin) — pronto quando: CRUD testado; o e-mail é único.
- [x] Endpoints de fluxos (CRUD, publicar → `FlowVersion` imutável, ativar) — pronto quando: publicar um fluxo inválido → 400 ProblemDetails; editar não altera versões já publicadas.
- [x] Serilog, ProblemDetails global e `/health` — pronto quando: `/health` responde 200 com SQLite OK.
- [x] `docker-compose.yml` (api e rabbitmq) com Dockerfile da API e usuário não-root — pronto quando: `docker compose up` sobe e `/health` responde 200.
- [x] Fechamento da fatia (CI no GitHub Actions: build + test, push, PR, pausa).

## Fatia 2 — `feat/execution-engine`

- [x] SDK: `INodeExecutor`, `NodeContext`, `NodeResult`, `[PipelyNode]` e schema de parâmetros — pronto quando: o projeto Sdk compila sem outras dependências.
- [x] `NodeRegistry` (resolve tipo → executor) — pronto quando: teste resolve um nó registrado e falha com "nó desconhecido".
- [x] `ExpressionEvaluator` com Jint (`$json`, `$node`, `$execution`, `$now`; timeout e memória) — pronto quando: testes cobrem campo ausente → null, laço infinito → erro em ≤1 s e sem acesso a CLR.
- [x] `FlowRunner`: execução topológica, items[], roteamento por porta e saída vazia interrompendo o ramo — pronto quando: testes com nós fake passam. _O manual trigger entrou antecipadamente (era da Fatia 3) para permitir o E2E._
- [x] Retry com backoff e timeout por nó e por execução — pronto quando: testes com relógio fake validam o número de tentativas e os intervalos.
- [x] Persistir `NodeRun` e `LogEntry` (mascarando segredos) — pronto quando: teste confirma que o segredo nunca aparece em `LogEntry`.
- [x] Retomada e reexecução a partir do nó que falhou (pula nós já `Succeeded`) — pronto quando: teste reexecuta e não roda de novo os nós já concluídos.
- [x] Cancelamento (`CancelExecution`) — pronto quando: teste cancela no meio e a execução termina `Canceled`.
- [x] Infra RabbitMQ: publisher, fila `pipely.executions` durável e exchange `pipely.events` — pronto quando: teste com Testcontainers publica e consome.
- [x] Worker `ExecutionConsumer` (prefetch = MaxConcurrency, ack manual) e `OrphanRecoveryService` — pronto quando: teste de integração mata o consumer no meio e a execução é retomada. _Coberto por: recuperação de órfãs ao subir o Worker (teste E2E) + retomada sem repetir nós no FlowRunner; matar o processo no meio de um nó não é testado automaticamente._
- [x] API: `POST /flows/{id}/run`, listagem e detalhe de execuções (paginação), retry e cancel — pronto quando: teste ponta a ponta API → fila → Worker → `Succeeded`.
- [x] API: consumidor de `pipely.events` → `ExecutionHub` (SignalR) — pronto quando: teste recebe `ExecutionProgress` pelo hub.
- [x] Fechamento da fatia.

## Fatia 3 — `feat/builtin-nodes`

- [x] Cofre de credenciais (Data Protection; CRUD sem devolver o valor; 409 se estiver em uso) — pronto quando: testes garantem que GET nunca devolve o segredo e que apagar uma credencial em uso dá 409.
- [x] Nós Manual e Set — pronto quando: testes unitários passam.
- [x] Nó If (portas true/false) — pronto quando: testes de roteamento passam.
- [x] Nó HTTP Request (métodos, headers, body, credencial, limite de 10 MB) — pronto quando: testes com handler fake passam.
- [x] Nó Arquivo (ler/escrever/renomear/mover/apagar) — pronto quando: testes em diretório temporário passam.
- [x] Nó CSV (ler → items; escrever/anexar) — pronto quando: testes cobrem cabeçalho, delimitador e anexar em arquivo existente.
- [x] Nó Script (PowerShell/Bash/Python, stdin = items JSON, stdout → items, timeout, encerramento da árvore de processos, limite de 1 MB) — pronto quando: testes cobrem sucesso, exit≠0, timeout e saída truncada. _Python é suportado, mas os testes automáticos usam PowerShell (Windows) e Bash (CI Linux)._
- [x] Nós Email (SMTP), Webhook de saída, Discord e Slack — pronto quando: testes com fakes validam o payload de cada um.
- [x] `GET /api/v1/nodes/catalog` (metadados e schema) — pronto quando: o catálogo lista os 14 nós. _A contagem real é 14 (a spec lista 14 tipos); publicar com tipo desconhecido já retorna 400 no nó._
- [x] Fechamento da fatia.

## Fatia 4 — `feat/triggers-scheduling`

- [x] Quartz.NET no Worker (job store em SQLite, fuso horário, política de sobreposição: pular/enfileirar) — pronto quando: teste agenda um cron e o pedido de execução é publicado; sobreposição respeitada. _Decisão: Quartz em memória, reconstruído a partir dos fluxos ativos a cada 15 s (o banco é a fonte da verdade), em vez do job store SQLite do Quartz._
- [x] Sincronizar os agendamentos com ativar/desativar/publicar o fluxo — pronto quando: teste confirma que desativar remove o job.
- [x] `FolderWatcherService` (glob, eventos, debounce de 2 s, varredura de 60 s, estado de erro) — pronto quando: testes cobrem rajada → 1 execução e pasta removida → erro e nova tentativa. _O estado de erro fica no log do Worker; mostrá-lo na UI depende da Fatia 6._
- [x] Gatilho Webhook `/hooks/{flowId}/{path}` (token opcional, 401, 503 se o RabbitMQ estiver fora) — pronto quando: testes de API passam.
- [x] API de agendamentos (próximas execuções, pausar/retomar) — pronto quando: testes passam. _Pausar/retomar = desativar/ativar o fluxo._
- [x] `RetentionJob` diário (padrão 30 dias, configurável pelo Admin) — pronto quando: teste remove só os registros antigos.
- [x] Worker no docker-compose (volumes `data/` e `watch/`) — pronto quando: `docker compose up` roda um fluxo cron.
- [x] Fechamento da fatia.

## Fatia 5 — `feat/plugins`

- [x] `PluginLoader` (`AssemblyLoadContext` por pasta em `/plugins/<nome>/`, plugins inválidos isolados) — pronto quando: teste com uma DLL quebrada registra o erro e o Worker sobe normalmente.
- [x] Plugin de exemplo `samples/Pipely.Plugin.Hello` — pronto quando: aparece no catálogo e executa num fluxo.
- [x] Validação de fluxo com nó de plugin ausente (bloqueia publicar/ativar; execução falha com "nó desconhecido") — pronto quando: testes passam. _Publicar já bloqueava desde a Fatia 3; ativar só é possível depois de publicar. A execução agora falha antes de rodar qualquer nó._
- [x] Empacotar o SDK como NuGet e documentar em `docs/plugins.md` — pronto quando: `dotnet pack` gera o `.nupkg`.
- [x] Fechamento da fatia.

## Fatia 6 — `feat/web-editor`

- [x] Scaffold Next.js (App Router, TypeScript, Tailwind, shadcn, TanStack Query), cliente da API e Dockerfile — pronto quando: `npm run build` e `lint` verdes.
- [x] Login, setup do primeiro Admin e guarda de rotas por papel — pronto quando: teste Playwright faz login e o Viewer não vê os botões de edição.
- [x] Lista de fluxos (criar, renomear, tags, ativar) — pronto quando: teste Playwright passa.
- [x] Canvas com React Flow (pan/zoom, arrastar a partir da paleta com busca, conectar, apagar) — pronto quando: teste Playwright cria 3 nós conectados.
- [x] Painel de configuração com formulário gerado do JSON Schema, campos de expressão e seletor de credencial — pronto quando: salvar persiste os parâmetros.
- [x] Rascunho, publicar e erros de validação exibidos no nó — pronto quando: publicar um fluxo inválido destaca o nó com erro.
- [x] Executar manualmente com o estado de cada nó ao vivo (SignalR) e cancelamento — pronto quando: teste Playwright vê os nós ficando verdes.
- [x] Histórico de execuções (filtros) e detalhe (entrada/saída por nó, logs, reexecutar do ponto de falha) — pronto quando: teste Playwright reexecuta uma execução que falhou.
- [x] Telas de agendamentos, credenciais, usuários e configurações (retenção) — pronto quando: testes Playwright básicos passam.
- [x] Web no docker-compose — pronto quando: `docker compose up` serve a UI completa.
- [x] Fechamento da fatia.

Notas: componentes de UI próprios com Tailwind (sem o CLI do shadcn). SignalR passa pelo proxy do Next via SSE/long polling, e o editor também consulta a execução a cada 1 s até terminar, porque execuções rápidas terminam antes da inscrição. Publicar valida o grafo (gatilho, ciclos, retry, timeout, tipos, cron), não os parâmetros obrigatórios. Playwright roda contra uma stack nova (`PIPELY_BASE_URL`); ainda não está no CI.

## Fatia 7 — `feat/reference-flows`

- [x] E2E FR1 (pasta → renomear → Discord com fake) — pronto quando: teste Playwright e o histórico passam.
- [x] E2E FR2 (cron → HTTP → If → Email/CSV, com SMTP fake e servidor HTTP fake) — pronto quando: os dois ramos são validados.
- [x] E2E FR3 (webhook → Set → Script Python → webhook de saída) — pronto quando: o payload final é validado.
- [x] Medir p95 do início de execução manual < 2 s — pronto quando: o resultado do benchmark está registrado no PR.
- [x] README (instalação, backup, riscos de segurança de scripts e plugins) — pronto quando: revisado.
- [x] Fechamento da fatia.

Notas: serviços externos falsos em `docker-compose.e2e.yml` (gravador HTTP + Mailpit). FR2 roda pelo botão Executar em vez de esperar o cron; o agendamento é conferido na tela de agendamentos. Benchmark: p95 de 19 ms (sem limite) e 23 ms (API, Worker e RabbitMQ com 1 CPU e 512 MB). Achado: `Plugins:Path` relativo não carregava plugins nos containers — corrigido. O Playwright e o benchmark rodam no job `e2e` do CI.

## Concluídas

