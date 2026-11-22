# Spec — Pipely MVP (motor de automação visual)

> Gerada pela skill `prompt-grill`. Artefatos git (branch, commits, PR) em inglês.

## Contexto e problema

Usuários avançados, desenvolvedores e pequenas empresas repetem tarefas manuais (monitorar pastas, renomear arquivos, consultar APIs, processar CSV, notificar) ou mantêm scripts soltos sem visibilidade. O Pipely é uma ferramenta **self-hosted, single-tenant e multiusuário** onde fluxos são montados num **editor visual de nós**, executados por um motor com **agendamento, histórico, logs** e **extensível via plugins .NET**.

## Critérios de aceite (verificáveis)

**Fluxos-referência (definição de "MVP pronto")** — cada um criado só pela UI, executado de ponta a ponta, com histórico e logs consultáveis:
- [x] **FR1** Gatilho Pasta (arquivo novo em `/inbox`) → Arquivo (renomear para `{{data}}_{{nome}}` e mover) → Notificação Discord.
- [x] **FR2** Gatilho Cron (`*/15 * * * *`) → HTTP GET → If (status ≠ 200) → Email; senão → CSV (anexar linha em `log.csv`).
- [x] **FR3** Gatilho Webhook (POST) → Set (mapear campos) → Script (Python/PowerShell/Bash) → Webhook de saída.

**Editor visual (Next.js)**
- [ ] Canvas com pan/zoom, paleta de nós por categoria com busca, arrastar nó, conectar portas, apagar nó/aresta.
- [ ] Painel lateral de configuração do nó selecionado; campos aceitam expressões `{{ ... }}`.
- [ ] Salvar rascunho e Publicar (gera versão imutável); Ativar/Desativar fluxo.
- [ ] Validação antes de publicar: exatamente 1 gatilho, sem ciclos, campos obrigatórios preenchidos — erros exibidos no nó.
- [ ] Botão "Executar" manual; durante a execução cada nó mostra estado ao vivo (pendente/rodando/sucesso/erro) via SignalR.

**Motor de execução**
- [ ] Dados entre nós são `items[]` de objetos JSON; expressões acessam `$json`, `$node["Nome"].json`, `$execution`, `$now`.
- [ ] Grafo executado em ordem topológica (DAG); If tem portas `true`/`false`.
- [ ] Retry por nó configurável (tentativas 0–5, backoff exponencial base configurável); esgotado → execução `Failed`.
- [ ] Reexecução de uma execução `Failed` a partir do nó que falhou, reaproveitando as saídas anteriores.
- [ ] Timeout por nó (padrão 5 min) e por execução (padrão 30 min).
- [ ] Cancelamento de execução em andamento pela UI.

**Nós do MVP**
- [ ] Gatilhos: Manual, Cron (Quartz.NET, com fuso), Pasta (created/changed/deleted, filtro glob), Webhook (`POST/GET /hooks/{flowId}/{path}`, token opcional).
- [ ] Ações: HTTP Request, Arquivo (ler/escrever/renomear/mover/apagar), CSV (ler→items / items→escrever/anexar), Script (PowerShell/Bash/Python via processo do SO).
- [ ] Lógica: If, Set.
- [ ] Notificação: Email (SMTP), Webhook de saída, Discord, Slack.

**Histórico, logs, agendamento**
- [ ] Lista de execuções filtrável por fluxo, status, período; detalhe mostra entrada/saída de cada nó e logs.
- [ ] Logs estruturados por execução/nó (nível, timestamp, mensagem); stdout/stderr de Script capturados (limite 1 MB por nó).
- [ ] Tela de agendamentos: próximas execuções de cada fluxo Cron; pausar/retomar.
- [ ] Retenção configurável (padrão 30 dias); job diário remove execuções/logs antigos.

