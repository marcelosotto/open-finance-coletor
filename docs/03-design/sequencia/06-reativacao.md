# 06 — Reativação

```mermaid
sequenceDiagram
  actor O as Operador
  participant P as BFF do back-office (menu Coletor)
  participant A as API de operação
  participant G as Sistema de tokens
  participant T as Transmissora
  participant F as Fluxos
  participant H as Auditoria

  O->>P: Seleciona fluxos e informa o motivo
  P->>A: POST reativação (ids, usuário, motivo)
  alt Sem motivo
    A-->>P: 400
  else Fluxo em quarentena
    A->>F: estado = ativo, falhas = 0, vencimento = agora
    A->>H: Antes, depois, usuário, motivo
  else Fluxo bloqueado
    A->>G: Token do consentimento
    A->>T: GET /consents/{consentId}
    alt AUTHORISED
      A->>F: estado = ativo, falhas = 0, vencimento = agora
      A->>H: Antes, depois, usuário, motivo
    else Outro status
      A-->>P: Recusado, consentimento não autorizado
    end
  end
  A-->>P: Resultado por fluxo
```

<!-- svg: 03-design--sequencia--06-reativacao--1.svg --><sub>🔍 [Abrir o diagrama em tela cheia (SVG, com zoom)](../../diagramas/03-design--sequencia--06-reativacao--1.svg)</sub>

A chamada a `GET /consents/{consentId}` também passa pela biblioteca, como qualquer chamada Open Finance ([RN08](../../01-requisitos/regras-de-negocio.md#rn08), [RN55](../../01-requisitos/regras-de-negocio.md#rn55)).
