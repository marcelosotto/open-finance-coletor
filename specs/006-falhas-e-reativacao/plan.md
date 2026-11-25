# Implementation Plan: Falhas e reativação

**Branch**: `006-falhas-e-reativacao` | **Date**: 2026-11-25 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/006-falhas-e-reativacao/spec.md`

## Summary

A spec 006 dá consequência aos desfechos da coleta da spec 005 e devolve à operação o controle dos fluxos ([UC07](../../docs/01-requisitos/casos-de-uso/README.md#uc07), [UC08](../../docs/01-requisitos/casos-de-uso/README.md#uc08), [UC12](../../docs/01-requisitos/casos-de-uso/README.md#uc12)):

- **Política de desfecho:** uma função do domínio decide a contagem de falhas, o backoff com variação, a quarentena e o bloqueio ([R1](research.md#r1-onde-a-política-de-desfecho-roda)).
- **Gravação:** uma só atualização com a cerca do lease grava o desfecho e o estado novo ([R2](research.md#r2-a-gravação-do-estado-com-a-cerca)).
- **Respostas do banco:** a execução separa o 401 do proxy do 401 do banco e lê os códigos do 403 e do 422 ([R4](research.md#r4-o-401-do-proxy-e-o-401-do-banco), [R5](research.md#r5-os-códigos-de-erro-do-corpo)).
- **Reativação:** um serviço que confere o consentimento na transmissora e grava a auditoria ([R7](research.md#r7-a-conferência-do-consentimento-na-reativação)).
- **Configuração:** a configuração de fluxos e as versões desligadas vão para o MongoDB, com versão e histórico, relidas a cada 30 s ([R6](research.md#r6-a-configuração-de-fluxos-no-mongodb)).
- **Operação:** quatro comandos `fluxos` na ferramenta ([R8](research.md#r8-a-ferramenta-de-operação)).

## Technical Context

**Language/Version**: C# com .NET 10.

**Primary Dependencies**: nenhuma nova. MongoDB, Redis e `HttpClient` já estão no projeto.

**Storage**: MongoDB: `fluxos` (campos novos), `auditoria`, `configuracao` e `historico`.

**Testing**:
- **Unidade:** a política de desfecho, o backoff, a variação, os códigos de erro (domínio a 100%); a gravação do resultado e a reativação com fakes.
- **Integração:** a gravação com a cerca e as transições no MongoDB; a execução contra o banco falso com 401, 403 e 422; a reativação com o banco falso respondendo o consentimento; a configuração no MongoDB com duas instâncias; os comandos da ferramenta.
- **Aceitação:** Reqnroll com `falhas-e-quarentena.feature` e os cenários de configuração de `agendamento-e-lease.feature`.

**Target Platform**: contêiner Linux, papel `coleta`; ferramenta de operação na linha de comando.

**Project Type**: serviço de segundo plano e ferramenta.

**Performance Goals**: a configuração nova vale em até 30 s (SC-004); a reativação de 40 fluxos termina em segundos no local.

**Constraints**: a gravação de quem perdeu o lease nunca muda nada; nenhum dado de cliente na auditoria, no histórico ou nos logs.

**Scale/Scope**: 4 histórias; 1 feature nova ligada e 2 cenários destravados; 4 comandos.

Nenhum "NEEDS CLARIFICATION" ficou aberto.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Princípio (constituição 2.0.0) | Como o plano cumpre | Situação |
|---|---|---|
| I. `docs/` é a fonte da verdade | UC07, UC08 e UC12 aprovados antes da spec; o modelo de dados já tinha `auditoria`, `configuracao` e `historico`. Os cenários novos de `falhas-e-quarentena.feature` entram antes do código | ✅ |
| II. Regra oficial por padrão | Os códigos do 403 e do 422 e o `GET /consents/{consentId}` são os oficiais. O backoff e a quarentena são regra de produto (RN50, RN51) | ✅ |
| III. Mede e envia; não julga | Nada muda nos eventos; a política só agenda | ✅ |
| IV. No caminho da chamada, com meta | O gateway não muda | ✅ |
| V. Contrato como única interface | Nenhum campo novo no contrato de envio | ✅ |
| VI. Privacidade por desenho | Auditoria e histórico guardam estado e configuração, nunca documento, conta ou token | ✅ |
| VII. Testes primeiro | A feature e os testes vêm antes do código em cada história; o domínio fica a 100% | ✅ |
| VIII. Tudo roda local | MongoDB do compose e do Testcontainers; a ferramenta roda contra o compose | ✅ |
| IX. Simplicidade | Releitura por tempo no lugar de change streams; sem dependência nova | ✅ |
| X. Anonimato | Bancos e pessoas fictícios; varredura antes do commit | ✅ |

**Reavaliação depois da Fase 1:** o desenho não mudou nenhuma linha da tabela. O portão passa.

## Project Structure

### Documentation (this feature)

```text
specs/006-falhas-e-reativacao/
├── spec.md
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── contracts/interfaces-de-falhas-e-reativacao.md
├── checklists/requirements.md
└── tasks.md
```

### Source Code (repository root)

```text
src/
├── OpenFinance.Coletor.Dominio/Coleta/      # + PoliticaDeDesfecho, ReacaoAoDesfecho, CodigosDeErro; DesfechoDaColeta com os desfechos novos
├── OpenFinance.Coletor.Dominio/Fluxos/      # ConfiguracaoDeFluxos com VersoesDesligadas; MotivosDoFluxo novos
├── OpenFinance.Coletor.Coleta/Agendamento/  # FluxoPego e ResultadoDaExecucao; o laço aplica a política
├── OpenFinance.Coletor.Coleta/Execucao/     # 401, 403 e 422 com os códigos; versões desligadas pela configuração de fluxos
├── OpenFinance.Coletor.Coleta/Operacao/     # ReativacaoDeFluxos, ConfiguracaoDosFluxos, interfaces e métricas
├── OpenFinance.Coletor.Infra/Fluxos/        # gravação com a política, ListarAsync, ReativarAsync, AuditoriaMongo, RepositorioDaConfiguracaoMongo
├── OpenFinance.Coletor.Infra/Coleta/        # ConsentimentoNaTransmissora pelo proxy
└── OpenFinance.Coletor.Host/Coleta/         # ConfiguracaoDeFluxosDoMongo com a semente e a releitura