**Extensões**
- [ ] SDK `Pipely.Sdk` (NuGet) com `INodeExecutor` + atributo/manifesto descrevendo nome, categoria, ícone, schema de parâmetros (JSON Schema).
- [ ] DLLs em `/plugins/<nome>/` carregadas no startup via `AssemblyLoadContext`; nó aparece na paleta com formulário gerado do schema.
- [ ] Plugin inválido (falha de carga/manifesto) é ignorado com log de erro, sem derrubar o Worker.

**Usuários e credenciais**
- [ ] Login com email/senha; primeiro acesso cria o Admin.
- [ ] Papéis: Admin (tudo + usuários + plugins), Editor (CRUD fluxos/credenciais, executar), Viewer (somente leitura de fluxos, execuções e logs).
- [ ] Cofre de credenciais (SMTP, tokens, API keys) cifrado com ASP.NET Data Protection; valor nunca retornado pela API nem escrito em logs (mascarado `***`).

## Fora de escopo (explícito)

- SaaS / multi-tenant, billing, SSO/OAuth de login.
- Nós Loop, Wait, Merge, sub-workflows; "continuar em erro" e fluxos de erro dedicados.
- Marketplace de plugins, plugins em outras linguagens, sandbox de plugins/scripts.
- Versionamento com diff visual, colaboração em tempo real no mesmo fluxo.
- Integrações nativas além das listadas (Google, Spotify, bancos etc. — usar HTTP Request).
- Escala horizontal com múltiplas máquinas compartilhando SQLite.
- App mobile/desktop.

## Contratos de dados

- **Entidades (SQLite, EF Core):**
  - `User(Id, Email, PasswordHash, Role[Admin|Editor|Viewer], CreatedAt)`
  - `Flow(Id, Name, Tags, IsActive, CurrentVersionId, CreatedBy, UpdatedAt)`
  - `FlowVersion(Id, FlowId, Number, DefinitionJson, PublishedAt, PublishedBy)` — imutável
  - `Credential(Id, Name, Type, EncryptedData, CreatedBy)`
  - `Execution(Id, FlowId, FlowVersionId, Trigger[Manual|Cron|Folder|Webhook], Status[Queued|Running|Succeeded|Failed|Canceled], StartedAt, FinishedAt, Error, ParentExecutionId)`
  - `NodeRun(Id, ExecutionId, NodeId, Attempt, Status, InputJson, OutputJson, StartedAt, FinishedAt, Error)`
  - `LogEntry(Id, ExecutionId, NodeId?, Level, Message, Timestamp)`
  - Quartz.NET usa seu próprio job store em SQLite.
- **DefinitionJson:** `{ nodes: [{ id, type, name, typeVersion, position:{x,y}, parameters:{}, credentialId?, retry:{maxAttempts, backoffMs}, timeoutMs }], edges: [{ from, fromPort, to, toPort }] }`
- **Contrato de nó (SDK):** `Task<NodeResult> ExecuteAsync(NodeContext ctx, CancellationToken ct)`; `NodeContext` expõe `Items`, `Parameters` (expressões já resolvidas), `GetCredential<T>()`, `Logger`; `NodeResult` = `Dictionary<port, items[]>`.
- **Mensagens RabbitMQ:** `ExecutionRequested{executionId, flowVersionId, triggerItems, resumeFromNodeId?}` (fila `pipely.executions`, durável); `ExecutionProgress{executionId, nodeId, status, at}` e `ExecutionLog` (exchange `pipely.events`, fanout → API → SignalR); `CancelExecution{executionId}`.
- **API REST (ASP.NET Core, `/api/v1`):** auth, flows (CRUD, publish, activate, run), executions (list, get, retry, cancel), credentials (CRUD sem valor), nodes/catalog (inclui plugins), schedules, users (Admin). Webhooks públicos em `/hooks/...`. Erros em ProblemDetails.
- **Dependências externas:** RabbitMQ, SMTP do usuário, APIs Discord/Slack/HTTP arbitrárias.

## Autorização

