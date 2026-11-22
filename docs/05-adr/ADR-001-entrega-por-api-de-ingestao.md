# ADR-001: Entrega da saída por uma API de ingestão única

**Status:** Proposto
**Data:** 2026-11-22

## Contexto
O Coletor produz eventos para o MQD (o corpo das respostas e o fim das paginações) e para o PCM (uma linha por chamada). O volume é alto: na POC, uma carga inicial de 2.000 recursos gravou cerca de 954 mil transações em menos de um minuto. Além disso, uma página de 1.000 transações tem perto de 480 KB.

Na POC, a saída ia para um canal em memória dentro do processo e para tabelas do ClickHouse que o MQD e o PCM liam direto. Isso não serve com produtor e consumidores em processos separados.

O usuário quer um endpoint de alto throughput, sem expor Kafka ou RabbitMQ a quem produz. Atrás dele ficariam a fila, os lotes grandes, a validação e o ClickHouse. Ele pediu para não tratar isso como decidido.

## Decisão (proposta)
- O Coletor envia **lotes** para **uma API de ingestão única** (HTTP/2 ou gRPC).
- A ingestão grava de forma durável na fila e responde. Depois distribui por tipo de evento: `resposta.capturada` e `paginacao.concluida` vão para o MQD, e `chamada.capturada` vai para o PCM.
- O contrato tem idempotência por `eventId`, aceite parcial, retry com backoff e jitter e backpressure por 429 ou 503 com `Retry-After` ([contrato de saída](../01-requisitos/contrato-de-saida.md#entrega-como-os-dados-chegam-aos-consumidores)).
- O broker, a topologia e as credenciais ficam escondidos atrás da ingestão.

## Alternativas consideradas
- **Publicar direto no broker:** expõe a infraestrutura a cada produtor, e trocar de broker obriga a mudar todos os produtores.
- **Push para cada consumidor:** o corpo é enviado duas vezes, o Coletor fica acoplado aos consumidores, e um consumidor lento segura a coleta.
- **Tabela compartilhada (como na POC):** acopla os consumidores ao esquema físico e não tem backpressure nem um evento para reagir.

## Consequências
- O Coletor envia uma vez e não conhece os consumidores. Um consumidor novo entra sem mudar o Coletor.
- Aparece um serviço a mais no caminho, que precisa escalar com o tráfego e precisa de um dono: o Coletor, a plataforma ou outro time (Q10).
- O Coletor precisa de um buffer local com limite e de métricas de descarte.
- Pendências: o transporte final (HTTP/2 ou gRPC), os limites de lote e se o corpo trafega mascarado (Q03).
- **Alinhamento (22/11/2026):** o ADR-003 do MQD e o ADR-002 do PCM chegaram ao mesmo desenho: endpoint próprio, **log durável com releitura** (Kafka/Redpanda ou RabbitMQ Streams, nunca fila que apaga na confirmação), consumidor .NET em lote e ClickHouse. Para o Coletor, o broker escolhido não muda nada, porque ele só fala com a API. As divergências que restam são de nomes e de campos, e estão no [contrato de saída](../01-requisitos/contrato-de-saida.md#divergencias).
