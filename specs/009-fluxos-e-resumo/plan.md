# Implementation Plan: Fluxos e resumo por transmissora

**Branch**: `009-fluxos-e-resumo` | **Date**: 2026-11-27 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/009-fluxos-e-resumo/spec.md`

## Summary

Duas leituras a mais na API de operação, para a Engenharia ver todos os fluxos no portal. `GET /api/v1/fluxos` passa a aceitar `estado` opcional (`ativo`, `desligado`, `em_quarentena`, `bloqueado`) e devolve o `motivo` de cada fluxo. A rota nova `GET /api/v1/fluxos/resumo` conta os fluxos por transmissora e por família numa agregação só no MongoDB, junta o nome e o `ativa` do cadastro, e o domínio monta as linhas, o atraso e os totais. O contrato sobe para 0.3.0. Nada muda na coleta, no gateway nem no contrato de envio.

## Technical Context

**Language/Version**: C# 14 em .NET 10

**Primary Dependencies**: as da spec 008 (ASP.NET Core minimal APIs, MongoDB.Driver, Swagger UI servindo o YAML); nenhuma nova

**Storage**: MongoDB, coleções `fluxos` (leitura) e `transmissoras` (leitura); um índice novo `lista` em `fluxos`

**Testing**: xunit v3 (unidade do domínio do resumo), Testcontainers com MongoDB e `WebApplicationFactory` (integração), Reqnroll pt (aceitação com `api-de-operacao.feature`)

**Target Platform**: contêiner Linux; no local, o serviço `coletor` do compose na porta 8180

**Project Type**: serviço web com papéis (`coleta`, `gateway`, `operacao`)

**Performance Goals**: resumo em até 1 s no p95 com 100 mil fluxos (SC-003); a lista usa índice para cada filtro de estado

**Constraints**: o `Operacao` não usa MongoDB direto (teste de arquitetura); domínio com 100% de cobertura; nenhum dado de cliente em claro (RN88)

**Scale/Scope**: 1 rota nova e 1 rota mudada; centenas de transmissoras; até 100 mil fluxos no local

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Princípio (constituição 2.0.0) | Como o plano cumpre | Situação |
|---|---|---|
| I. `docs/` é a fonte da verdade | RN94 nova, UC17 e `api-de-operacao.md` atualizados, e os cenários no `.feature`, antes do código | ✅ |
| II. Regra oficial por padrão | Os nomes oficiais (`organisationId`, `consentId`, `resourceId`) continuam; o resto é campo próprio em português (T-11) | ✅ |
| III. Mede e envia; não julga | O resumo só conta fluxos; não calcula indicador regulatório | ✅ |
| IV. No caminho da chamada, com meta | O gateway não muda | ✅ |
| V. Contrato como única interface | O contrato de envio não muda; a API sobe MINOR, só com acréscimos | ✅ |
| VI. Privacidade por desenho | As duas leituras não trazem documento, conta nem pseudônimo | ✅ |
| VII. Testes primeiro | Cenários e testes de cada história antes do código; o domínio do resumo a 100% | ✅ |
| VIII. Tudo roda local | MongoDB do Testcontainers; portões com `tools/cobertura-no-docker.sh` | ✅ |
| IX. Simplicidade | Uma agregação, sem coleção nova nem cache; a mesma definição de vencido da saúde | ✅ |
| X. Anonimato | Bancos fictícios (Banco Estável, Banco Lento, Banco Alfa); varredura antes do commit | ✅ |

**Reavaliação depois da Fase 1:** o desenho não mudou nenhuma linha. O portão passa.

## Project Structure

### Documentation (this feature)

```text
specs/009-fluxos-e-resumo/
├── spec.md
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── contracts/interfaces-da-api.md
├── checklists/requirements.md
└── tasks.md
```

### Source Code (repository root)

```text
src/
├── OpenFinance.Coletor.Dominio/Fluxos/ResumoDosFluxos.cs      # contagens, linhas, atraso e totais (puro)
├── OpenFinance.Coletor.Coleta/Operacao/InterfacesDaApi.cs     # IFluxosParados vira IListaDeFluxos (+ ResumirAsync); FluxoConsultado ganha Motivo
├── OpenFinance.Coletor.Infra/Configuracao/ListaDeFluxosMongo.cs  # lista com estado opcional e a agregação do resumo
├── OpenFinance.Coletor.Infra/Coleta/Indices.cs                # índice lista { estado: 1, _id: 1 }
├── OpenFinance.Coletor.Operacao/Api/RotasDaApi.cs             # GET /fluxos (estado opcional) e GET /fluxos/resumo
└── OpenFinance.Coletor.Host/Operacao/ComposicaoDaOperacao.cs  # registro da lista

openapi/coletor-operacao.yaml                                  # 0.3.0

tests/
├── ...Unidade/Dominio/Fluxos/ResumoDosFluxosTests.cs
├── ...Integracao/Operacao/ApiDeOperacaoTests.cs               # FluxosTests: todos os estados, motivo, resumo
└── ...Aceitacao/Passos/OperacaoPassos.cs                      # cenários novos de api-de-operacao.feature
```

**Structure Decision:** segue a spec 008: rota no `Operacao`, interface na `Coleta`, MongoDB no `Infra`. A conta do resumo (atraso, totais, nome e `ativa` sem cadastro) fica no `Dominio`, para ter cobertura total e não depender do banco.

## Mudanças em `docs/` deste plano

| Arquivo | Mudança |
|---|---|
| [regras-de-negocio.md](../../docs/01-requisitos/regras-de-negocio.md) | RN94: a lista de todos os fluxos e o resumo por transmissora |
| [casos-de-uso/README.md](../../docs/01-requisitos/casos-de-uso/README.md) | UC17: o fluxo alternativo "fluxos parados" vira "fluxos e resumo" |
| [api-de-operacao.md](../../docs/01-requisitos/api-de-operacao.md) | Versão 0.3.0, a rota do resumo, o `estado` opcional e o `motivo` |
| [api-de-operacao.feature](../../docs/01-requisitos/gherkin/api-de-operacao.feature) | Cenários da lista sem filtro, do filtro `ativo` e do resumo |
| [modelo-de-dados.md](../../docs/04-dados/modelo-de-dados.md) | O índice `lista` em `fluxos` |
| [sequencia-de-specs.md](../../docs/07-gerenciamento/sequencia-de-specs.md) | A linha da spec 009 e o andamento |

## Riscos desta spec

| Risco | Mitigação |
|---|---|
| O BFF de hoje quebrar com o valor `desligado` ou o campo `motivo` | Só acréscimos; o BFF manda sempre `estado` parado hoje, e ali nada muda; a resposta ao back-office cita o valor novo |
| O resumo e a saúde contarem vencidos diferente | A mesma condição da saúde, copiada para uma função só no `Infra` e usada pelas duas agregações; teste compara os dois números |
| A lista sem filtro ficar lenta | Ordem por `_id` com o índice do `_id`; com `estado`, o índice `lista` |

## Complexity Tracking

Nenhuma violação.
