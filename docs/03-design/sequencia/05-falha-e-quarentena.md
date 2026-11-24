# 05 — Falha e quarentena

```mermaid
sequenceDiagram
  participant W as Worker
  participant D as Política de desfecho
  participant F as Fluxos
  participant T as Transmissora

  W->>T: Chamada da coleta
  alt 401
    T-->>W: 401
    W->>D: NaoAutorizado401
    D-->>W: Bloqueado
    W->>F: estado = bloqueado
  else 403 STATUS_RESOURCE_TEMPORARILY_UNAVAILABLE
    T-->>W: 403
    W->>D: RecursoTemporariamenteIndisponivel403
    D-->>W: Vencimento = agora + 24 h, sem falha
    W->>F: Atualiza vencimento
  else 5xx, 529, timeout ou rede
    T-->>W: Falha
    W->>D: Falha transitória (falhas = 4)
    D-->>W: falhas = 5 → em quarentena
    W->>F: estado = em quarentena
    Note over F: Sai da fila até a reativação (diagrama 06)
  end
```

<!-- svg: 03-design--sequencia--05-falha-e-quarentena--1.svg --><sub>🔍 [Abrir o diagrama em tela cheia (SVG, com zoom)](../../diagramas/03-design--sequencia--05-falha-e-quarentena--1.svg)</sub>

O backoff é de 5 min, 30 min, 2 h, 6 h e 24 h, com teto de 24 h e ±20% ([RN50](../../01-requisitos/regras-de-negocio.md#rn50), [RN51](../../01-requisitos/regras-de-negocio.md#rn51)).
