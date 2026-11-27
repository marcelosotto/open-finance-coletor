# Data Model: Fluxos e resumo por transmissora

Nenhuma coleção nova. A spec só lê `fluxos` e `transmissoras`, como gravadas pelas specs 004, 006 e 008.

## `fluxos` (leitura)

| Campo | Uso aqui |
|---|---|
| `_id` | `fluxoId`; ordem e cursor da lista |
| `transmissora` | filtro e grupo do resumo |
| `familia` | filtro e grupo do resumo |
| `estado` | `ativo`, `desligado`, `em_quarentena`, `bloqueado`; filtro e contagens |
| `motivo` | sai na lista e na consulta (nulo quando não há) |
| `consentimentoAutorizado`, `recursoDisponivel`, `expiraEm`, `proximoVencimento` | a condição "na fila" (vencido) |
| `ultimaExecucaoEm` | `ultimaColetaEm` do fluxo e a mais recente da transmissora |

Índice novo: `lista` `{ estado: 1, _id: 1 }`.

## `transmissoras` (leitura)

`_id` (`organisationId`), `nome` e `ativa`. Sem cadastro: nome = `organisationId`, `ativa` = verdadeiro.

## Resumo (calculado, não gravado)

```text
Contagem          total, ativos, desligados, emQuarentena, bloqueados, vencidos
ResumoDaFamilia   familia + Contagem
ResumoDaTransmissora
                  organisationId, nome, ativa
                  + Contagem
                  vencidoMaisAntigoEm (nulo sem vencido)
                  atrasoMinutos = minutos inteiros de agora - vencidoMaisAntigoEm, ou 0
                  ultimaColetaEm (nulo se nunca coletou)
                  familias[] ordenadas pelo nome da família
ResumoDosFluxos   atualizadoEm, totais (Contagem), itens[] ordenados por organisationId
```

Regras:
- uma linha por transmissora com fluxo **ou** cadastro; cadastro sem fluxo sai com zeros;
- os totais juntam as linhas;
- `total` = os quatro estados juntos, mais os de estado desconhecido (que não deveriam existir, mas não somem do total).
