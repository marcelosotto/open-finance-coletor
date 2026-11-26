# Implementation Plan: Saúde e operação

**Branch**: `007-saude-e-operacao` | **Date**: 2026-11-25 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/007-saude-e-operacao/spec.md`

## Summary

A spec 007 dá ao Coletor o lado dele do [UC10](../../docs/01-requisitos/casos-de-uso/README.md#uc10): o que ele grava e calcula para a saúde. As telas do menu Coletor ficam no back-office, e a API HTTP, na spec 008.

- **Sinal de vida:** todas as instâncias gravam `instancias` a cada 30 s e a parada no desligamento ([R2](research.md#r2-o-sinal-de-vida)).
- **Contagens:** um `MeterListener` ouve os contadores que já existem e soma por minuto no Redis ([R1](research.md#r1-de-onde-vêm-as-contagens-por-minuto)).
- **Foto e alertas:** no papel `coleta`, a cada minuto, quem ganhar a trava do minuto grava a foto e confere os alertas ([R3](research.md#r3-a-trava-do-minuto) a [R5](research.md#r5-abrir-e-resolver-alertas)).
- **Cálculo:** o `PainelDeSaude` junta MongoDB e Redis, e o domínio decide cores, motivo e alertas ([R6](research.md#r6-o-cálculo-da-saúde)).
- **Ferramenta:** os comandos `saude`, `saude series` e `saude alertas` ([R8](research.md#r8-a-ferramenta)).

## Technical Context

**Language/Version**: C# com .NET 10.

**Primary Dependencies**: nenhuma nova. `System.Diagnostics.Metrics.MeterListener`, MongoDB e StackExchange.Redis já estão no projeto.

**Storage**: MongoDB: `instancias`, `fotos_de_saude`, `alertas` e `travas`; Redis: `saude:{minuto}`.

**Testing**:
- **Unidade:** o semáforo, o motivo, a taxa, a instância ativa, as condições de alerta e a janela da série (domínio a 100%); o ouvinte das métricas, o painel e a foto com fakes.
- **Integração:** o sinal de vida, as contagens no Redis, a foto com três instâncias, os alertas com o índice único, a agregação dos fluxos e os comandos da ferramenta, com Testcontainers.
- **Aceitação:** Reqnroll com `saude-do-coletor.feature`.

**Target Platform**: contêiner Linux, todos os papéis; ferramenta na linha de comando.

**Project Type**: serviço de segundo plano e ferramenta.

**Performance Goals**: `saude` em até 2 s com 100 mil fluxos (SC-005); o callback do ouvinte só soma em memória.

**Constraints**: nenhuma falha da saúde muda a coleta, o gateway ou o envio; nenhum dado de cliente nos registros da saúde.

**Scale/Scope**: 4 histórias; 1 feature ligada; 3 comandos; 2 dimensões e 1 contador novos.

Nenhum "NEEDS CLARIFICATION" ficou aberto.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Princípio (constituição 2.0.0) | Como o plano cumpre | Situação |
|---|---|---|
| I. `docs/` é a fonte da verdade | UC10 aprovado antes da spec; o modelo de dados já tinha `instancias`, `fotos_de_saude`, `alertas` e `travas` | ✅ |
| II. Regra oficial por padrão | A saúde é regra de produto (RN80 a RN83, RN89); nada oficial muda | ✅ |
| III. Mede e envia; não julga | A saúde lê e conta; não muda fluxo nem evento | ✅ |
| IV. No caminho da chamada, com meta | O gateway só ganha o ouvinte das métricas, que soma em memória | ✅ |
| V. Contrato como única interface | Nenhum campo novo no contrato de envio | ✅ |
| VI. Privacidade por desenho | Contagens, fotos e alertas guardam números e `organisationId`, nunca documento, conta, pseudônimo ou token | ✅ |
| VII. Testes primeiro | Feature e testes antes do código em cada história; domínio a 100% | ✅ |
| VIII. Tudo roda local | MongoDB e Redis do compose e do Testcontainers | ✅ |
| IX. Simplicidade | Ouvinte das métricas no lugar de uma interface nova em três projetos; trava por insert | ✅ |
| X. Anonimato | Bancos e pessoas fictícios; varredura antes do commit | ✅ |

**Reavaliação depois da Fase 1:** o desenho não mudou nenhuma linha. O portão passa.

## Project Structure

### Documentation (this feature)

```text
specs/007-saude-e-operacao/
├── spec.md
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── contracts/interfaces-da-saude.md
├── checklists/requirements.md
└── tasks.md
```

### Source Code (repository root)

```text
src/
├── OpenFinance.Coletor.Dominio/Saude/       # Instancia, Semaforo, LimitesDoSemaforo, CondicoesDeAlerta, JanelaDaSerie
├── OpenFinance.Coletor.Coleta/Saude/        # interfaces, PainelDeSaude, FotoDoMinuto (serviço de fundo), OpcoesDaSaude
├── OpenFinance.Coletor.Coleta/              # MetricasDaColeta: transmissora em coletas e requisicoes; coletor.agendamento.ciclos
├── OpenFinance.Coletor.Infra/Saude/         # OuvinteDasMetricas, ContagensRedis, InstanciasMongo, SinalDeVida, LeituraDaSaudeMongo, FotosMongo, AlertasMongo, IndicesDaSaude
└── OpenFinance.Coletor.Host/                # composição em todos os papéis; a foto só no papel coleta

