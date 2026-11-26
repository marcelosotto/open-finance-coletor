---

description: "Lista de tarefas da spec 007: saúde e operação"
---

# Tasks: Saúde e operação

**Input**: os documentos em `specs/007-saude-e-operacao/`: [plan.md](plan.md), [spec.md](spec.md), [research.md](research.md), [data-model.md](data-model.md), [contracts/](contracts/) e [quickstart.md](quickstart.md).

**Tests**: obrigatórios (princípio VII), com 100% no domínio e 80% no total. `saude-do-coletor.feature` roda no CI. Em cada história, os testes vêm antes do código.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: pode rodar em paralelo.
- **[Story]**: US1 a US4 da [spec](spec.md).

## Regras que valem para todas as tarefas

- **Anonimato (princípio X):** bancos (Banco Estável, Banco Instável, Banco Lento) e pessoas (Otávio, Rafael) fictícios.
- **Tempo:** hora e espera só por `TimeProvider`.
- **Privacidade:** contagens, fotos, alertas e logs sem documento, conta, pseudônimo ou token.
- **Falha isolada:** nenhuma falha da saúde derruba ou muda a coleta, o gateway ou o envio.

---

## Phase 1: Setup

- [X] T001 Ligar `docs/01-requisitos/gherkin/saude-do-coletor.feature` no projeto de aceitação
- [X] T002 [P] Atualizar `docs/04-dados/modelo-de-dados.md` como no [data model](data-model.md)

## Phase 2: Foundational

- [X] T003 [P] Testes de unidade do domínio em `tests/OpenFinance.Coletor.Testes.Unidade/Dominio/Saude/`: instância ativa (30 s, 2 min, 3 min, parada), taxa de erro (zero sem coleta), cores e motivo (os seis exemplos do Gherkin, pior caso e "mais N"), linha da transmissora, limites inválidos, janela da série e cada condição de alerta
- [X] T004 Implementar `OpenFinance.Coletor.Dominio/Saude`: `Instancia`, `Cor`, `LimitesDoSemaforo`, `LinhaDaTransmissora`, `Semaforo`, `LimitesDosAlertas`, `TiposDeAlerta`, `AlertaDesejado`, `CondicoesDeAlerta`, `JanelaDaSerie`
- [X] T005 `MetricasDaColeta`: dimensão `transmissora` em `coletor.coleta.coletas` e `coletor.coleta.requisicoes`, e o contador `coletor.agendamento.ciclos`, somado a cada ciclo do laço
- [X] T006 Interfaces e registros de `OpenFinance.Coletor.Coleta/Saude` como em [contracts](contracts/interfaces-da-saude.md), e `OpcoesDaSaude` com a validação

---

## Phase 3: US1 - Sinal de vida (P1) 🎯 MVP

- [X] T007 [P] [US1] Testes de integração em `tests/OpenFinance.Coletor.Testes.Integracao/Saude/SinalDeVidaTests.cs`: grava a cada intervalo com host, papéis, subida e último ciclo; marca a parada no `StopAsync`; TTL criado
- [X] T008 [US1] `InstanciasMongo`, `SinalDeVida` (serviço de fundo em todos os papéis) e os índices de `instancias`
- [X] T009 [US1] Passos dos cenários da RN80 em `tests/OpenFinance.Coletor.Testes.Aceitacao/Passos/SaudePassos.cs`

## Phase 4: US2 - Semáforo, motivo e tabela (P1)

- [X] T010 [P] [US2] Testes de unidade do `OuvinteDasMetricas`: chaves de cada contador, falha pelo desfecho, 429/423/529, minuto da medida, hora do último ciclo, troca do dicionário no despejo
- [X] T011 [P] [US2] Testes de unidade do `PainelDeSaude` com fakes: junta as fontes, usa os nomes ou o `organisationId`, conta instâncias de coleta, descarte da última hora
- [X] T012 [P] [US2] Testes de integração: `ContagensRedis` (despejo, soma de 60 minutos, expiração) e `LeituraDaSaudeMongo` (agregação por transmissora, buffer, nomes, e 10 mil fluxos em menos de 2 s, para o SC-005)
- [X] T013 [US2] Implementar `OuvinteDasMetricas`, `ContagensRedis` com o despejo a cada 5 s, `LeituraDaSaudeMongo` e o `PainelDeSaude`
- [X] T014 [US2] Comando `saude` na ferramenta e teste em `tests/OpenFinance.Coletor.Testes.Integracao/Ferramentas/SaudeTests.cs`
- [X] T015 [US2] Passos dos cenários da RN81 e da RN82; o cenário da RN84 reusa a mudança de configuração da spec 006

## Phase 5: US3 - Foto do minuto (P2)

- [X] T016 [P] [US3] Testes: `FotoDoMinuto` com fakes (acorda depois da virada, só grava com a trava, falha isolada); `FotosMongo` com três instâncias no mesmo minuto, leitura da série somada e filtrada, TTL
- [X] T017 [US3] Implementar `FotosMongo` com a trava do minuto em `travas`, `FotoDoMinuto` no papel `coleta` e `PainelDeSaude.SerieAsync`
- [X] T018 [US3] Comando `saude series` e o passo do cenário da RN83

## Phase 6: US4 - Alertas (P2)

- [X] T019 [P] [US4] Testes de integração de `AlertasMongo`: abre, não duplica com duas instâncias, resolve, lista por estado e nível, TTL
- [X] T020 [US4] Implementar `AlertasMongo` e a conferência na rodada da foto, com os logs `Saude.AlertaAberto` e `Saude.AlertaResolvido` e o contador `coletor.saude.alertas`
- [X] T021 [US4] Comando `saude alertas` e teste

## Phase 7: Polish

- [X] T022 Composição no Host: ouvinte, despejo, sinal de vida em todos os papéis; foto e alertas no papel `coleta`; `Coletor:Saude` no `appsettings.json`
- [X] T023 [P] `docs/08-operacao/README.md` e `README.md`
- [X] T024 Pipeline completo em contêiner (`bash tools/cobertura-no-docker.sh`) e `dotnet format --verify-no-changes`; varredura do anonimato

## Dependencies

- T003 → T004 → T005, T006 → histórias. US1 antes de US2 (o painel conta as instâncias); US3 e US4 dependem do painel (US2).

## Analyze (2026-11-25)

Cada FR tem tarefa: FR-001 a FR-003 em T007 a T009; FR-004 e FR-005 em T010 e T013; FR-006 a FR-010 em T011 a T015; FR-011 a FR-013 em T016 a T018; FR-014 a FR-016 em T019 e T020; FR-017 em T014, T018 e T021. O SC-005 entra no teste da agregação (T012) com 10 mil fluxos, para o CI não ficar lento. Nenhuma contradição com a constituição nem com o UC10.
