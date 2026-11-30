# C3 — Componentes

Níveis: [C1 — Contexto](C1-contexto.md) · [C2 — Contêineres](C2-conteineres.md) · [C4 — Código](C4-codigo.md)

Este nível mostra os componentes da biblioteca de captura e do worker de coleta, e os três caminhos: captura, coleta ativa e envio.

## Captura (biblioteca)

```mermaid
flowchart LR
  req["Chamada Open Finance<br/><small>CLIENT: handler · SERVER: middleware</small>"]

  subgraph caminho["No caminho da chamada (mínimo)"]
    a1["Copiar dados e instantes<br/><small>timestamp, primeiro e último byte</small>"]
    a2["Enfileirar<br/><small>fila cheia: descarta e conta</small>"]
    a1-->a2
  end
  req -.->|"observa, sem bloquear"| a1

  subgraph fundo["Em segundo plano"]
    p1["Retirar credenciais<br/><small>RN73</small>"]
    p2["Identificar endpoint<br/><small>catálogo embutido</small>"]
    p3["Pseudonimizar<br/><small>HMAC, chave do cofre</small>"]
    p4["Montar eventos<br/><small>eventId determinístico</small>"]
    p5["Filtrar por destino<br/><small>PCM: tudo · MQD: GET 2XX com corpo</small>"]
    p6["Contar 2XX para a cota<br/><small>só CLIENT, RN35</small>"]
    p1-->p2-->p3-->p4-->p5
    p2-->p6
  end
  a2 --> p1

  fm["Fila do Validador MQD"]
  fp["Fila do Validador PCM"]
  p5 --> fm
  p5 --> fp
```

<!-- svg: 02-arquitetura--c4--C3-componentes--1.svg --><sub>🔍 [Abrir o diagrama em tela cheia (SVG, com zoom)](../../diagramas/02-arquitetura--c4--C3-componentes--1.svg)</sub>

## Coleta ativa (worker)

```mermaid
flowchart LR
  subgraph worker["Worker de coleta (um laço por transmissora)"]
    w1["Claim e lease<br/><small>RN20</small>"]
    w2["Planejar janela<br/><small>RN13, RN14</small>"]
    w3["Token do consentimento<br/><small>RN19</small>"]
    w4["Reservar cota<br/><small>RN34: até 20%, para em 70%</small>"]
    w5["Ficha de TPM<br/><small>RN30</small>"]
    w6["Chamar transmissora<br/><small>pela biblioteca · timeout 15 s → 408</small>"]
    w7["Paginar<br/><small>links.next como veio</small>"]
    w8["Política de desfecho<br/><small>RN50 a RN54</small>"]
    w9["Gravar estado<br/><small>após aceite das páginas</small>"]
    w1-->w2-->w3-->w4-->w5-->w6-->w7
    w7-- "tem next" -->w5
    w7-- "fim ou falha" -->w8-->w9
  end

  fl["Fluxos"]
  tk["Cliente do sistema de tokens"]
  lim["Limites"]
  bd["Buffer durável"]
  bt["Base de transações"]
  ren["Renovador de lease"]
  sin["Sincronizador de consentimentos<br/><small>evento + conferência</small>"]

  w1-.->fl
  w3-.->tk
  w4-.->lim
  w5-.->lim
  w6-.->|"eventos de cada página"| bd
  w7-.->|"registros"| bt
  w9-.->bd
  w9-.->fl
  ren-.->fl
  sin-.->fl
```

<!-- svg: 02-arquitetura--c4--C3-componentes--2.svg --><sub>🔍 [Abrir o diagrama em tela cheia (SVG, com zoom)](../../diagramas/02-arquitetura--c4--C3-componentes--2.svg)</sub>

## Envio e operação

```mermaid
flowchart LR
  f["Fila por destino<br/><small>memória ou durável</small>"]
  e1["Montar lote<br/><small>tamanho ou tempo</small>"]
  e2["Enviar ao ingestor"]
  e3["Tratar aceite<br/><small>aceitos saem; recusados: descarte e alerta</small>"]
  e4["Backpressure<br/><small>429 / 503 + Retry-After</small>"]
  f-->e1-->e2-->e3
  e2-->e4-->e1

  sv["Sinal de vida"]
  ft["Fotos por minuto"]
  sa["Saúde e semáforo"]
  re["Reativação"]
  au["Auditoria e histórico"]
  cc["Recebe consumo de cota"]
  sv-->sa
  ft-->sa
  re-->au
```

<!-- svg: 02-arquitetura--c4--C3-componentes--3.svg --><sub>🔍 [Abrir o diagrama em tela cheia (SVG, com zoom)](../../diagramas/02-arquitetura--c4--C3-componentes--3.svg)</sub>

