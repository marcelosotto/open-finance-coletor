# ADR-005: Buffer de envio em memória nos sistemas e durável na coleta ativa

**Status:** Proposto
**Data:** 2026-11-22

> **Revisto pelo [ADR-010](ADR-010-gateway-de-medicao.md) (24/11/2026):** o buffer em memória passa a ficar no gateway de medição do Coletor, e não nos sistemas da instituição. O buffer durável da coleta ativa não muda.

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
- Depois do aceite, o produtor não guarda o evento. O reenvio é feito pela releitura do log do ingestor. Na coleta ativa, fica só o registro do aceite (`eventId`, destino, `correlationId` e hora), até a coleta terminar ou ser marcada como não finalizada.
- **Prazo de envio** (decidido em 24/11/2026): o buffer repete o envio por no máximo 15 minutos (configurável), com espera crescente para não insistir sem parar. Passado o prazo, desiste: descarta com o motivo `envio_falhou` e gera alerta crítico. Na coleta ativa, a coleta daquele fluxo fica como não finalizada e é refeita no próximo ciclo. Assim, um soluço do ingestor não custa uma nova chamada à transmissora, e uma queda longa não acumula eventos sem fim ([RN63](../01-requisitos/regras-de-negocio.md#rn63)).

## Alternativas consideradas
- **Durável em todos os sistemas:** exigiria um banco ou um disco persistente em cada sistema que usa a biblioteca.
- **Log local em disco:** barato, mas se perde com o pod e complica a escala.
- **Só memória, inclusive na coleta ativa:** a data coberta poderia avançar sem a página ter chegado.
- **Repetir sem prazo:** nenhum evento se perde enquanto o ingestor volta, mas uma queda longa acumula eventos sem fim e segura a coleta.
- **Não repetir: errou, coleta de novo:** mais simples, mas cada soluço do ingestor gasta cota e TPM da transmissora com uma nova coleta.

## Consequências
- Nos sistemas da instituição, a queda do processo perde o que estava no buffer, e essa perda não tem contagem exata. Para limitar a perda, o buffer é pequeno e o envio é frequente. A perda aparece quando o Validador PCM compara a medição com o fornecedor ([R14](../07-gerenciamento/riscos.md)).
- Na coleta ativa, cada evento custa uma escrita e uma remoção no MongoDB, para cada destino. A capacidade precisa de teste de carga ([R01](../07-gerenciamento/riscos.md)).
- O limite do buffer durável reduz a coleta ativa quando os ingestores estão lentos. Um segundo limite, de 120% do primeiro por padrão, descarta o evento novo como `buffer_cheio`, para o MongoDB não crescer sem fim se a coleta não desacelerar a tempo ([RN64](../01-requisitos/regras-de-negocio.md#rn64)).
- Com um ingestor fora do ar por mais de 15 minutos, o tráfego dos produtos perde as medições daquele período, contadas, e a coleta ativa refaz as janelas no próximo ciclo, gastando cota da transmissora.
