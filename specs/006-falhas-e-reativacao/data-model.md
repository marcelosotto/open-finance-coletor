# Data Model: Falhas e reativação

**Spec**: [spec.md](spec.md) | **Origem**: [modelo de dados](../../docs/04-dados/modelo-de-dados.md)

## `fluxos` (campos novos ou com uso novo)

| Campo | Tipo | Regra |
|---|---|---|
| `falhasSeguidas` | int | Ausente vale 0. Sobe 1 a cada falha transitória; o `sucesso` e a reativação zeram |
| `ultimoCodigoDeErro` | string? | O status ou o código oficial da última falha (`500`, `timeout`, `STATUS_RESOURCE_UNAVAILABLE`, `PARAMETRO_INVALIDO`, `token_do_proxy_recusado`); nulo no sucesso |
| `motivo` | string? | Já existe (spec 004). Ganha `nao_autorizado`, `recurso_indisponivel` e `falhas_seguidas` (quarentena). A reativação limpa |
| `estado` | string | Agora a gravação do resultado pode mudá-lo (antes, a spec 004 proibia) |

### Transições de `estado`

```mermaid
stateDiagram-v2
  ativo --> em_quarentena: 5ª falha seguida
  ativo --> bloqueado: nao_autorizado, recurso_indisponivel, consentimento REJECTED
  desligado --> bloqueado: nao_autorizado, recurso_indisponivel, consentimento REJECTED
  em_quarentena --> bloqueado: consentimento REJECTED
  em_quarentena --> ativo: reativação (fluxo ligado)
  em_quarentena --> desligado: reativação (fluxo desligado)
  bloqueado --> ativo: reativação com AUTHORISED (fluxo ligado)
  bloqueado --> desligado: reativação com AUTHORISED (fluxo desligado)
```

- `desligado` com a 5ª falha continua `desligado`.
- `bloqueado` vence `desligado` e `em_quarentena`.
- O claim continua pegando só `ativo`.

### Política de desfecho

| Desfecho | Contagem | Próximo vencimento | Estado |
|---|---|---|---|
| `sucesso` | 0 | periodicidade | — |
| `aguardando_retry` | igual | o da execução (`Retry-After` ou 60 s) | — |
| `sem_cota`, `limite_mensal` | igual | início do mês seguinte | — |
| `falha_no_envio` | igual | 5 min | — |
| `recurso_indisponivel_temporario` | igual | 24 h | — |
| `falha_transitoria`, `timeout`, `paginacao_recusada`, `parametro_invalido` | +1 | passo da contagem anterior (5 min, 30 min, 2 h, 6 h, 24 h) ±20%; com a nova contagem em 5, nenhum | `em_quarentena` (se `ativo`), motivo `falhas_seguidas` |
| `nao_autorizado` | igual | — | `bloqueado`, motivo `nao_autorizado` |
| `recurso_indisponivel` | igual | — | `bloqueado`, motivo `recurso_indisponivel` |

Na quarentena e no bloqueio o `proximoVencimento` não muda; a reativação põe para agora.

## `auditoria`

| Campo | Tipo | Regra |
|---|---|---|
| `_id` | ObjectId | |
| `fluxoId` | string | |
| `acao` | string | `reativar` |
| `usuario` | string | obrigatório |
| `motivo` | string | obrigatório |
| `antes` | doc | `estado`, `motivo`, `falhasSeguidas` |
| `depois` | doc | os mesmos campos |
| `em` | date | |
| `correlationId` | string | do pedido |

Índice `{ fluxoId: 1, em: -1 }`. Sem documento, conta ou token.

## `configuracao` (seção `fluxos`)

| Campo | Tipo | Regra |
|---|---|---|
| `_id` | string | `fluxos` |
| `versao` | long | 1 na semente; +1 a cada mudança |
| `valor.ligados` | array | `{ familia, fluxo, periodicidade }` |
| `valor.periodicidadeDeRecursos` | string | ISO 8601 |
| `valor.versoesDesligadas` | array de string | `api:vN`, como `accounts:v1` |
| `atualizadoEm` | date | |

## `historico`

| Campo | Tipo | Regra |
|---|---|---|
| `_id` | ObjectId | |
| `secao` | string | `fluxos` |
| `versao` | long | a versão gravada |
| `usuario`, `motivo` | string | obrigatórios |
| `antes`, `depois` | doc | o `valor` antes e depois (`antes` nulo na semente) |
| `em` | date | |
| `correlationId` | string | |

Índice `{ secao: 1, em: -1 }`.