| Componente | Onde roda | Responsabilidade | Regras |
|---|---|---|---|
| Handler e middleware de captura | Biblioteca | Copiam os dados da chamada e enfileiram, sem esperar e sem lançar exceção | [RN05](../../01-requisitos/regras-de-negocio.md#rn05), [RN06](../../01-requisitos/regras-de-negocio.md#rn06), [RNF01](../../01-requisitos/requisitos.md#rnf01) |
| Catálogo | Biblioteca | Casa a URL com o template das specs fixadas; dá versão, família, classe, TPM, cota e SLA | [RN04](../../01-requisitos/regras-de-negocio.md#rn04), [RN90](../../01-requisitos/regras-de-negocio.md#rn90) a [RN93](../../01-requisitos/regras-de-negocio.md#rn93), [ADR-008](../../05-adr/ADR-008-catalogo-das-specs.md) |
| Pseudonimizador | Biblioteca | HMAC-SHA256 do documento normalizado, com a chave única do cofre | [RN71](../../01-requisitos/regras-de-negocio.md#rn71), [RN72](../../01-requisitos/regras-de-negocio.md#rn72), [ADR-006](../../05-adr/ADR-006-pseudonimo-hmac.md) |
| Montador de eventos e filtro | Biblioteca | Transforma a chamada em `chamada.capturada` e, se passar no filtro do MQD, em `resposta.capturada` | [RN60](../../01-requisitos/regras-de-negocio.md#rn60), [RN61](../../01-requisitos/regras-de-negocio.md#rn61), [RN74](../../01-requisitos/regras-de-negocio.md#rn74) |
| Enviador | Biblioteca | Uma fila por destino, lotes, retry e backpressure | [RN62](../../01-requisitos/regras-de-negocio.md#rn62) a [RN66](../../01-requisitos/regras-de-negocio.md#rn66), [ADR-005](../../05-adr/ADR-005-buffer-de-envio.md) |
| Fluxos | Worker | Estado de cada fluxo: vencimento, data coberta, lease, falhas e cota usada | [RN16](../../01-requisitos/regras-de-negocio.md#rn16), [RN20](../../01-requisitos/regras-de-negocio.md#rn20) a [RN23](../../01-requisitos/regras-de-negocio.md#rn23) |
| Sincronizador de consentimentos | Worker | Consome os eventos do sistema de consentimentos e confere a lista periodicamente | [RN18](../../01-requisitos/regras-de-negocio.md#rn18) |
| Planejador | Worker | Escolhe `/transactions`, `/transactions-current` ou foto e monta o par de datas | [RN13](../../01-requisitos/regras-de-negocio.md#rn13), [RN14](../../01-requisitos/regras-de-negocio.md#rn14) |
| Limites | Worker | Fichas de TPM por transmissora × endpoint; reserva, confirmação e devolução da cota | [RN30](../../01-requisitos/regras-de-negocio.md#rn30) a [RN35](../../01-requisitos/regras-de-negocio.md#rn35), [ADR-007](../../05-adr/ADR-007-tpm-e-cota.md) |
| Paginador | Worker | Segue `links.next`, repete páginas, respeita o teto de duração e emite `paginacao.concluida` | [RN40](../../01-requisitos/regras-de-negocio.md#rn40) a [RN46](../../01-requisitos/regras-de-negocio.md#rn46) |
| Gravador da base de transações | Worker | Grava os registros de cada página, com pseudônimo, sem segurar a coleta | [RN47](../../01-requisitos/regras-de-negocio.md#rn47), [ADR-004](../../05-adr/ADR-004-base-de-transacoes-para-engenharia.md) |
| Política de desfecho | Worker | Converte o desfecho em agendamento, bloqueio ou quarentena | [RN36](../../01-requisitos/regras-de-negocio.md#rn36) a [RN39](../../01-requisitos/regras-de-negocio.md#rn39), [RN50](../../01-requisitos/regras-de-negocio.md#rn50) a [RN54](../../01-requisitos/regras-de-negocio.md#rn54) |
| Saúde | API de operação | Sinal de vida, fotos e semáforo | [RN80](../../01-requisitos/regras-de-negocio.md#rn80) a [RN83](../../01-requisitos/regras-de-negocio.md#rn83) |
| Reativação e auditoria | API de operação | Reativa com motivo, confere o consentimento e registra antes e depois | [RN55](../../01-requisitos/regras-de-negocio.md#rn55), [RN84](../../01-requisitos/regras-de-negocio.md#rn84) |
| Consulta de consentimentos | API de operação | Busca por `documentHash`, `accountHash` ou `consentId`, sem gravar o pedido em log | [RN88](../../01-requisitos/regras-de-negocio.md#rn88), [RNF14](../../01-requisitos/requisitos.md#rnf14) |
| Configuração e transmissoras | API de operação | Seções com `ETag` e `If-Match`, histórico com os cabeçalhos do BFF, referência do certificado conferida no cofre | [RN86](../../01-requisitos/regras-de-negocio.md#rn86), [RN87](../../01-requisitos/regras-de-negocio.md#rn87) |
| Alertas | API de operação | Abre e resolve alertas com o nível da plataforma | [RN89](../../01-requisitos/regras-de-negocio.md#rn89) |

A coleta ativa chama as transmissoras pela mesma biblioteca, com a origem `coleta` ([RN10](../../01-requisitos/regras-de-negocio.md#rn10)). Assim, a medição não depende de quem chamou.
