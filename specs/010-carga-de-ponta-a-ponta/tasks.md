# Tasks: Carga de ponta a ponta com o Simulator

**Input**: [spec.md](spec.md), [plan.md](plan.md), [research.md](research.md), [data-model.md](data-model.md), [contracts/](contracts/), [quickstart.md](quickstart.md)

**Tests**: pedidos pela constituição (princípio VII): os testes de cada história vêm antes do código.

## Phase 1: Setup

- [X] T001 Pôr `tools/carga/saida/` no `.gitignore`
- [X] T002 [P] Criar `tools/carga/carga.env` com o nome do projeto e as portas 28xxx do ambiente de carga (research R7)
- [X] T003 [P] Criar `tools/OpenFinance.Coletor.Ferramentas/Dockerfile` com a ferramenta publicada, no padrão do Dockerfile do ingestor falso

## Phase 2: Foundational

- [X] T004 Criar `tools/carga/docker-compose.carga.yml`: `Coletor__Gateway__Proxy__Url: http://simulator:8080/proxy`, o Coletor dependendo do Simulator, o ingestor falso com teto do que guarda, e os serviços `ferramenta` e `k6` no perfil `carga`, com `tools/carga` montado em `/carga`
- [X] T005 Registrar `carga preparar`, `carga saude` e `carga relatorio` no roteador e na ajuda em `tools/OpenFinance.Coletor.Ferramentas/Program.cs`

## Phase 3: User Story 1 - Ambiente e preparação (P1) 🎯 MVP

**Independent Test**: com o Simulator falso por `HttpMessageHandler`, a preparação cria os bancos que faltam, define o mundo, lê os itens, divide pares e ímpares, só autorizados, e grava as listas; a mesma entrada dá as mesmas listas.

- [X] T006 [P] [US1] Testes da preparação em `tests/OpenFinance.Coletor.Testes.Unidade/Ferramentas/CargaTests.cs`: bancos criados só quando faltam; corpo do `PATCH`; corpo do mundo com os dois bancos meio a meio; paginação dos itens até N; 404 do item pulado e contado; só `AUTHORISED`; pares no gateway e ímpares no direto; Simulator fora do ar dá 1 sem gravar listas; evento `consentimento.criado` no formato do contrato
- [X] T007 [US1] Implementar `carga preparar` em `tools/OpenFinance.Coletor.Ferramentas/Comandos/Carga.cs`, com a publicação atrás de uma interface pequena para o teste
- [X] T008 [US1] Conferir a preparação no ambiente de carga de verdade: uma chamada pelo gateway com um `consentId` da lista volta do banco de carga, e o ingestor do PCM recebe o `chamada.capturada` com contexto

## Phase 4: User Story 2 - Carga com k6 (P1)

**Independent Test**: com o ritmo padrão, o k6 roda os dois cenários e grava `resumo-k6.json` com os campos do data-model.

- [X] T009 [US2] Escrever `tools/carga/gateway.js`: listas por `SharedArray`, dois cenários `constant-arrival-rate` com `RITMO` e `DURACAO`, rotas sorteadas (contas e recursos), erro = rede, timeout ou 5XX, e `handleSummary` gravando `/carga/saida/resumo-k6.json` no formato do data-model
- [X] T010 [P] [US2] Contagem por minuto no ingestor falso (`EstadoDoFalso.cs`, `IngestorFalsoApp.cs`): `GET /_falso/contagem`, zerada por `/_falso/limpar`, e a opção `--guardar-ate N` para o teto do que guarda
- [X] T011 [P] [US2] Testes da contagem e do teto no projeto de testes que já cobre o ingestor falso

## Phase 5: User Story 3 - Relatório (P1)

**Independent Test**: com arquivos de exemplo, o relatório avalia cada meta do contrato, escreve o Markdown e sai com 1 quando uma meta não passa ou fica sem leitura.

- [X] T012 [P] [US3] Testes das metas em `tests/OpenFinance.Coletor.Testes.Unidade/Ferramentas/CargaTests.cs`: p99 acrescentado de 6 ms passa; vazão abaixo de 95% não passa; minuto da coleta acima de 90% do TPM cita transmissora, endpoint e minuto; 423 na saúde não passa; saúde com erro vira "sem leitura"; perda visível; transmissora vermelha
- [X] T013 [US3] Implementar `carga saude` e `carga relatorio` em `tools/OpenFinance.Coletor.Ferramentas/Comandos/Carga.cs`, com o TPM oficial vindo do catálogo do Coletor

## Phase 6: Polish

- [X] T014 Escrever `tools/carga/rodar.sh` com o roteiro do quickstart
- [X] T015 Apontar a linha "Carga" de `docs/06-testes/estrategia-de-testes.md` para este quickstart e tirar do `docker-compose.yml` o comentário que esperava o Simulator aceitar `{consentId}/{rota}`
- [X] T016 Rodar a carga padrão e guardar os números do relatório no resumo da entrega
- [X] T017 Rodar `bash tools/cobertura-no-docker.sh` e a varredura de termos proibidos

## Dependencies

- Setup → Foundational → US1 → US2 → US3 → Polish. US2 precisa das listas da US1; US3 precisa do resumo da US2 e da contagem do T010.
- Em paralelo: T002 e T003; T006 com T010 e T011; T012 com T009.

## Implementation Strategy

MVP: US1 (ambiente e preparação), que já prova o gateway com o Simulator. Depois a carga e o relatório, que são a medida pedida.
