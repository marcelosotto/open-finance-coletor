# Tasks: Fluxos e resumo por transmissora

**Input**: Design documents from `specs/009-fluxos-e-resumo/`

**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/interfaces-da-api.md, quickstart.md

**Tests**: obrigatórios (constituição, princípio VII): cenários e testes antes do código em cada história.

## Phase 1: Setup (documentação primeiro)

- [X] T001 RN94 (lista de todos os fluxos e resumo por transmissora, mesma definição de vencido da RN81) em docs/01-requisitos/regras-de-negocio.md
- [X] T002 [P] UC17: o fluxo alternativo "fluxos parados" vira "fluxos e resumo" em docs/01-requisitos/casos-de-uso/README.md
- [X] T003 [P] Versão 0.3.0, `estado` opcional, `motivo`, `desligado` e a rota `GET /fluxos/resumo` em docs/01-requisitos/api-de-operacao.md
- [X] T004 [P] Índice `lista` `{ estado: 1, _id: 1 }` em docs/04-dados/modelo-de-dados.md
- [X] T005 Contrato 0.3.0: `estado` opcional com `ativo`, `desligado`, `em_quarentena`, `bloqueado`; `Fluxo.motivo` (`[string, 'null']`) e `desligado` no enum; `GET /api/v1/fluxos/resumo` com `ResumoDosFluxos`, `ResumoDaTransmissora` e `ContagemDeFluxos` em openapi/coletor-operacao.yaml

## Phase 2: Foundational

- [X] T006 `FluxoConsultado` ganha `string? Motivo`; `IFluxosParados` vira `IListaDeFluxos` com `ListarAsync(string? estado, ...)` e `ResumirAsync(agora)` em src/OpenFinance.Coletor.Coleta/Operacao/InterfacesDaApi.cs
- [X] T007 Ler `motivo` no mapeamento do fluxo em src/OpenFinance.Coletor.Infra/Configuracao/ConsultaDeConsentimentosMongo.cs e mandar `motivo` em `Fluxo(...)` de src/OpenFinance.Coletor.Operacao/Api/RotasDaApi.cs
- [X] T008 Condição "na fila" num só lugar (`CondicoesDosFluxos.NaFila(agora)`) usada por src/OpenFinance.Coletor.Infra/Saude/SaudeMongo.cs

## Phase 3: User Story 1 - Todos os fluxos (P1) 🎯 MVP

**Goal**: listar fluxos em qualquer estado, com filtros e cursor.

**Independent Test**: lista sem `estado` traz os quatro estados paginados; `estado=ativo` filtra; `estado=parado` dá 422; `motivo` aparece.

- [X] T009 [P] [US1] Cenários "A lista traz todos os fluxos", "Filtro por estado ativo" e "Estado desconhecido é recusado" em docs/01-requisitos/gherkin/api-de-operacao.feature
- [X] T010 [P] [US1] Testes de integração: lista sem estado paginada sem repetir, `estado=ativo` com transmissora, `desligado` com `motivo`, 422 para estado desconhecido, cursor de outro filtro 422 (substitui o 422 de `estado=ativo`) em tests/OpenFinance.Coletor.Testes.Integracao/Operacao/ApiDeOperacaoTests.cs
- [X] T011 [US1] `ListaDeFluxosMongo.ListarAsync` com `estado` opcional (renomeia FluxosParadosMongo) em src/OpenFinance.Coletor.Infra/Configuracao/ListaDeFluxosMongo.cs
- [X] T012 [US1] Índice `lista` `{ estado: 1, _id: 1 }` em src/OpenFinance.Coletor.Infra/Coleta/Indices.cs
- [X] T013 [US1] `FluxosAsync`: `estado` opcional e validado, cursor por `fluxos:<estado ou *>` em src/OpenFinance.Coletor.Operacao/Api/RotasDaApi.cs; registro de `IListaDeFluxos` em src/OpenFinance.Coletor.Host/Operacao/ComposicaoDaOperacao.cs
- [X] T014 [US1] Passos dos cenários em tests/OpenFinance.Coletor.Testes.Aceitacao/Passos/OperacaoPassos.cs

## Phase 4: User Story 2 - Resumo por transmissora (P1)

**Goal**: números dos fluxos por transmissora e por família, com totais, no papel `operacao`.

**Independent Test**: Banco Estável (3 ativos, 1 em quarentena, cadastrado), Banco Lento (2 vencidos há 90 min, 1 bloqueado, sem cadastro) e Banco Alfa (cadastrado, sem fluxos) dão três linhas certas e os totais.

- [X] T015 [P] [US2] Cenário "O resumo por transmissora" em docs/01-requisitos/gherkin/api-de-operacao.feature
- [X] T016 [P] [US2] Testes de unidade de `ResumoDosFluxosCalculo.Montar`: dobra por família, cadastro sem fluxo com zeros, sem cadastro com `organisationId` e `ativa` verdadeiro, atraso em minutos inteiros e zero sem vencido, vencido no futuro com atraso zero, totais, ordem por `organisationId` e família em tests/OpenFinance.Coletor.Testes.Unidade/Dominio/Fluxos/ResumoDosFluxosTests.cs
- [X] T017 [US2] `ContagemDeFluxos`, `GrupoDeFluxos`, `CadastroDaTransmissora`, `ResumoDaFamilia`, `ResumoDaTransmissora`, `ResumoDosFluxos` e `ResumoDosFluxosCalculo` em src/OpenFinance.Coletor.Dominio/Fluxos/ResumoDosFluxos.cs
- [X] T018 [P] [US2] Testes de integração: resumo com os três bancos, `ativa` falso de transmissora desligada, vazio com totais zero, vencidos iguais aos da saúde, e instância só `operacao` responde 200 em tests/OpenFinance.Coletor.Testes.Integracao/Operacao/ApiDeOperacaoTests.cs
- [X] T019 [US2] `ListaDeFluxosMongo.ResumirAsync`: `$group` por transmissora e família com contagens, `$min` do vencido na fila e `$max` de `ultimaExecucaoEm`, mais a leitura das transmissoras, em src/OpenFinance.Coletor.Infra/Configuracao/ListaDeFluxosMongo.cs
- [X] T020 [US2] Rota `GET /api/v1/fluxos/resumo` em src/OpenFinance.Coletor.Operacao/Api/RotasDaApi.cs
- [X] T021 [US2] Passos do cenário do resumo em tests/OpenFinance.Coletor.Testes.Aceitacao/Passos/OperacaoPassos.cs

## Phase 5: Polish

- [X] T022 [P] Linha da spec 009 e andamento em docs/07-gerenciamento/sequencia-de-specs.md; spec 009 no README.md
- [X] T023 Portões: `bash tools/cobertura-no-docker.sh`
- [X] T024 Varredura dos termos proibidos no diff, nos nomes e na mensagem; commit

## Dependencies

- Setup (T001–T005) → Foundational (T006–T008) → US1 e US2.
- US1 e US2 tocam os mesmos arquivos (RotasDaApi, ListaDeFluxosMongo, OperacaoPassos), então rodam em sequência: US1, depois US2.
- Polish depois das duas.

## Parallel Example

```text
T002, T003, T004 juntos; T009 e T010 juntos; T015, T016 e T018 juntos.
```

## Implementation Strategy

MVP = US1 (a lista de todos os fluxos, que o BFF já chama). US2 vem logo depois, no mesmo commit. Cada história fecha com os seus testes verdes antes da próxima.
