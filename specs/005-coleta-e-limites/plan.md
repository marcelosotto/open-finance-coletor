# Implementation Plan: Coleta e limites

**Branch**: `005-coleta-e-limites` | **Date**: 2026-11-25 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/005-coleta-e-limites/spec.md`

## Summary

A spec 005 entrega a execução de fluxo que o agendador da spec 004 chama ([UC05](../../docs/01-requisitos/casos-de-uso/README.md#uc05), [UC06](../../docs/01-requisitos/casos-de-uso/README.md#uc06)):

- **Chamada:** pelo proxy do fornecedor, com o token do proxy reutilizado e renovado.
- **Janela:** sai da data coberta.
- **Limites:** uma ficha de TPM por minuto cheio no Redis, e a cota reservada antes da primeira página, com os tetos de 20% e 70%.
- **Paginação:** oficial, com o `links.next` repassado ao proxy sem mudança.
- **Envio:** cada página vai ao buffer durável, e a data coberta avança só com o aceite dos dois ingestores.
- **Gateway:** passa a contar o consumo dos produtos na mesma cota.
- **Base de transações:** gravada no ClickHouse pela interface HTTP, desligada em produção até o jurídico.

## Technical Context

**Language/Version**: C# com .NET 10.

**Primary Dependencies**: nenhuma nova em produção ([R10](research.md#r10-base-de-transações)). O Redis (`StackExchange.Redis`), o MongoDB e o `HttpClient` já estão no projeto. Nos testes entra o `Testcontainers.ClickHouse`.

**Storage**:
- **Redis:** TPM, freio e cota.
- **MongoDB:** `fluxos.dataCoberta` e o registro de aceites da spec 002.
- **ClickHouse:** `transacoes`.

**Testing**:
- **Unidade:** a janela, as rotas, a próxima página, os desfechos, as faixas de TPM, os tetos e o mês da cota (domínio a 100%), e a execução com fakes.
- **Integração:**
  - o TPM e a cota no Redis com várias instâncias;
  - a execução contra o banco falso, com o MongoDB, o envio durável e os ingestores falsos;
  - o token OAuth2 com o emissor falso;
  - a base de transações no ClickHouse;
  - a contagem do gateway.
- **Aceitação:** Reqnroll com `cota-e-limites.feature`, `paginacao.feature` e os `@spec-005`.

**Target Platform**: contêiner Linux, papel `coleta` (execução) e `gateway` (contagem).

**Project Type**: serviço de segundo plano.

**Performance Goals**:
- 900 requisições por minuto por transmissora × endpoint, somando as instâncias (SC-001);
- coleta de 3 páginas em até 30 s no local (SC-006);
- memória estável numa paginação de 100 páginas (SC-004).

**Constraints**:
- nenhum token, documento nem conta em claro em evento, log, Redis, MongoDB ou ClickHouse;
- a contagem do gateway nunca muda a chamada nem a atrasa;
- a coleta nunca chama o banco direto.

**Scale/Scope**: os quatro fluxos da tabela mais o `recursos`; 6 histórias; 2 features novas e 4 com cenários destravados.

Nenhum "NEEDS CLARIFICATION" ficou aberto.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Princípio (constituição 2.0.0) | Como o plano cumpre | Situação |
|---|---|---|
| I. `docs/` é a fonte da verdade | UC05, UC06 e UC15 foram aprovados antes da spec; RN19 e RN47 foram ajustadas e a Q21 entrou. Os cenários de RN35 e RN38 foram corrigidos antes da spec. O ADR-007 (TPM por minuto) e o ADR-010 (`links.next` pelo proxy) ganham nota neste commit | ✅ |
| II. Regra oficial por padrão | TPM, cota, paginação, janela, filtros, timeout de 15 s e status 408 seguem a regra oficial. O `next` chega ao banco sem mudança: só a entrada é o proxy | ✅ |
| III. Mede e envia; não julga | A coleta entrega as páginas como vieram e não deduplica (RN15) | ✅ |
| IV. No caminho da chamada, com meta | A contagem do gateway roda no processador em segundo plano, nunca no repasse | ✅ |
| V. Contrato como única interface | Os eventos são os da spec 002, sem campo novo; a origem `coleta` e o `correlationId` já existem | ✅ |
| VI. Privacidade por desenho | O token do proxy fica só em memória e nunca é logado. As chaves do Redis e a base de transações usam o `documentHash`. Há um teste que procura valores em claro em todas as saídas (SC-005) | ✅ |
| VII. Testes primeiro | As features entram antes do código nas tarefas; o domínio fica a 100% | ✅ |
| VIII. Tudo roda local | O Simulator entra no compose como proxy, com o ClickHouse; os testes usam o Testcontainers e o banco falso | ✅ |
| IX. Simplicidade | Nenhuma dependência nova em produção: ClickHouse por HTTP e OAuth2 com `HttpClient` | ✅ |
| X. Anonimato | Bancos e clientes fictícios; o fornecedor nunca é nomeado. Varredura antes do commit | ✅ |

**Reavaliação depois da Fase 1:** o desenho não mudou nenhuma linha da tabela. O portão passa.

## Project Structure

### Documentation (this feature)

```text
specs/005-coleta-e-limites/
├── spec.md
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── contracts/interfaces-da-coleta-ativa.md
├── checklists/requirements.md
└── tasks.md
```

### Source Code (repository root)

```text
src/
├── OpenFinance.Coletor.Dominio/Coleta/      # Janela, RotasDaColeta, ProximaPagina, DesfechoDaColeta, FaixaDeTpm, TetosDaCota, MesDaCota, ResumoDaPaginacao
├── OpenFinance.Coletor.Coleta/Execucao/     # interfaces, ExecucaoDaColeta (IExecucaoDeFluxo), Paginacao, EsperaDoAceite, opções e métricas
├── OpenFinance.Coletor.Captura/Gateway/     # + IContagemDeConsumo no ProcessadorDeCaptura; MontadorDeEventos com correlationId
├── OpenFinance.Coletor.Infra/Coleta/        # ClienteDoProxy, TokenFixo, TokenOAuth2, LimiteDeTrafegoRedis, CotaRedis, BaseDeTransacoesClickHouse, QcaMongo
└── OpenFinance.Coletor.Host/Coleta/         # registra a execução e a contagem

