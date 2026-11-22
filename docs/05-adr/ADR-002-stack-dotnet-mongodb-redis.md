# ADR-002: .NET 10, MongoDB para estado e Redis para contadores

**Status:** Proposto
**Data:** 2026-11-22

## Contexto
O Coletor guarda o estado de cada fluxo, que é atualizado por claim, lease e commit atômicos. Também guarda a caixa de saída, a auditoria e os contadores de TPM e de cota, compartilhados entre as instâncias. O Simulator usa .NET 10, MongoDB e Redis, e a POC usou os mesmos, mais o ClickHouse para as transações. A pergunta [Q07](../07-gerenciamento/perguntas.md#q07) segue aberta.

## Decisão (proposta)
- **.NET 10**, em worker e Minimal API, como no Simulator.
- **MongoDB** para o estado dos fluxos, a caixa de saída, a auditoria e o histórico de configuração. Updates condicionais atômicos cobrem claim e lease, e índices TTL cobrem sinal de vida e travas.
- **Redis** para o TPM (token bucket) e para a reserva de cota, com scripts atômicos e o relógio do próprio Redis.
- **Sem ClickHouse no Coletor:** o armazenamento analítico fica atrás da API de ingestão ([ADR-001](ADR-001-entrega-por-api-de-ingestao.md), [ADR-004](ADR-004-sem-armazenamento-de-transacoes.md)).

## Alternativas consideradas
- **PostgreSQL:** bom para o estado e para uma caixa de saída transacional, mas seria um banco a mais na plataforma.
- **Contadores no MongoDB:** contar cada requisição pesaria no banco do estado.
- **Manter o ClickHouse da POC:** sem consumidor das transações ([Q12](../07-gerenciamento/perguntas.md#q12)), ele seria custo sem uso.

## Consequências
São duas dependências. Sem o Redis, o ritmo fica sem controle compartilhado: cada instância passa a usar um limite local, dividido pelo número de instâncias ativas, até o Redis voltar. A cota é reconstruída a partir do estado no MongoDB.
