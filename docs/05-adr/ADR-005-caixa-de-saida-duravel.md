# ADR-005: Caixa de saída durável antes da ingestão

**Status:** Proposto
**Data:** 2026-11-22

## Contexto
Na POC, a saída ia para canais em memória que descartavam quando enchiam: a perda era aceita por desenho. Uma queda de instância perdia o que estava no canal. Para o MQD e o PCM, uma chamada perdida é uma métrica errada.

## Decisão (proposta)
- Todo evento é gravado numa **caixa de saída** no MongoDB, com o `eventId` como chave, antes de ser enviado.
- Um **enviador** lê a caixa em lotes, envia para a ingestão e apaga o que foi aceito.
- A caixa tem um limite de tamanho. Acima dele, a coleta ativa desacelera, e a captura descarta e conta ([RN64](../01-requisitos/regras-de-negocio.md#rn64)).
- O `eventId` determinístico torna o reenvio seguro ([RN61](../01-requisitos/regras-de-negocio.md#rn61)).

## Alternativas consideradas
- **Canal em memória (POC):** rápido, mas perde na queda.
- **Log local em disco por instância:** barato, mas se perde com o pod e complica a escala.
- **Publicar direto na fila da ingestão:** expõe o broker ([ADR-001](ADR-001-entrega-por-api-de-ingestao.md)).

## Consequências
Cada evento custa uma escrita e uma remoção no MongoDB. Corpos grandes pesam na caixa: o limite de tamanho do corpo ([RN74](../01-requisitos/regras-de-negocio.md#rn74)) e a opção de blob ([ADR-004](ADR-004-sem-armazenamento-de-transacoes.md)) controlam isso. A capacidade da caixa precisa de teste de carga ([R01](../07-gerenciamento/riscos.md)).
