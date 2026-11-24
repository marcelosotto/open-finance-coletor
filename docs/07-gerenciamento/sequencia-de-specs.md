# Sequência de specs (Spec Kit)

Relacionados: [casos de uso](../01-requisitos/casos-de-uso/README.md) · [cenários Gherkin](../01-requisitos/gherkin/) · [insumo da constituição](insumo-da-constituicao.md) · [perguntas](perguntas.md)

**Antes de rodar:** aprovar os casos de uso da spec e responder as perguntas da coluna "Bloqueada por".

**Andamento:** as specs 001 e 002 estão implementadas ([tarefas da 001](../../specs/001-fundacao-e-catalogo/tasks.md), [tarefas da 002](../../specs/002-contrato-e-envio/tasks.md)). Falta a proteção do branch `main`, feita pelo dono do repositório, e o aviso do contrato 0.5.0 aos dois Validadores.

| # | Spec | Casos de uso | Cenários Gherkin | Depende de | Bloqueada por | Comando |
|---|---|---|---|---|---|---|
| 001 | `fundacao-e-catalogo` | [UC11](../01-requisitos/casos-de-uso/README.md#uc11) | catalogo | — | — (a stack da [Q07](perguntas.md#q07) foi decidida; [Q14](perguntas.md#q14) e [Q15](perguntas.md#q15) só afetam a produção) | `/speckit-specify Fundação e catálogo: solução .NET 10, docker compose local com MongoDB, Redis, ClickHouse e Redpanda, CI com cobertura, catálogo de endpoints das specs oficiais fixadas por commit e teste da tabela oficial. Usar docs/. Nome curto: fundacao-e-catalogo` |
| 002 | `contrato-e-envio` | [UC09](../01-requisitos/casos-de-uso/README.md#uc09), [UC14](../01-requisitos/casos-de-uso/README.md#uc14) | envio-aos-ingestores, contrato-de-envio | 001 | — | `/speckit-specify Contrato e envio: eventos, JSON Schema, eventId, buffer por destino (memória e durável), enviador com retry e backpressure para os ingestores do Validador MQD e do Validador PCM. Usar docs/ e os .feature envio-aos-ingestores e contrato-de-envio. Nome curto: contrato-e-envio` |
| 003 | `gateway-de-medicao` | [UC01](../01-requisitos/casos-de-uso/README.md#uc01), [UC13](../01-requisitos/casos-de-uso/README.md#uc13) | captura-de-trafego, privacidade | 002 | [Q03](perguntas.md#q03) (jurídico, só para o tratamento do corpo), [Q18](perguntas.md#q18) (envelope da resposta do proxy) | `/speckit-specify Gateway de medição: o Coletor recebe as chamadas dos sistemas no formato do proxy do fornecedor ({consentId}/{rota}), repassa ao proxy (Simulator no local) e mede no meio, com banco e cliente pelo consentimento, pseudônimo da conta, filtro do MQD e retirada de credenciais (ADR-010). Usar docs/ e os .feature captura-de-trafego e privacidade. Nome curto: gateway-de-medicao` |
| 004 | `estado-e-agendamento` | [UC03](../01-requisitos/casos-de-uso/README.md#uc03), [UC04](../01-requisitos/casos-de-uso/README.md#uc04) | agendamento-e-lease | 001 | — | `/speckit-specify Estado e agendamento: fluxos por recurso, eventos de consentimento com conferência periódica, claim e lease. Usar docs/ e agendamento-e-lease.feature. Nome curto: estado-e-agendamento` |
| 005 | `coleta-e-limites` | [UC05](../01-requisitos/casos-de-uso/README.md#uc05), [UC06](../01-requisitos/casos-de-uso/README.md#uc06), [UC15](../01-requisitos/casos-de-uso/README.md#uc15) | cota-e-limites, paginacao | 003, 004 | [Q12](perguntas.md#q12) (jurídico, só para a retenção da base de transações) | `/speckit-specify Coleta e limites: janela, TPM por endpoint, contagem de cota dos produtos pelo gateway, cota com os tetos de 20% e 70%, paginação oficial e base de transações, contra o Simulator. Usar docs/ e os .feature cota-e-limites e paginacao. Nome curto: coleta-e-limites` |
| 006 | `falhas-e-reativacao` | [UC07](../01-requisitos/casos-de-uso/README.md#uc07), [UC08](../01-requisitos/casos-de-uso/README.md#uc08), [UC12](../01-requisitos/casos-de-uso/README.md#uc12) | falhas-e-quarentena | 005 | — | `/speckit-specify Falhas e reativação: política de desfecho, backoff, quarentena, bloqueio e reativação auditada. Usar docs/ e falhas-e-quarentena.feature. Nome curto: falhas-e-reativacao` |
| 007 | `saude-e-operacao` | [UC10](../01-requisitos/casos-de-uso/README.md#uc10) | saude-do-coletor | 006 | — | `/speckit-specify Saúde e operação: sinal de vida, semáforo, fotos por minuto e o menu Coletor no back-office. Usar docs/, docs/08-operacao e saude-do-coletor.feature. Nome curto: saude-e-operacao` |
| 008 | `api-do-back-office` | [UC16](../01-requisitos/casos-de-uso/README.md#uc16), [UC17](../01-requisitos/casos-de-uso/README.md#uc17) | api-de-operacao | 004, 006, 007 | [Q16](perguntas.md#q16) (segurança, só para a leitura da chave pelo BFF fora do local) | `/speckit-specify API do back-office: OpenAPI 3.1 com Swagger UI, autenticação de serviço, cabeçalhos de auditoria, ETag e If-Match, problem+json, consulta de consentimentos por pseudônimo, configuração por seção, transmissoras e alertas. Usar docs/, openapi/coletor-operacao.yaml e api-de-operacao.feature. Nome curto: api-do-back-office` |

## Ciclo de cada spec
1. `/speckit-specify` da linha.
2. `/speckit-clarify`: resolver ambiguidades.
3. `/speckit-plan`: plano com o Constitution Check.
4. `/speckit-tasks`: tarefas, com testes antes da implementação.
5. `/speckit-analyze`: consistência entre spec, plano e tarefas.
6. `/speckit-implement`: implementação.
