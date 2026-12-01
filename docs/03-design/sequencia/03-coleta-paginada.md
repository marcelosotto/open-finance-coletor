# 03 — Coleta paginada com falha

```mermaid
sequenceDiagram
  participant P as Paginador
  participant L as Limites
  participant T as Transmissora
  participant C as Biblioteca

  P->>L: Ficha de TPM
  P->>T: Página 1
  T-->>P: 200, links.next com pagination-key
  P->>C: resposta.capturada (página 1)
  P->>L: Ficha de TPM
  P->>T: links.next como veio
  T-->>P: 503
  P->>C: chamada.capturada (503)
  P->>L: Ficha de TPM
  P->>T: Mesma URL (repetição 1 de 3)
  T-->>P: 429 + Retry-After 10
  P->>P: Espera 10 s
  P->>L: Ficha de TPM
  P->>T: Mesma URL
  T-->>P: 200, sem links.next
  P->>C: resposta.capturada (página 2)
  P->>C: paginacao.concluida (2 páginas, totalRecords, ids)
```

<!-- svg: 03-design--sequencia--03-coleta-paginada--1.svg --><sub>🔍 [Abrir o diagrama em tela cheia (SVG, com zoom)](../../diagramas/03-design--sequencia--03-coleta-paginada--1.svg)</sub>

- As repetições não reservam cota: página seguinte não conta no limite operacional ([RN33](../../01-requisitos/regras-de-negocio.md#rn33), [RN44](../../01-requisitos/regras-de-negocio.md#rn44)).
- Com a chave recusada com 422, ou depois de 50 minutos, a paginação é encerrada sem `paginacao.concluida`, e a coleta recomeça da página 1 ([RN42](../../01-requisitos/regras-de-negocio.md#rn42), [RN43](../../01-requisitos/regras-de-negocio.md#rn43)).
- Nenhuma página fica guardada no paginador: só contadores e identificadores ([RN45](../../01-requisitos/regras-de-negocio.md#rn45)).