tools/OpenFinance.Coletor.Ferramentas/Comandos/Fluxos.cs   # fluxos listar, reativar, configuracao, configurar

tests/
├── Compartilhado/Coleta/                    # BancoFalso com 401 no envelope, 403 e 422 com código, e o consentimento
├── ...Unidade/Dominio/Coleta/               # PoliticaDeDesfechoTests, CodigosDeErroTests
├── ...Integracao/Coleta/                    # FalhasNaColetaTests, ReativacaoTests, ConfiguracaoNoMongoTests
├── ...Integracao/Ferramentas/               # FluxosTests
└── ...Aceitacao/                            # + falhas-e-quarentena.feature, FalhasPassos
```

**Structure Decision:** a regra fica no `Dominio`; os serviços de operação ficam na `Coleta`, só com interfaces, para a API da spec 008 usar os mesmos; o MongoDB e o HTTP ficam no `Infra`.

## Mudanças em `docs/` deste plano

| Arquivo | Mudança |
|---|---|
| [falhas-e-quarentena.feature](../../docs/01-requisitos/gherkin/falhas-e-quarentena.feature) | Cenários do 401 do proxy, do `falha_no_envio`, do fluxo desligado, da reativação de fluxo ativo e do fluxo desligado reativado |
| [agendamento-e-lease.feature](../../docs/01-requisitos/gherkin/agendamento-e-lease.feature) | Cenários da versão da configuração e do histórico |
| [modelo-de-dados.md](../../docs/04-dados/modelo-de-dados.md) | `motivo` e os campos de `configuracao` e `historico` como no [data-model](data-model.md) |
| [docs/08-operacao/README.md](../../docs/08-operacao/README.md) | Métricas, alertas e os comandos `fluxos` |

## Riscos desta spec

| Risco | Mitigação |
|---|---|
| O fornecedor real devolver o 401 do proxy no envelope do Open Finance ([Q18](../../docs/07-gerenciamento/perguntas.md#q18)) | O pior caso bloqueia fluxos que a reativação devolve; a recusa do token também é contada |
| Duas mudanças de configuração ao mesmo tempo | A gravação é condicional à versão |
| A semente gravada por duas instâncias ao subir | `SemearAsync` é um insert com `_id` fixo; a segunda perde e lê a primeira |

## Complexity Tracking

Nenhuma violação da constituição.
