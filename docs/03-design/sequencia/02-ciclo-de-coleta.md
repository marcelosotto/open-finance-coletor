# 02 — Ciclo de coleta

```mermaid
sequenceDiagram
  participant W as Worker (laço da transmissora)
  participant F as Fluxos (MongoDB)
  participant G as Sistema de tokens
  participant L as Limites (Redis)
  participant T as Transmissora
  participant C as Biblioteca (handler)
  participant X as Buffer durável
  participant BT as Base de transações

  loop A cada ciclo
    W->>F: Claim de até N vencidos, ativos, sem lease
    F-->>W: Fluxos com lease (2 min)
    Note over W,F: O renovador estende o lease a cada 40 s
    W->>W: Planeja a janela pela data coberta (RN13)
    W->>G: Token do consentimento
    G-->>W: Token de acesso
    W->>L: Reservar cota (coleta até 20%, total até 70%)
    alt Sem cota
      W->>F: Vencimento = início do mês seguinte
    else Com cota
      W->>L: Ficha de TPM (transmissora × endpoint)
      W->>T: GET /transactions-current?fromBookingDate&toBookingDate&page-size=1000
      T-->>W: 200 + página 1
      Note over W,C: A chamada passa pelo handler da biblioteca (origem coleta)
      C->>X: chamada.capturada (PCM) + resposta.capturada (MQD)
      W->>BT: Registros da página (pseudônimo)
      Note over W,T: Paginação: diagrama 03
      W->>X: Aguarda o aceite de todas as páginas pelos dois ingestores
      W->>L: Confirma a reserva
      W->>F: Data coberta, vencimento, libera o lease (só se ainda for o dono)
    end
  end
```

<!-- svg: 03-design--sequencia--02-ciclo-de-coleta--1.svg --><sub>🔍 [Abrir o diagrama em tela cheia (SVG, com zoom)](../../diagramas/03-design--sequencia--02-ciclo-de-coleta--1.svg)</sub>

- Sem nada vencido, o laço espera um intervalo curto ([UC04](../../01-requisitos/casos-de-uso/README.md#uc04)).
- Com o buffer durável acima do limite, o laço espera antes do claim ([RN64](../../01-requisitos/regras-de-negocio.md#rn64)).
