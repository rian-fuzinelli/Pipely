# Tarefas — 002 endurecimento

> Legenda: `[ ]` pendente · `[~]` em andamento · `[x]` feita.
**Branch atual:** `feat/hardening` (base: `main`)

- [ ] Cabeçalhos encaminhados configuráveis e cookie `Secure` atrás de HTTPS — pronto quando: teste com `X-Forwarded-Proto: https` recebe cookie `secure`.
- [ ] Rate limiting de login/setup e webhooks por IP — pronto quando: teste recebe 429 após o limite.
- [ ] Chaves do Data Protection cifradas com certificado opcional — pronto quando: teste confirma que o XML da chave não contém a chave em claro.
- [ ] Heartbeat do Worker e health checks no compose — pronto quando: `docker compose ps` mostra os serviços `healthy`.
- [ ] Perfil `proxy` com Caddy e portas internas em `127.0.0.1` — pronto quando: `docker compose config` válido e E2E continua verde.
- [ ] README atualizado — pronto quando: revisado.
- [ ] Fechamento.