tests/
├── Compartilhado/Coleta/                    # + BancoFalso, EmissorDeTokenFalso
├── ...Unidade/Dominio/Coleta/, ...Unidade/Coleta/
├── ...Integracao/Coleta/                    # TPM, cota, execução, token, base de transações, contagem
└── ...Aceitacao/                            # + cota-e-limites.feature, paginacao.feature, CotaPassos, PaginacaoPassos

docker-compose.yml                           # coleta e gateway apontam para o Simulator no perfil simulator; base de transações ligada
```

**Structure Decision:** o domínio puro fica no `Dominio`, a orquestração na `Coleta` só com interfaces, e o Redis, o HTTP, o MongoDB e o ClickHouse no `Infra`. O gateway ganha só uma interface de contagem.

## Mudanças em `docs/` deste plano

| Arquivo | Mudança |
|---|---|
| [ADR-007](../../docs/05-adr/ADR-007-tpm-e-cota.md) | O TPM vira um contador por minuto cheio no Redis, no lugar do token bucket ([R5](research.md#r5-tpm-no-redis)) |
| [ADR-010](../../docs/05-adr/ADR-010-gateway-de-medicao.md) | Nota: o `links.next` do banco é repassado ao proxy com o mesmo caminho e a mesma consulta ([R3](research.md#r3-o-linksnext-pelo-proxy)) |
| [modelo-de-dados.md](../../docs/04-dados/modelo-de-dados.md) | As chaves do Redis e a tabela `transacoes` |

## Riscos desta spec

| Risco | Mitigação |
|---|---|
| O Simulator não mesclado a tempo | O banco falso cobre o CI; o quickstart com o Simulator espera o merge |
| O token real do proxy diferente do OAuth2 previsto ([Q21](../../docs/07-gerenciamento/perguntas.md#q21)) | A interface `ITokenDoProxy` isola a troca |
| O aceite demorar e segurar o lease | A espera renova o lease e tem prazo de 15 min; passou, `falha_no_envio` |
| O fuso da virada do mês diferente de Brasília ([PA02](../../docs/01-requisitos/regras-de-negocio.md#pa02)) | O fuso é configurável |

## Complexity Tracking

Nenhuma violação da constituição.
