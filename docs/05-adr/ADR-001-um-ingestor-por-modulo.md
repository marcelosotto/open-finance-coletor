# ADR-001: Envio a um ingestor por módulo

**Status:** Proposto. A decisão é do usuário, de 22/11/2026, e a ADR aguarda a aprovação do staff de engenharia.
**Data:** 2026-11-22

> **Revisto pelo [ADR-010](ADR-010-gateway-de-medicao.md) (24/11/2026):** quem envia aos ingestores passa a ser o Coletor, pelo pipeline de medição que roda no gateway, e não uma biblioteca nos sistemas. A decisão de um ingestor por módulo não muda.

## Contexto
O Coletor produz dados para dois módulos:
- o **Validador MQD**, que recebe o corpo das respostas e o resumo das paginações;
- o **Validador PCM**, que recebe uma medição por chamada.

O volume é alto. Na POC, uma carga inicial de 2.000 recursos gravou cerca de 954 mil transações em menos de um minuto, e uma página de 1.000 transações tem perto de 480 KB.

Na POC, a saída ia para um canal em memória e para tabelas do ClickHouse que os consumidores liam direto.

A versão anterior desta ADR propunha uma API de ingestão única, que distribuiria os eventos aos dois módulos. Dois problemas pesaram contra ela:
- ela ficava sem dono;
- ela fazia o corpo passar por um lugar que o Validador PCM não precisa.

## Decisão
- **Cada Validador tem o seu ingestor**, com a sua fila, o seu validador e o seu armazenamento. O Coletor não tem API de ingestão.
- **A biblioteca de captura envia a cada ingestor** ([ADR-003](ADR-003-captura-por-biblioteca.md)):
  - ao Validador MQD, `resposta.capturada` (metadados e corpo) e `paginacao.concluida`;
  - ao Validador PCM, `chamada.capturada`, só com metadados. O Validador PCM nunca recebe o corpo.
- **Transporte:** HTTP com JSON gzip, em lotes de até 5.000 eventos ou 5 MB. gRPC entra só se o teste de carga mostrar que é preciso.
- **Regras de envio:** idempotência por `eventId`, aceite parcial, retry com backoff e variação, e backpressure por 429 ou 503 com `Retry-After`. Os detalhes estão no [contrato de envio](../01-requisitos/contrato-de-envio.md#envio).
- O Coletor passa a ser só **quem captura e envia**: a biblioteca e a coleta ativa.

## Alternativas consideradas
- **API de ingestão única:** era a proposta da versão anterior. Um envio só, mas um serviço a mais sem dono, e o corpo passaria por onde não é preciso.
- **Publicar direto no broker:** expõe a infraestrutura a cada sistema que usa a biblioteca.
- **Tabela compartilhada (como na POC):** acopla os consumidores ao esquema físico, sem backpressure e sem evento.

## Consequências
- Cada Validador responde pela própria capacidade, pela fila e pela retenção.
- A biblioteca conhece dois destinos e tem uma fila para cada um. Um ingestor lento não segura o outro.
- Os metadados de uma resposta `GET` 2XX são enviados duas vezes, uma a cada ingestor. O corpo vai uma vez só.
- Um terceiro destino exige mudar a configuração da biblioteca e lançar uma versão nova dela.
- A infraestrutura atrás dos ingestores é dos Validadores. Pela decisão de 23/11/2026 ([Q07](../07-gerenciamento/perguntas.md#q07)), é o Kafka da plataforma, num cluster compartilhado com tópicos, ACL e retenção por módulo e releitura de 30 dias, e o ClickHouse gerenciado no modelo BYOC ([ADR-002](ADR-002-stack-e-execucao-local.md)).
- O Validador MQD já revisou o ADR de ingestão dele (ADR-003) para um ingestor próprio, com `POST /ingestao/v1/{eventType}`. O Validador PCM ainda precisa rever o dele (ADR-002), e isso fica com o repositório dele.
