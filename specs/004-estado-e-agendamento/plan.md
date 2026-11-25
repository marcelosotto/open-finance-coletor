# Implementation Plan: Estado e agendamento

**Branch**: `004-estado-e-agendamento` | **Date**: 2026-11-25 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/004-estado-e-agendamento/spec.md`

## Summary

O papel `coleta` ganha o estado e o agendamento da coleta ativa ([UC03](../../docs/01-requisitos/casos-de-uso/README.md#uc03), [UC04](../../docs/01-requisitos/casos-de-uso/README.md#uc04)):

- **Base de consentimentos:** vem dos eventos do tópico de consentimentos. Uma conferência confere a base com a lista do sistema de consentimentos: de hora em hora, só o que mudou; uma vez por dia, a lista inteira. Só o estado `REJECTED` revoga, e vale a versão mais nova pelo `atualizadoEm`. O documento vira pseudônimo na chegada.
- **Fluxos:** um por recurso × fluxo ligado, mais o fluxo `recursos` de cada consentimento. Nascem da configuração e do resultado da API de Recursos.
- **Agendador:** um laço por transmissora, com claim atômico de até 50 fluxos e lease de 2 min. O lease é renovado a cada 30 s e tem um número que serve de cerca. A execução do fluxo fica atrás de uma interface, que a spec 005 implementa.
- **Gateway:** o da spec 003 passa a ler a base no MongoDB, no lugar do arquivo de teste.

## Technical Context

**Language/Version**: C# com .NET 10.

**Primary Dependencies**: novas, `Confluent.Kafka` e `Testcontainers.Redpanda` ([R2](research.md#r2-cliente-kafka)). Já presentes: `MongoDB.Driver`, `IOptionsMonitor`, `TimeProvider` e `FakeTimeProvider`, `HttpClient` e OpenTelemetry.

**Storage**: MongoDB, com as coleções `consentimentos`, `fluxos`, `conferencias` e `travas` ([data-model.md](data-model.md)). Kafka (Redpanda no local), com o tópico `consentimentos`.

**Testing**:
- **Unidade:** domínio a 100%, com a leitura do objeto, a versão mais nova, a agenda da conferência, o plano de fluxos, a elegibilidade e o vencimento.
- **Integração:** MongoDB e Redpanda pelo Testcontainers, com a lista falsa e uma execução falsa:
  - claim concorrente com 3 agendadores e 10.000 fluxos;
  - lease vencido e gravação recusada;
  - transmissora lenta;
  - consumo com offset depois da gravação;
  - conferência com falha no meio;
  - troca de chave;
  - registro do gateway no MongoDB.
- **Aceitação:** Reqnroll com `agendamento-e-lease.feature`.
- **Arquitetura:** o `Dominio` sem banco e sem Kafka, e a `Coleta` sem MongoDB nem Kafka (só interfaces).
- **Carga:** lista inteira com 600.000 itens, fora do CI.

**Target Platform**: contêiner Linux, papel `coleta`, em várias instâncias.

**Project Type**: serviço de segundo plano no `Host`, com bibliotecas (`Dominio`, `Coleta`, `Infra`) e uma ferramenta de linha de comando.

**Performance Goals**:
- 0 claims duplicados com 3 instâncias (SC-001);
- volta em até 2 min 10 s depois da queda de uma instância (SC-002);
- revogação em até 10 s pelo evento (SC-003);
- lista inteira de 600 mil em até 30 min, e conferência do que mudou com 10 mil em até 1 min (SC-004);
- transmissora rápida pega em até 10 s com a lenta ocupada (SC-005).

**Constraints**:
- nenhum documento nem conta em claro no MongoDB, nos logs ou nos traces;
- só o `Pseudonimo` lê a chave;
- o gateway só lê a base;
- a gravação do resultado nunca desbloqueia um fluxo;
- uma página da lista é gravada ao chegar, sem juntar 600 mil em memória.

**Scale/Scope**: 600.000 consentimentos, até alguns milhões de fluxos e dezenas de transmissoras. Quatro coleções, três projetos com código novo (`Dominio`, `Coleta`, `Infra`), dois comandos de ferramenta e uma feature Gherkin.

Nenhum "NEEDS CLARIFICATION" ficou aberto: [research.md](research.md) resolve todos os pontos.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Princípio (constituição 2.0.0) | Como o plano cumpre | Situação |
|---|---|---|
| I. `docs/` é a fonte da verdade | Tudo cita UC03, UC04, RN11, RN12, RN18, RN18a, RN20 a RN23, RN71, RN76, RN77, ADR-011 e o contrato de consentimentos. A conferência do que mudou entrou em `docs/` no clarify, antes do plano. Os campos novos das coleções entram no modelo de dados neste commit | ✅ |
| II. Regra oficial por padrão | Estados, `rejection`, permissões e status de recurso com os nomes oficiais. A rejeição é final, como na API de Consentimentos | ✅ |
| III. Mede e envia; não julga | O agendador não julga dado: só decide quando um fluxo roda | ✅ |
| IV. No caminho da chamada, com meta | O gateway continua lendo um cache de 5 min. A consulta ao MongoDB fica em segundo plano, no processador da captura, como na spec 003 | ✅ |
| V. Contrato como única interface | Nenhum evento novo no contrato de envio. O contrato de consentimentos é de entrada, versionado pela ADR-011 e lido com campos desconhecidos ignorados | ✅ |
| VI. Privacidade por desenho | O pseudônimo é feito na chegada, sem guardar nem logar o JSON bruto. Um teste percorre o MongoDB, os logs e os traces em busca dos valores em claro (SC-006) | ✅ |
| VII. Testes primeiro | Os cenários Gherkin aprovados já estão em `docs/`; as tarefas põem os testes antes do código, e o domínio fica a 100% | ✅ |
| VIII. Tudo roda local | Redpanda com o tópico, ferramenta de eventos e Simulator no compose. Os testes usam Testcontainers e a lista falsa, sem depender do Simulator | ✅ |
| IX. Simplicidade | Duas dependências novas, as duas necessárias: não havia cliente Kafka. Nenhuma biblioteca de agendamento: o laço usa `TimeProvider` e o MongoDB | ✅ |
| X. Anonimato | Bancos e clientes fictícios. O Simulator sobe com uma receptora de nome fictício. Varredura antes do commit | ✅ |

**Reavaliação depois da Fase 1:** o desenho em [data-model.md](data-model.md) e [contracts/](contracts/) não mudou nenhuma linha da tabela acima. O portão passa.

## Project Structure

### Documentation (this feature)

```text
specs/004-estado-e-agendamento/
├── spec.md
├── plan.md                                   # este arquivo
├── research.md                               # Fase 0
├── data-model.md                             # Fase 1
├── quickstart.md                             # Fase 1
├── contracts/                                # Fase 1
│   ├── interfaces-da-coleta.md               # interfaces e configuração
│   └── ferramenta-de-consentimentos.md       # comandos de teste
├── checklists/requirements.md
└── tasks.md                                  # Fase 2 (/speckit-tasks)
```

### Source Code (repository root)

```text
src/
├── OpenFinance.Coletor.Dominio/
│   ├── Consentimentos/   # Consentimento, LeituraDoConsentimento, VersaoMaisNova, AgendaDaConferencia
│   ├── Fluxos/           # PlanoDeFluxos, FluxoDesejado, ConfiguracaoDeFluxos, Familias
│   └── Agendamento/      # Elegibilidade, Vencimento, Lease
├── OpenFinance.Coletor.Coleta/
│   ├── Consentimentos/   # interfaces, ConsumoDeEventos, Conferencia, AplicacaoDeRecursos, MetricasDaColeta
│   ├── Fluxos/           # ReconciliadorDaConfiguracao
│   └── Agendamento/      # Supervisor, LacoDaTransmissora, IExecucaoDeFluxo
├── OpenFinance.Coletor.Infra/
│   ├── Consentimentos/   # BaseDeConsentimentosMongo, FonteKafka, ListaHttp, RegistroDeConsentimentosMongo, TravaMongo
│   └── Fluxos/           # RepositorioDeFluxosMongo, Indices
└── OpenFinance.Coletor.Host/
    └── Coleta/           # ComposicaoDaColeta (papel coleta), opções e validação

