# ADR-005: Buffer de envio em memória nos sistemas e durável na coleta ativa

**Status:** Proposto
**Data:** 2026-11-22

## Contexto
Na POC, a saída ia para canais em memória que descartavam o excedente quando enchiam, e uma queda de instância perdia o que estava no canal.

A biblioteca de captura roda dentro de sistemas que não são do Coletor ([ADR-003](ADR-003-captura-por-biblioteca.md)). Ela não pode impor um banco a esses sistemas nem pesar na chamada.

A coleta ativa é do Coletor. Ela já usa o MongoDB e precisa saber que todas as páginas foram aceitas antes de avançar a data coberta ([RN16](../01-requisitos/regras-de-negocio.md#rn16)).

## Decisão (proposta)
- A biblioteca tem um **buffer de envio** com uma fila por destino, o Validador MQD e o Validador PCM. Há duas implementações:
  - **em memória**, com limite. É o padrão nos sistemas da instituição. Se a fila encher, o evento é descartado e contado ([RN05](../01-requisitos/regras-de-negocio.md#rn05)).
  - **durável**, no MongoDB do Coletor, com o `eventId` como chave. É usado só pela coleta ativa. O evento sai quando o ingestor confirma o aceite ([RN62](../01-requisitos/regras-de-negocio.md#rn62)).
- O enviador é o mesmo nas duas implementações: lotes, retry e backpressure.
- O `eventId` determinístico torna o reenvio seguro ([RN61](../01-requisitos/regras-de-negocio.md#rn61)).
- Depois do aceite, o produtor não guarda nada. O reenvio é feito pela releitura do log do ingestor.

## Alternativas consideradas
- **Durável em todos os sistemas:** exigiria um banco ou um disco persistente em cada sistema que usa a biblioteca.
- **Log local em disco:** barato, mas se perde com o pod e complica a escala.
- **Só memória, inclusive na coleta ativa:** a data coberta poderia avançar sem a página ter chegado.

## Consequências
- Nos sistemas da instituição, a queda do processo perde o que estava no buffer, e essa perda não tem contagem exata. Para limitar a perda, o buffer é pequeno e o envio é frequente. A perda aparece quando o Validador PCM compara a medição com o fornecedor ([R14](../07-gerenciamento/riscos.md)).
- Na coleta ativa, cada evento custa uma escrita e uma remoção no MongoDB, para cada destino. A capacidade precisa de teste de carga ([R01](../07-gerenciamento/riscos.md)).
- O limite do buffer durável reduz a coleta ativa quando os ingestores estão lentos ([RN64](../01-requisitos/regras-de-negocio.md#rn64)).
