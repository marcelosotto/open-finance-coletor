# Data Model: Coleta e limites

**Spec**: [spec.md](spec.md) | **Research**: [research.md](research.md) | **Base**: [modelo de dados](../../docs/04-dados/modelo-de-dados.md)

## `fluxos` (MongoDB), campos novos

| Campo | Tipo | Regra |
|---|---|---|
| `dataCoberta` | date? | Até onde o fluxo foi coletado com o aceite dos dois ingestores (RN16). Nulo: nunca coletado |
| `ultimoCorrelationId` | string? | A última paginação, para a consulta |

A gravação do resultado (spec 004) passa a receber o próximo vencimento e a data coberta do desfecho, sempre com a cerca do lease.

## Redis

| Chave | Tipo | Conteúdo | Expira |
|---|---|---|---|
| `tpm:{transmissora}:{endpoint}:{yyyyMMddHHmm}` | contador | Requisições da coleta naquele minuto | 2 min |
| `freio:{transmissora}` | texto | O fator de redução depois de um 529 | Configurável, padrão 5 min |
| `cota:{transmissora}:{endpoint}:{objeto}:{cliente}:{yyyyMM}` | hash | `coleta`, `produtos`, `reservado` | 40 dias |

O `endpoint` é o template oficial (`/open-banking/accounts/v2/accounts/{accountId}/transactions`), o `objeto` é o `resourceId` ou o `consentId`, e o `cliente` é o `documentHash`. Nenhuma chave traz documento ou conta em claro.

## ClickHouse: `transacoes`

| Coluna | Tipo |
|---|---|
| `transmissora` | `LowCardinality(String)` |
| `familia`, `fluxo` | `LowCardinality(String)` |
| `resourceId` | `String` |
| `documentHash`, `versaoDaChave` | `String` |
| `correlationId` | `String` |
| `pagina` | `UInt32` |
| `coletadoEm` | `DateTime64(3, 'UTC')` |
| `registro` | `String` (o item de `data[]` em JSON) |

`ENGINE = MergeTree PARTITION BY toYYYYMM(coletadoEm) ORDER BY (transmissora, familia, resourceId, coletadoEm) TTL toDateTime(coletadoEm) + INTERVAL {dias} DAY`.

## Domínio

| Tipo | Onde | Papel |
|---|---|---|
| `Janela` | `Dominio.Coleta` | Rota, data inicial, data final e nomes dos filtros |
| `RotasDaColeta` | `Dominio.Coleta` | A tabela da família:fluxo para a rota, os filtros e a variante recente |
| `ProximaPagina` | `Dominio.Coleta` | Traduz o `links.next` do banco para o caminho do proxy, sem mudar caminho nem consulta |
| `DesfechoDaColeta` | `Dominio.Coleta` | Os desfechos e o próximo vencimento de cada um (FR-007) |
| `FaixaDeTpm` | `Dominio.Coleta` | O TPM pela classe e, na alta, pelas faixas do QCA |
| `TetosDaCota` | `Dominio.Coleta` | Os tetos de 20% e 70% e a periodicidade que cabe na cota (RN17) |
| `MesDaCota` | `Dominio.Coleta` | O mês civil de Brasília e o início do mês seguinte |
| `ResumoDaPaginacao` | `Dominio.Coleta` | Registros, identificadores e total declarado de uma página |

## Execução, do claim ao avanço

```mermaid
stateDiagram-v2
  [*] --> Janela
  Janela --> Cota: rota e datas
  Cota --> SemCota: teto de 20% ou 70%
  Cota --> Pagina: reservada
  Pagina --> Pagina: next, ficha de TPM
  Pagina --> Repete: 5xx, timeout, rede (até 3)
  Repete --> Pagina
  Pagina --> Espera429: 429
  Espera429 --> Pagina
  Pagina --> Recusada: 422 de chave
  Pagina --> Limite: 423
  Pagina --> Aceite: sem next, resumo enviado
  Aceite --> Sucesso: dois ingestores aceitaram
  Aceite --> FalhaNoEnvio: desistência ou prazo
  SemCota --> [*]
  Recusada --> [*]
  Limite --> [*]
  Sucesso --> [*]
  FalhaNoEnvio --> [*]
```
