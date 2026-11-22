# 04 — Entrega à ingestão

```mermaid
sequenceDiagram
  participant E as Enviador
  participant X as Caixa de saída
  participant I as API de ingestão
  participant V as Controle de vazão

  loop Enquanto houver eventos
    E->>X: Reservar lote (tamanho ou tempo)
    X-->>E: Eventos com lease
    E->>I: POST lote (batchId, eventos)
    alt Aceite total
      I-->>E: 200, todos aceitos
      E->>X: Confirmar eventIds
    else Aceite parcial
      I-->>E: 207, aceitos + recusados com motivo
      E->>X: Confirmar aceitos
      E->>X: Descartar recusados (motivo, alerta)
    else Ingestão cheia
      I-->>E: 429 ou 503 + Retry-After
      E->>V: Reduzir ritmo
      opt Caixa acima do limite
        V->>V: Pausar a coleta ativa (RN64)
      end
    else Falha transitória
      I-->>E: 5xx ou timeout
      E->>E: Backoff com variação; o lote volta para a caixa
    end
  end
```

- O mesmo lote pode chegar duas vezes, depois de um timeout. A ingestão deduplica pelo `eventId` ([RN61](../../01-requisitos/regras-de-negocio.md#rn61), [ADR-001](../../05-adr/ADR-001-entrega-por-api-de-ingestao.md)).
- O código do aceite parcial (207 ou 200 com lista) ainda está em aberto, junto com o contrato da ingestão ([Q10](../../07-gerenciamento/perguntas.md#q10)).
