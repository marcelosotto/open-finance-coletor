# Operação e saúde do Coletor

Relacionados: [regras de saúde](../01-requisitos/regras-de-negocio.md#saúde-e-operação) · [UC08](../01-requisitos/casos-de-uso/README.md#uc08) · [UC10](../01-requisitos/casos-de-uso/README.md#uc10) · [saude-do-coletor.feature](../01-requisitos/gherkin/saude-do-coletor.feature)

## Painel de saúde
- **Semáforo** com o motivo em destaque, que nomeia o pior caso, por exemplo "Banco Lento com 2h de atraso (e mais 1 banco)" ([RN82](../01-requisitos/regras-de-negocio.md#rn82)).
- **Tabela por transmissora:** vencidos, atraso, coletas na última hora, 429, 423 e 529, taxa de erro, quarentena e bloqueados ([RN81](../01-requisitos/regras-de-negocio.md#rn81)). A linha tem a cor do semáforo.
- **Captura:** registros por segundo por papel, URLs fora do catálogo e descartes nos adaptadores.
- **Caixa de saída:** tamanho, idade do evento mais antigo, ritmo de aceite pela ingestão e descartes por motivo.
- **Instâncias:** ativas e paradas, com a hora do último ciclo ([RN80](../01-requisitos/regras-de-negocio.md#rn80)).
- **Gráficos de 24 h:** fila e ritmo, com filtro por transmissora ([RN83](../01-requisitos/regras-de-negocio.md#rn83)).
- Atualiza a cada 30 s e mostra a hora da última atualização.

## Fluxos com atenção
Abas **Em quarentena** e **Bloqueados**, com filtros por transmissora e família e paginação. "Reativar" por linha ou em lote, sempre com diálogo de motivo obrigatório ([RN55](../01-requisitos/regras-de-negocio.md#rn55)).

## Alertas
| Alerta | Quando | Severidade |
|---|---|---|
| Nenhuma instância ativa | Sem sinal de vida por mais de 2 minutos | Crítica |
| Descarte | Qualquer descarte em 5 minutos ([RN66](../01-requisitos/regras-de-negocio.md#rn66)) | Crítica |
| Atraso de entrega | p99 acima de 60 s ([RNF03](../01-requisitos/requisitos.md#rnf03)) | Alta |
| Atraso da coleta | Vencido mais antigo acima de 60 minutos | Alta |
| 422 de parâmetro | Qualquer ocorrência ([RN54](../01-requisitos/regras-de-negocio.md#rn54)) | Média |
| Quarentena em massa | Mais de 1% dos fluxos de uma transmissora numa hora | Média |

## Configuração
| Opção | Padrão | Regra |
|---|---|---|
| Lease | 2 min, renovado a cada 40 s | [RN20](../01-requisitos/regras-de-negocio.md#rn20) |
| Teto por claim | 1.000 fluxos por transmissora | [RN22](../01-requisitos/regras-de-negocio.md#rn22) |
| Fração do TPM | 0,9 | [RN32](../01-requisitos/regras-de-negocio.md#rn32) |
| Reserva de cota | 20% | [RN34](../01-requisitos/regras-de-negocio.md#rn34) |
| Timeout | 15 s, registrado como 408 | [RN39](../01-requisitos/regras-de-negocio.md#rn39) |
| Teto de paginação | 50 min | [RN42](../01-requisitos/regras-de-negocio.md#rn42) |
| Repetições por página | 3 | [RN44](../01-requisitos/regras-de-negocio.md#rn44) |
| Backoff | 5 min, 30 min, 2 h, 6 h, 24 h, ±20% | [RN50](../01-requisitos/regras-de-negocio.md#rn50) |
| Falhas até a quarentena | 5 | [RN51](../01-requisitos/regras-de-negocio.md#rn51) |
| Semáforo | vermelho 60 min; amarelo 15 min ou 5% de erro | [RN82](../01-requisitos/regras-de-negocio.md#rn82) |
