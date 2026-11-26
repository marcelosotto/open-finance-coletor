# Data Model: Saúde e operação

**Spec**: [spec.md](spec.md) | **Research**: [research.md](research.md)

## MongoDB

### `instancias` (nova em código; já no modelo de dados)
| Campo | Tipo | Observação |
|---|---|---|
| `_id` | string | nome da instância (host:processo:guid) |
| `host` | string | |
| `papeis` | string[] | `coleta`, `gateway`, `operacao` |
| `iniciadaEm` | data | |
| `ultimoSinalEm` | data | TTL de 24 h |
| `ultimoCicloEm` | data ou nulo | último ciclo do agendador |
| `paradaEm` | data ou nulo | desligamento normal |

### `fotos_de_saude`
| Campo | Tipo | Observação |
|---|---|---|
| `_id` | data | o minuto, truncado |
| `em` | data | o mesmo minuto; TTL de 30 dias |
| `transmissoras` | array de `{ organisationId, vencidos, maisAntigoEm, coletas }` | |
| `buffer` | `{ tamanho, idadeMaisAntigoSegundos, descartes }` | |

### `alertas`
| Campo | Tipo | Observação |
|---|---|---|
| `_id` | string | GUID |
| `tipo` | string | um dos oito tipos da spec (FR-014) |
| `nivel` | string | `vermelho`, `amarelo`, `informativo` |
| `estado` | string | `aberto`, `resolvido` |
| `transmissora` | string ou nulo | |
| `detalhe` | string | só números e nomes de transmissora |
| `abertoEm` | data | |
| `resolvidoEm` | data ou nulo | TTL de 90 dias |

Índices: `{ estado: 1, nivel: 1, abertoEm: -1 }`; único parcial `{ tipo: 1, transmissora: 1 }` com `estado: "aberto"`; TTL em `resolvidoEm`.

### `travas`
A trava do minuto: `_id = "saude:{aaaaMMddHHmm}"`, `dono`, `expiraEm` (TTL). As outras travas não têm `expiraEm`.

## Redis
| Chave | Conteúdo | Expira |
|---|---|---|
| `saude:{aaaaMMddHHmm}` | hash de contagens do minuto, com as chaves da [research R1](research.md#r1-de-onde-vêm-as-contagens-por-minuto) | 2 h |

## Domínio
- `Instancia` e `RegrasDaInstancia.Ativa(agora)`.
- `LinhaDaTransmissora` (vencidos, maisAntigoEm, coletas, falhas, 429, 423, 529, quarentena, bloqueados, total).
- `LimitesDoSemaforo`, `Cor` (`verde`, `amarelo`, `vermelho`), `Semaforo.Calcular` → cor, motivo, cor por linha.
- `LimitesDosAlertas`, `TiposDeAlerta`, `AlertaDesejado`, `CondicoesDeAlerta.Avaliar`.
- `JanelaDaSerie.Validar(de, ate)`.
