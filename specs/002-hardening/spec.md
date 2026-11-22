# Spec 002 — Produção: endurecimento

> Status: aprovado (direção escolhida pelo usuário após a v0.1.0). Branch: `feat/hardening`.

## Objetivo

Deixar uma instalação com `docker compose` segura para expor fora da rede local, sem mudar o uso no dia a dia.

## Requisitos

- [ ] **HTTPS opcional:** um perfil `proxy` no compose sobe o Caddy, que obtém o certificado automaticamente para `PIPELY_DOMAIN`. `/api`, `/hubs` e `/hooks` vão direto para a API; o resto vai para a UI.
- [ ] **Proxy confiável:** atrás do Caddy, a API usa os cabeçalhos `X-Forwarded-*` (IP real do cliente e HTTPS), e o cookie de login só trafega por HTTPS.
- [ ] **Portas internas fechadas:** API (8080) e RabbitMQ (5672, 15672) escutam só em `127.0.0.1` por padrão.
- [ ] **Limite de requisições por IP:** login e setup (10/min) e webhooks (120/min) respondem 429 quando excedem; limites configuráveis.
- [ ] **Chaves de criptografia protegidas:** com `DataProtection__CertificatePath` (+ senha), as chaves do Data Protection são cifradas em disco com esse certificado. Sem ele, o comportamento atual continua, com aviso no log.
- [ ] **Health checks:** API (`/health`), Worker (heartbeat) e UI têm health check no compose; serviços dependentes só sobem quando a dependência está saudável.
- [ ] **Documentação:** README explica o modo HTTPS, a geração do certificado das chaves e os limites.

## Fora de escopo

Multi-instância/alta disponibilidade, SSO, auditoria, WAF.

## Decisões

| Decisão | Alternativa rejeitada | Por quê |
|---|---|---|
| Caddy em perfil opcional | nginx + certbot | HTTPS automático com um arquivo de 10 linhas. |
| `/api`, `/hubs`, `/hooks` direto na API pelo Caddy | Passar pela UI (Next) | O IP real chega à API, e o SignalR usa WebSockets. |
| Rate limiter nativo do ASP.NET Core, por IP | Limitar no Caddy | Sem plugin extra no Caddy; testável com WebApplicationFactory. |
| Heartbeat em arquivo para o Worker | Endpoint HTTP no Worker | O Worker não expõe porta; um arquivo basta para o compose. |
