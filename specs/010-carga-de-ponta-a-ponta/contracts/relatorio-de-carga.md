# Contrato: metas do relatório de carga

Cada meta tem valor, limite e resultado (`passou`, `não passou`, `sem leitura`). "Sem leitura" quando falta o arquivo ou a rota que a mede.

| Meta | Como mede | Passa quando | Origem |
|---|---|---|---|
| Vazão | `chamadas` do caminho `gateway` ÷ duração | ≥ 95% do ritmo pedido | RNF02, FR-009 |
| p99 acrescentado | `p99` do `gateway` − `p99` do `direto` | ≤ 10 ms | RNF01 |
| Erro acrescentado | taxa de erro do `gateway` − taxa do `direto` | ≤ 0,5 ponto percentual | RNF01 ("nunca derruba") |
| TPM respeitado | maior minuto da origem `coleta` por transmissora × endpoint, na contagem do ingestor PCM | ≤ 90% do TPM oficial do endpoint (alta: 2.500) | RN30 a RN32 |
| Cota respeitada | total de `respostas423` das transmissoras na saúde depois | 0 | RN37, RN35 |
| Coleta acompanha | na saúde depois, cada transmissora de carga | `coletasUltimaHora` > 0 e `cor` diferente de `vermelho` | RN81 |
| Envio em dia | `envio.bufferIdadeMaisAntigoSegundos` na saúde depois | ≤ 60 s | RNF03 |
| Perda visível | (Δ `captura.chamadasPorResultado` + Δ `captura.descartesPorMotivo`) ÷ `chamadas` do `gateway`, entre antes e depois | ≥ 99% | RNF05 |

Informativo, sem meta: respostas 429 e 529 recebidas pela coleta, por transmissora; status por caminho no k6; ritmo alcançado do caminho direto.
