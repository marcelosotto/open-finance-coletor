# ADR-002: .NET 10, MongoDB, Redis e execução 100% local

**Status:** Proposto. A stack foi decidida pelo usuário em 23/11/2026 ([Q07](../07-gerenciamento/perguntas.md#q07)) e aguarda a aprovação do staff de engenharia. Onde roda em produção e os serviços de apoio ainda dependem do time de infra ([Q14](../07-gerenciamento/perguntas.md#q14), [Q15](../07-gerenciamento/perguntas.md#q15)). A execução local é um requisito do usuário.
**Data:** 2026-11-22, revista em 2026-11-23

## Contexto
O Coletor guarda:
- o estado de cada fluxo, atualizado por claim, lease e commit atômicos;
- o buffer durável da coleta ativa;
- a auditoria;
- os contadores de TPM e de cota, compartilhados entre as instâncias.

Ele também mantém a base de transações da engenharia ([ADR-004](ADR-004-base-de-transacoes-para-engenharia.md)). O Simulator usa .NET 10, MongoDB e Redis. A plataforma usa Kafka, ClickHouse e MongoDB. A instituição já opera Kafka.

O usuário pediu que a plataforma inteira rode 100% local.

## Decisão
- **.NET 10**, como no Simulator:
  - um worker e uma Minimal API para a coleta ativa e a operação;
  - um pacote NuGet para a biblioteca de captura.
- **MongoDB** para o estado dos fluxos, o buffer durável da coleta ativa, os consentimentos, a auditoria e o histórico de configuração. Updates condicionais atômicos cobrem o claim e o lease, e índices TTL cobrem o sinal de vida e as travas.
- **Redis** para o TPM (token bucket) e a cota, com scripts atômicos e o relógio do próprio Redis.
- **ClickHouse** só para a base de transações da engenharia, gerenciado no modelo **BYOC** (Bring Your Own Cloud):
  - ele roda dentro da conta de nuvem da instituição, com dados, discos e rede da instituição;
  - o fornecedor do ClickHouse opera só pelo plano de controle;
  - o jurídico ainda precisa revisar esse acesso de operação ([Q09](../07-gerenciamento/perguntas.md#q09), [Q12](../07-gerenciamento/perguntas.md#q12)).
- **Kafka da plataforma, sempre atrás dos ingestores:**
  - um cluster compartilhado, com tópicos separados por módulo (MQD, PCM e Coletor), cada um com ACL e retenção próprias;
  - releitura de 30 dias no log de cada ingestor;
  - a biblioteca e o worker não publicam no Kafka: eles só falam HTTP com os ingestores ([ADR-001](ADR-001-um-ingestor-por-modulo.md)). Os tópicos do Coletor ficam reservados para quando ele precisar.
- **Execução local:**
  - o ambiente inteiro sobe com `docker compose`: o Coletor, o MongoDB, o Redis, um contêiner ClickHouse no lugar do BYOC, o Simulator no papel das transmissoras e os ingestores dos dois Validadores, com Redpanda ou Kafka KRaft atrás deles;
  - a chave do HMAC é falsa e fixa ([ADR-006](ADR-006-pseudonimo-hmac.md));
  - os testes de integração usam Testcontainers.

## Alternativas consideradas
- **RabbitMQ Streams como log:** deixou de ser alternativa. A instituição já opera Kafka.
- **ClickHouse fora da conta da instituição (nuvem do fornecedor):** os dados e os discos sairiam da conta da instituição.
- **PostgreSQL:** bom para o estado e para um buffer transacional, mas seria um banco a mais na plataforma.
- **Contadores no MongoDB:** contar cada requisição pesaria no banco do estado.
- **Base de transações no MongoDB:** serviria para guardar, mas é fraca para a análise que a engenharia quer.

## Consequências
- São três dependências: MongoDB, Redis e ClickHouse. Sem o Redis, o ritmo fica sem controle compartilhado. Até ele voltar, cada instância usa um limite local, dividido pelo número de instâncias ativas, e a cota é reconstruída a partir do estado no MongoDB ([R12](../07-gerenciamento/riscos.md)).
- A biblioteca não depende de nenhum desses bancos. Ela só fala HTTP com os ingestores e lê a chave no cofre.
- Onde o Coletor roda em produção, o provedor de nuvem da conta BYOC, se o Kafka e o MongoDB ficam na mesma conta e quais serviços de apoio existem ainda dependem do time de infra ([Q14](../07-gerenciamento/perguntas.md#q14), [Q15](../07-gerenciamento/perguntas.md#q15)). Nada disso bloqueia o ambiente local.
- O `docker compose` do Coletor depende das imagens dos ingestores dos Validadores. Enquanto elas não existem, um ingestor falso do próprio Coletor responde no lugar deles nos testes.
