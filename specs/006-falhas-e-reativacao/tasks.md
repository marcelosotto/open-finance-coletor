---

description: "Lista de tarefas da spec 006: falhas e reativação"
---

# Tasks: Falhas e reativação

**Input**: os documentos em `specs/006-falhas-e-reativacao/`: [plan.md](plan.md), [spec.md](spec.md), [research.md](research.md), [data-model.md](data-model.md), [contracts/](contracts/) e [quickstart.md](quickstart.md).

**Tests**: obrigatórios (princípio VII), com 100% no domínio e 80% no total. `falhas-e-quarentena.feature` roda no CI. Em cada história, os testes vêm antes do código.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: pode rodar em paralelo.
- **[Story]**: US1 a US4 da [spec](spec.md).

## Regras que valem para todas as tarefas

- **Anonimato (princípio X):** bancos (Banco Estável, Banco Instável) e pessoas (Mariana, Carla, Otávio, Rafael) fictícios.
- **Tempo:** hora e espera só por `TimeProvider`; o sorteio por `Random` injetado.
- **Privacidade:** auditoria, histórico e logs sem documento, conta ou token.
- **Cobertura:** os laços do domínio usam índice, para os ramos ficarem em 100%.

---

## Phase 1: Setup

- [X] T001 Completar `docs/01-requisitos/gherkin/falhas-e-quarentena.feature` com os cenários do plano (401 do proxy, `falha_no_envio`, fluxo desligado, reativação de fluxo ativo, fluxo desligado reativado) e `agendamento-e-lease.feature` com a versão e o histórico da configuração. Ligar `falhas-e-quarentena.feature` no projeto de aceitação
- [X] T002 [P] Atualizar `docs/04-dados/modelo-de-dados.md` com o `motivo` novo e os campos de `configuracao` e `historico`

## Phase 2: Foundational

- [X] T003 [P] Testes de unidade do domínio em `tests/OpenFinance.Coletor.Testes.Unidade/Dominio/Coleta/PoliticaDeDesfechoTests.cs`: cada linha da tabela do data model; as esperas 5 min, 30 min, 2 h, 6 h e o teto de 24 h; a variação nos extremos -1, 0 e 1; a quinta falha; e `CodigosDeErro` com corpo vazio, fora do formato, sem `errors`, com códigos e com o envelope
- [X] T004 Implementar `PoliticaDeDesfecho`, `ReacaoAoDesfecho`, `CodigosDeErro`, os desfechos novos em `DesfechoDaColeta` e os motivos novos em `MotivosDoFluxo`
- [X] T005 `FluxoPego` ganha `FalhasSeguidas` (lida no claim), `ResultadoDaExecucao` ganha `CodigoDeErro`, e `GravarResultadoAsync` recebe a `ReacaoAoDesfecho` e grava a contagem, o código, o vencimento, o estado e o motivo por pipeline, com a cerca

---

## Phase 3: US1 - Falha transitória, backoff e quarentena (P1) 🎯 MVP

- [X] T006 [P] [US1] Testes de integração da gravação no MongoDB: a contagem sobe e zera; a quinta falha põe `em_quarentena` só se `ativo`; um `desligado` continua `desligado`; quem perdeu o lease não grava nada
- [X] T007 [US1] O laço da transmissora aplica a política (com o `Random` injetado) antes de gravar, e conta e loga a quarentena
- [X] T008 [US1] Ligar os passos de RN50 e RN51 de `falhas-e-quarentena.feature`

## Phase 4: US2 - Bloqueio, 403 temporário e 422 de parâmetro (P1)

- [X] T009 [P] [US2] O banco falso responde 401 no envelope do Open Finance, 403 e 422 com código; testes de integração da execução para cada caso, incluindo o 401 do proxy duas vezes e o `falha_no_envio`
- [X] T010 [US2] A execução distingue o 401 pelo envelope, lê os códigos do 403 e do 422 e devolve os desfechos e o `CodigoDeErro`; métricas e logs do bloqueio, do 422 e do token recusado
- [X] T011 [US2] Ligar os passos de RN52 a RN54 e dos cenários novos de desfecho

## Phase 5: US3 - Reativação (P1)

- [X] T012 [P] [US3] Testes de integração da `ReativacaoDeFluxos` com o MongoDB e o banco falso: sem motivo recusa tudo; 40 em quarentena voltam com auditoria; bloqueado com `AUTHORISED` volta e com `REJECTED` não; consentimento revogado na base recusa sem chamar; fluxo ativo é recusado; fluxo desligado volta `desligado`; sem resposta recusa só aquele; duas reativações ao mesmo tempo dão uma só auditoria
- [X] T013 [US3] Implementar `ListarAsync` e `ReativarAsync` no repositório, `AuditoriaMongo`, `ConsentimentoNaTransmissora` pelo proxy e `ReativacaoDeFluxos`, com métricas
- [X] T014 [US3] Comandos `fluxos listar` e `fluxos reativar` na ferramenta, com teste de integração contra o MongoDB
- [X] T015 [US3] Ligar os passos de RN55 de `falhas-e-quarentena.feature`

## Phase 6: US4 - Configuração com versão e histórico (P2)

- [X] T016 [P] [US4] Testes de integração da configuração no MongoDB: a semente na versão 1, uma vez só com duas instâncias; a mudança com a versão certa grava o histórico; a versão antiga é recusada; a inválida é recusada; a releitura leva a versão nova às instâncias; as versões desligadas saem da coleta
- [X] T017 [US4] `ConfiguracaoDeFluxos` ganha `VersoesDesligadas` (com validação pelo catálogo); a execução lê as versões desligadas da configuração de fluxos; `OpcoesDosFluxos` ganha `VersoesDesligadas` e `Releitura`
- [X] T018 [US4] Implementar `RepositorioDaConfiguracaoMongo`, `ConfiguracaoDosFluxos` e `ConfiguracaoDeFluxosDoMongo` (semente e releitura) e registrar no Host no lugar da `ConfiguracaoDeFluxosDaConfiguracao`
- [X] T019 [US4] Comandos `fluxos configuracao` e `fluxos configurar`, com teste
- [X] T020 [US4] Ligar os cenários de configuração de `agendamento-e-lease.feature`

## Phase 7: Polish

- [X] T021 [P] Atualizar `docs/08-operacao/README.md` com as métricas, os alertas e os comandos, e o README
- [X] T022 Rodar o pipeline no contêiner Linux e o `dotnet format`
- [X] T023 Rodar o quickstart contra o Simulator. Rodou: a seção `fluxos` foi semeada na versão 1 e aplicada; 2 fluxos em quarentena voltaram com auditoria; a mudança na versão 1 gravou a versão 2, aplicada em menos de 30 s, e a repetição foi recusada. **Achado:** o proxy do Simulator responde 403 `PROIBIDO` ao `GET /consents/{consentId}`, então o fluxo bloqueado é recusado com `sem_resposta` no ambiente local; falta o Simulator aceitar a consulta do consentimento pelo proxy
- [X] T024 Varrer o diff e as mensagens pelos termos proibidos antes de cada commit

## Dependencies

- O Setup e a Foundational vêm antes de tudo.
- A US1 é o MVP. A US2 depende da gravação da US1. A US3 e a US4 dependem só da Foundational; a US3 usa a configuração atual para decidir `ativo` ou `desligado`.
