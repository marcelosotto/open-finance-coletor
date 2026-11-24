# 04 — Envio aos ingestores

O enviador roda um laço para cada destino. O buffer é em memória nos sistemas da instituição e durável na coleta ativa ([ADR-005](../../05-adr/ADR-005-buffer-de-envio.md)).

```mermaid
sequenceDiagram
  participant E as Enviador (um laço por destino)
  participant X as Buffer do destino
  participant I as Ingestor do Validador (MQD ou PCM)
  participant V as Controle de vazão

  loop Enquanto houver eventos
    E->>X: Reservar lote (tamanho ou tempo)
    X-->>E: Eventos
    E->>I: POST /ingestao/v1/{eventType} (gzip)
    alt Aceite total
      I-->>E: 202, sem recusas
      E->>X: Confirmar eventIds
    else Aceite parcial
      I-->>E: 202, recusas por posição com motivo
      E->>X: Confirmar aceitos
      E->>X: Descartar recusados (motivo, alerta)
    else Ingestor cheio
      I-->>E: 429 ou 503 + Retry-After
      E->>V: Reduzir ritmo deste destino
      opt Buffer durável acima do limite
        V->>V: Pausar a coleta ativa (RN64)
      end
    else Falha transitória
      I-->>E: 5xx ou timeout
      E->>E: Backoff com variação, e o lote volta para o buffer
    end
  end
```

<!-- svg: 03-design--sequencia--04-envio-aos-ingestores--1.svg --><sub>🔍 [Abrir o diagrama em tela cheia (SVG, com zoom)](../../diagramas/03-design--sequencia--04-envio-aos-ingestores--1.svg)</sub>

- O mesmo lote pode chegar duas vezes depois de um timeout. O ingestor deduplica pelo `eventId` ([RN61](../../01-requisitos/regras-de-negocio.md#rn61), [ADR-001](../../05-adr/ADR-001-um-ingestor-por-modulo.md)).
- Os dois destinos são independentes. Um 503 do Validador MQD não atrasa o envio ao Validador PCM.