tools/OpenFinance.Coletor.Ferramentas/Comandos/Saude.cs   # saude, saude series, saude alertas

tests/
├── ...Unidade/Dominio/Saude/                # SemaforoTests, CondicoesDeAlertaTests, InstanciaTests, JanelaDaSerieTests
├── ...Unidade/Coleta/Saude/                 # PainelDeSaudeTests, FotoDoMinutoTests
├── ...Unidade/Saude/                        # OuvinteDasMetricasTests
├── ...Integracao/Saude/                     # SinalDeVidaTests, ContagensRedisTests, FotosTests, AlertasTests, LeituraDaSaudeTests
├── ...Integracao/Ferramentas/               # SaudeTests
└── ...Aceitacao/                            # + saude-do-coletor.feature, SaudePassos
```

**Structure Decision:** a regra fica no `Dominio`; o cálculo e a foto ficam na `Coleta`, só com interfaces, para a API da spec 008 usar os mesmos; MongoDB, Redis e o ouvinte ficam no `Infra`. A captura não muda de dependência.

## Mudanças em `docs/` deste plano

| Arquivo | Mudança |
|---|---|
| [modelo-de-dados.md](../../docs/04-dados/modelo-de-dados.md) | Campos de `instancias` (`papeis`, `ultimoCicloEm`), a foto com `transmissoras[]` e `buffer`, o índice único dos alertas abertos, a trava do minuto com `expiraEm` e a chave `saude:{minuto}` no Redis |
| [docs/08-operacao/README.md](../../docs/08-operacao/README.md) | Seção de saúde: métricas novas, os tipos de alerta, `Coletor:Saude` e os comandos `saude` |
| [README.md](../../README.md) | A spec 007 e os comandos `saude` |

## Riscos desta spec

| Risco | Mitigação |
|---|---|
| O callback do ouvinte pesar no gateway | Só soma num dicionário concorrente; um teste de unidade mede que ele não aloca por chamada repetida |
| Redis fora do ar | O despejo loga e descarta; a saúde mostra zero; a coleta segue |
| Duas instâncias abrindo o mesmo alerta | Índice único parcial; a chave repetida é ignorada |
| Relógios das instâncias diferentes | O minuto é o do relógio de cada instância; diferenças de segundos só mudam o minuto da contagem |

## Complexity Tracking

Nenhuma violação.