tools/OpenFinance.Coletor.Ferramentas/Comandos/   # + ConsentimentosExemplo, ConsentimentosPublicar

tests/
├── Compartilhado/        # + ListaFalsa, ExecucaoFalsa, consentimentos fictícios
├── ...Unidade/           # + Dominio/Consentimentos, Fluxos, Agendamento
├── ...Integracao/        # + Coleta/ (Mongo e Redpanda pelo Testcontainers)
├── ...Aceitacao/         # + agendamento-e-lease.feature e AgendamentoPassos
└── ...Arquitetura/       # + regras da Coleta e do Dominio

docker-compose.yml        # + topico-consentimentos (rpk), simulator (perfil simulator), variáveis da coleta
```

**Structure Decision:** as regras ficam no `Dominio`, puro e 100% coberto. A orquestração fica na `Coleta`, que só conhece interfaces. O MongoDB, o Kafka e o HTTP ficam na `Infra`, como o buffer durável da spec 002. O `Host` liga tudo no papel `coleta`. O gateway continua na `Captura`, que só ganha uma implementação nova do `IRegistroDeConsentimentos`, na `Infra`.

## Mudanças em `docs/` deste plano

| Arquivo | Mudança |
|---|---|
| [requisitos.md](../../docs/01-requisitos/requisitos.md) | A RNF12 passa a dizer que a configuração começa a valer em 30 s, e que ligar um fluxo cria os fluxos em lotes, em até 10 min |
| [modelo-de-dados.md](../../docs/04-dados/modelo-de-dados.md) | Nas coleções `consentimentos` e `fluxos`, os campos novos: `leaseNumero`, o estado `desligado`, as cópias para o claim e `recursos`. Entram também as coleções `conferencias` e `travas` |
| [agendamento-e-lease.feature](../../docs/01-requisitos/gherkin/agendamento-e-lease.feature) | Tag `@spec-005` nos cenários de RN10, RN13 a RN17 e RN19 (FR-025) |

## Riscos desta spec

| Risco | Mitigação |
|---|---|
| O sistema de consentimentos não aceitar o contrato ou o filtro `atualizadoDesde` ([Q20](../../docs/07-gerenciamento/perguntas.md#q20), R19) | A leitura fica atrás de `IListaDeConsentimentos` e `IFonteDeEventosDeConsentimento`. Sem o filtro, a conferência de hora em hora cai para a lista inteira com `Coletor:Consentimentos:Conferencia:SemFiltro = true` |
| O claim com 50 `findOneAndUpdate` ficar lento com milhões de fluxos | O índice `{ transmissora, proximoVencimento }` atende o filtro. O teste com 10.000 fluxos mede o tempo, e o teto é configurável |
| Relógios diferentes entre as instâncias e a fonte | A folga de 10 min no `atualizadoDesde`, e a lista inteira diária como rede. O lease tem cerca por número, não por relógio |
| O Simulator mudar a rota da lista | Os testes usam a lista falsa com o contrato. O Simulator entra só no quickstart, em perfil próprio |
| Ligar um fluxo novo percorrer 600 mil consentimentos | Lotes de 1.000 em segundo plano. A mudança começa a valer em 30 s, e os fluxos existem para todos em até 10 min (SC-007, RNF12) |

## Complexity Tracking

Nenhuma violação da constituição. As duas dependências novas estão justificadas no princípio IX da tabela acima.