- **Quem executa:** Viewer lê; Editor cria/edita/executa fluxos e credenciais; Admin também gerencia usuários, retenção e plugins.
- **Sem permissão:** 403 ProblemDetails genérico; recurso inexistente → 404. Webhook com token inválido → 401 sem detalhes.

## Casos de borda e falhas

| Caso | Comportamento esperado |
|---|---|
| Nó retorna `items` vazio | Nós seguintes não executam; execução termina `Succeeded`. |
| Expressão referencia campo inexistente | Resolve para `null`; referência a nó inexistente → erro de validação ao publicar. |
| Worker cai no meio da execução | Mensagem não ACKada volta à fila; execução `Running` órfã é retomada a partir do último nó concluído. |
| RabbitMQ indisponível | API retorna 503 ao disparar; Quartz registra misfire e reenfileira quando voltar. |
| Cron dispara com execução anterior ainda rodando | Configurável por fluxo: pular (padrão) ou enfileirar. |
| Pasta monitorada removida/inacessível | Gatilho fica em estado de erro visível na UI, log de erro, retentativa a cada 60 s. |
| Rajada de eventos de arquivo | Debounce de 2 s por arquivo; uma execução por arquivo. |
| Script excede timeout | Processo e filhos encerrados; nó falha com `Timeout`. |
| Saída de Script/HTTP > limite | Truncada em 1 MB (log) / 10 MB (item), com aviso. |
| Fluxo editado durante execução | Execução usa a `FlowVersion` com que começou. |
| Credencial apagada em uso | Bloqueado: 409 listando fluxos que a usam. |
| Plugin removido mas usado em fluxo | Fluxo não pode ser publicado/ativado; execuções falham com "nó desconhecido". |
| SQLite ocupado (concorrência) | WAL ativado; escritas com retry curto. |

## Decisões tomadas

| Decisão | Alternativa rejeitada | Por quê |
|---|---|---|
| Self-hosted single-tenant (Docker Compose) | SaaS multi-tenant / desktop | Combina com SQLite e acesso a pastas/scripts locais. |
| Multiusuário com papéis | Usuário único | Atende pequenas empresas. |
| Sucesso = 3 fluxos-referência E2E | Metas de throughput | Valida o produto antes de otimizar. |
| Dados como `items[]` JSON + expressões | Objeto único | CSV/lotes naturais; modelo comprovado. |
| Retry por nó + falha + reexecução do ponto de falha | Falha imediata / fluxos de erro | Equilíbrio robustez × complexidade. |
| Script via processo do SO | Roslyn in-process / container | Poliglota; risco aceito por ser self-hosted e restrito a Editor/Admin. |
| Plugins .NET via `AssemblyLoadContext` | Processo externo / fora do MVP | Nativo da stack, diferencial do produto. |
| RabbitMQ como fila API/Scheduler → Worker + eventos de progresso | Fallback in-memory | Uma implementação só; desacopla API e motor. |
| Cofre cifrado com Data Protection | Variáveis de ambiente | UX e segurança. |
| Retenção configurável, padrão 30 dias | Para sempre | Controla o tamanho do SQLite. |
| Um único Worker com concorrência configurável (padrão 4) | Vários Workers | SQLite não escala bem com múltiplos escritores. |

## Restrições

- Performance: início de execução manual em < 2 s (p95) em hardware modesto; concorrência padrão 4 execuções.
- Segurança: credenciais nunca em logs/respostas; senhas com hash (Identity/PBKDF2); webhooks com token opcional; scripts e plugins rodam com os privilégios do Worker (documentado).
- Distribuição: `docker compose up` sobe Web, API, Worker e RabbitMQ; volume para SQLite, `/plugins` e pastas monitoradas.
- Prazo: não definido.

## Perguntas em aberto (riscos)

- [ ] Prazo/marco de entrega não definido.
- [ ] Linguagem de expressão: subconjunto próprio vs. engine JS (ex.: Jint) — decidir no `plan.md`.
