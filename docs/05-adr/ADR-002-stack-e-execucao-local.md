# ADR-002: .NET 10, MongoDB, Redis e execução 100% local

**Status:** Proposto. A stack depende de confirmação do time de infra ([Q07](../07-gerenciamento/perguntas.md#q07)). A execução local é um requisito do usuário.
**Data:** 2026-11-22

## Contexto
O Coletor guarda:
- o estado de cada fluxo, atualizado por claim, lease e commit atômicos;
- o buffer durável da coleta ativa;
- a auditoria;
- os contadores de TPM e de cota, compartilhados entre as instâncias.

Ele também mantém a base de transações da engenharia ([ADR-004](ADR-004-base-de-transacoes-para-engenharia.md)). O Simulator usa .NET 10, MongoDB e Redis. A proposta da plataforma é Kafka, ClickHouse e MongoDB, e Kafka e ClickHouse ficam atrás dos ingestores dos Validadores.

O usuário pediu que a plataforma inteira rode 100% local.

## Decisão (proposta)
- **.NET 10**, como no Simulator:
  - um worker e uma Minimal API para a coleta ativa e a operação;
  - um pacote NuGet para a biblioteca de captura.
- **MongoDB** para o estado dos fluxos, o buffer durável da coleta ativa, os consentimentos, a auditoria e o histórico de configuração. Updates condicionais atômicos cobrem o claim e o lease, e índices TTL cobrem o sinal de vida e as travas.
- **Redis** para o TPM (token bucket) e a cota, com scripts atômicos e o relógio do próprio Redis.
- **ClickHouse** só para a base de transações da engenharia.
- **Sem Kafka no Coletor.** O log com releitura fica atrás de cada ingestor ([ADR-001](ADR-001-um-ingestor-por-modulo.md)).
- **Execução local:**
  - o ambiente inteiro sobe com `docker compose`: o Coletor, o MongoDB, o Redis, o ClickHouse, o Simulator no papel das transmissoras e os ingestores dos dois Validadores, com Kafka ou Redpanda atrás deles;
  - a chave do HMAC é falsa e fixa ([ADR-006](ADR-006-pseudonimo-hmac.md));
  - os testes de integração usam Testcontainers.

## Alternativas consideradas
- **PostgreSQL:** bom para o estado e para um buffer transacional, mas seria um banco a mais na plataforma.
- **Contadores no MongoDB:** contar cada requisição pesaria no banco do estado.
- **Base de transações no MongoDB:** serviria para guardar, mas é fraca para a análise que a engenharia quer.

## Consequências
- São três dependências: MongoDB, Redis e ClickHouse. Sem o Redis, o ritmo fica sem controle compartilhado. Até ele voltar, cada instância usa um limite local, dividido pelo número de instâncias ativas, e a cota é reconstruída a partir do estado no MongoDB ([R12](../07-gerenciamento/riscos.md)).
- A biblioteca não depende de nenhum desses bancos. Ela só fala HTTP com os ingestores e lê a chave no cofre.
- O `docker compose` do Coletor depende das imagens dos ingestores dos Validadores. Enquanto elas não existem, um ingestor falso do próprio Coletor responde no lugar deles nos testes.
