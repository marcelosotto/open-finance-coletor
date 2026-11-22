# C3 — Componentes

Níveis: [C1 — Contexto](C1-contexto.md) · [C2 — Contêineres](C2-conteineres.md) · [C4 — Código](C4-codigo.md)

Mostra os módulos do Coletor e os três caminhos: captura, coleta ativa e entrega.

## Captura

```mermaid
flowchart LR
  req["Chamada Open Finance<br/><small>receptora ou transmissora</small>"]

  subgraph adaptador["Adaptador (no processo que chama)"]
    a1["Medir<br/><small>instantes, status, tamanho</small>"]
    a2["Retirar credenciais<br/><small>RN73</small>"]
    a3["Buffer limitado<br/><small>cheio: descarta e conta</small>"]
    a4["Enviar lote"]
    a1-->a2-->a3-->a4
  end
  req -.->|"observa, sem bloquear"| a1

  subgraph pipeline["Pipeline da API de captura"]
    p1["Validar registro"]
    p2["Identificar endpoint<br/><small>template, versão, família, classe</small>"]
    p3["Pseudonimizar cliente<br/><small>HMAC, chave versionada</small>"]
    p4["Contar cota de outros sistemas<br/><small>só 2XX, RN35</small>"]
    p5["Montar eventos<br/><small>chamada, resposta</small>"]
    p6["Gravar na caixa de saída"]
    p1-->p2-->p3-->p4-->p5-->p6
  end
  a4 --> p1

  cat["Catálogo"]
  pse["Pseudonimizador"]
  lim["Limites"]
  cx["Caixa de saída"]
  p2-.->cat
  p3-.->pse
  p4-.->lim
  p6-.->cx
```

## Coleta ativa

```mermaid
flowchart LR
  subgraph worker["Worker de coleta (um laço por transmissora)"]
    w1["Claim e lease<br/><small>RN20</small>"]
    w2["Planejar janela<br/><small>RN13, RN14</small>"]
    w3["Token do consentimento<br/><small>RN19</small>"]
    w4["Reservar cota<br/><small>RN34</small>"]
    w5["Ficha de TPM<br/><small>RN30</small>"]
    w6["Chamar transmissora<br/><small>timeout 15 s → 408</small>"]
    w7["Paginar<br/><small>links.next como veio</small>"]
    w8["Política de desfecho<br/><small>RN50 a RN54</small>"]
    w9["Gravar estado<br/><small>após aceite das páginas</small>"]
    w1-->w2-->w3-->w4-->w5-->w6-->w7
    w7-- "tem next" -->w5
    w7-- "fim ou falha" -->w8-->w9
  end

  fl["Fluxos"]
  gc["Cliente do gestor de consentimentos"]
  lim["Limites"]
  cap["Pipeline de captura"]
  ren["Renovador de lease"]

  w1-.->fl
  w3-.->gc
  w4-.->lim
  w5-.->lim
  w6-.->|"registro de cada chamada"| cap
  w9-.->fl
  ren-.->fl
```

## Entrega e operação

```mermaid
flowchart LR
  cx["Caixa de saída"]
  e1["Montar lote<br/><small>tamanho ou tempo</small>"]
  e2["Enviar à ingestão"]
  e3["Tratar aceite<br/><small>aceitos saem; recusados vão para descarte</small>"]
  e4["Backpressure<br/><small>429 / 503 + Retry-After</small>"]
  cx-->e1-->e2-->e3
  e2-->e4-->e1

  sv["Sinal de vida"]
  ft["Fotos por minuto"]
  sa["Saúde e semáforo"]
  re["Reativação"]
  au["Auditoria e histórico"]
  sv-->sa
  ft-->sa
  re-->au
```

| Componente | Responsabilidade | Regras |
|---|---|---|
| Catálogo | Casa a URL com o template das specs fixadas; dá versão, família, classe, TPM, cota e SLA | [RN04](../../01-requisitos/regras-de-negocio.md#rn04), [RN90](../../01-requisitos/regras-de-negocio.md#rn90) a [RN92](../../01-requisitos/regras-de-negocio.md#rn92), [ADR-008](../../05-adr/ADR-008-catalogo-das-specs.md) |
| Pseudonimizador | HMAC-SHA256 do documento normalizado, com chave versionada do cofre | [RN71](../../01-requisitos/regras-de-negocio.md#rn71), [RN72](../../01-requisitos/regras-de-negocio.md#rn72), [ADR-006](../../05-adr/ADR-006-pseudonimo-hmac.md) |
| Montador de eventos | Transforma um registro em `chamada.capturada` e `resposta.capturada`, com `eventId` determinístico | [RN60](../../01-requisitos/regras-de-negocio.md#rn60), [RN61](../../01-requisitos/regras-de-negocio.md#rn61) |
| Fluxos | Estado de cada fluxo: vencimento, data coberta, lease, falhas, cota usada | [RN16](../../01-requisitos/regras-de-negocio.md#rn16), [RN20](../../01-requisitos/regras-de-negocio.md#rn20) a [RN23](../../01-requisitos/regras-de-negocio.md#rn23) |
| Planejador | Escolhe `/transactions`, `/transactions-current` ou foto e monta o par de datas | [RN13](../../01-requisitos/regras-de-negocio.md#rn13), [RN14](../../01-requisitos/regras-de-negocio.md#rn14) |
| Limites | Fichas de TPM por transmissora × endpoint; reserva, confirmação e devolução da cota | [RN30](../../01-requisitos/regras-de-negocio.md#rn30) a [RN35](../../01-requisitos/regras-de-negocio.md#rn35), [ADR-007](../../05-adr/ADR-007-tpm-e-cota.md) |
| Paginador | Segue `links.next`, repete páginas, respeita o teto de duração, emite `paginacao.concluida` | [RN40](../../01-requisitos/regras-de-negocio.md#rn40) a [RN46](../../01-requisitos/regras-de-negocio.md#rn46) |
| Política de desfecho | Converte o desfecho em agendamento, bloqueio ou quarentena | [RN36](../../01-requisitos/regras-de-negocio.md#rn36) a [RN39](../../01-requisitos/regras-de-negocio.md#rn39), [RN50](../../01-requisitos/regras-de-negocio.md#rn50) a [RN54](../../01-requisitos/regras-de-negocio.md#rn54) |
| Caixa de saída e enviador | Guardam e entregam os eventos, pelo menos uma vez | [RN62](../../01-requisitos/regras-de-negocio.md#rn62) a [RN66](../../01-requisitos/regras-de-negocio.md#rn66), [ADR-005](../../05-adr/ADR-005-caixa-de-saida-duravel.md) |
| Saúde | Sinal de vida, fotos, semáforo | [RN80](../../01-requisitos/regras-de-negocio.md#rn80) a [RN83](../../01-requisitos/regras-de-negocio.md#rn83) |
| Reativação e auditoria | Reativa com motivo, confere consentimento, registra antes e depois | [RN55](../../01-requisitos/regras-de-negocio.md#rn55), [RN84](../../01-requisitos/regras-de-negocio.md#rn84) |

A coleta ativa passa pelo mesmo pipeline da captura: cada chamada que o worker faz vira um registro com origem `coleta` ([RN10](../../01-requisitos/regras-de-negocio.md#rn10)). Assim, o formato do evento não depende de quem chamou.
