# Sequência de specs (Spec Kit)

Relacionados: [casos de uso](../01-requisitos/casos-de-uso/README.md) · [cenários Gherkin](../01-requisitos/gherkin/) · [insumo da constituição](insumo-da-constituicao.md) · [perguntas](perguntas.md)

**Antes de rodar:** aprovar os casos de uso da spec e responder as perguntas da coluna "Bloqueada por".

| # | Spec | Casos de uso | Cenários Gherkin | Depende de | Bloqueada por | Comando |
|---|---|---|---|---|---|---|
| 001 | `fundacao-e-catalogo` | [UC11](../01-requisitos/casos-de-uso/README.md#uc11) | — | — | [Q07](perguntas.md#q07) | `/speckit-specify Fundação e catálogo: solução .NET 10, CI com cobertura, catálogo de endpoints das specs oficiais fixadas por commit e teste da tabela oficial. Usar docs/. Nome curto: fundacao-e-catalogo` |
| 002 | `contrato-e-caixa-de-saida` | [UC09](../01-requisitos/casos-de-uso/README.md#uc09), [UC14](../01-requisitos/casos-de-uso/README.md#uc14) | gravacao-e-entrega, contrato-de-saida | 001 | [Q04](perguntas.md#q04), [Q09](perguntas.md#q09), [Q10](perguntas.md#q10) | `/speckit-specify Contrato e caixa de saída: eventos, JSON Schema, eventId, caixa durável, enviador com retry e backpressure. Usar docs/ e os .feature gravacao-e-entrega e contrato-de-saida. Nome curto: contrato-e-caixa-de-saida` |
| 003 | `captura-de-trafego` | [UC01](../01-requisitos/casos-de-uso/README.md#uc01), [UC02](../01-requisitos/casos-de-uso/README.md#uc02), [UC13](../01-requisitos/casos-de-uso/README.md#uc13) | captura-de-trafego, privacidade | 002 | [Q02](perguntas.md#q02), [Q03](perguntas.md#q03) | `/speckit-specify Captura de tráfego: adaptadores, API de captura, pseudônimo HMAC e retirada de credenciais. Usar docs/ e os .feature captura-de-trafego e privacidade. Nome curto: captura-de-trafego` |
| 004 | `estado-e-agendamento` | [UC03](../01-requisitos/casos-de-uso/README.md#uc03), [UC04](../01-requisitos/casos-de-uso/README.md#uc04) | agendamento-e-lease | 001 | [Q06](perguntas.md#q06) | `/speckit-specify Estado e agendamento: fluxos por recurso, sincronização de consentimentos, claim e lease. Usar docs/ e agendamento-e-lease.feature. Nome curto: estado-e-agendamento` |
| 005 | `coleta-e-limites` | [UC05](../01-requisitos/casos-de-uso/README.md#uc05), [UC06](../01-requisitos/casos-de-uso/README.md#uc06) | cota-e-limites, paginacao | 002, 004 | [Q05](perguntas.md#q05), [Q11](perguntas.md#q11) | `/speckit-specify Coleta e limites: janela, TPM por endpoint, cota com reserva e paginação oficial, contra o Simulator. Usar docs/ e os .feature cota-e-limites e paginacao. Nome curto: coleta-e-limites` |
| 006 | `falhas-e-reativacao` | [UC07](../01-requisitos/casos-de-uso/README.md#uc07), [UC08](../01-requisitos/casos-de-uso/README.md#uc08), [UC12](../01-requisitos/casos-de-uso/README.md#uc12) | falhas-e-quarentena | 005 | — | `/speckit-specify Falhas e reativação: política de desfecho, backoff, quarentena, bloqueio e reativação auditada. Usar docs/ e falhas-e-quarentena.feature. Nome curto: falhas-e-reativacao` |
| 007 | `saude-e-operacao` | [UC10](../01-requisitos/casos-de-uso/README.md#uc10) | saude-do-coletor | 006 | — | `/speckit-specify Saúde e operação: sinal de vida, semáforo, fotos por minuto e painel. Usar docs/, docs/08-operacao e saude-do-coletor.feature. Nome curto: saude-e-operacao` |

## Ciclo de cada spec
1. `/speckit-specify` da linha.
2. `/speckit-clarify`: resolver ambiguidades.
3. `/speckit-plan`: plano com o Constitution Check.
4. `/speckit-tasks`: tarefas, com testes antes da implementação.
5. `/speckit-analyze`: consistência entre spec, plano e tarefas.
6. `/speckit-implement`: implementação.
