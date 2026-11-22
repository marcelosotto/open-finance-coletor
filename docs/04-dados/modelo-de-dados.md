# Modelo de dados

Relacionados: [modelo de domínio](../03-design/classes/modelo-de-dominio.md) · [contrato de saída](../01-requisitos/contrato-de-saida.md) · [ADR-002](../05-adr/ADR-002-stack-dotnet-mongodb-redis.md) · [ADR-004](../05-adr/ADR-004-sem-armazenamento-de-transacoes.md) · [ADR-005](../05-adr/ADR-005-caixa-de-saida-duravel.md) · [ADR-007](../05-adr/ADR-007-tpm-e-cota.md)

MongoDB e Redis são proposta, pendentes de [Q07](../07-gerenciamento/perguntas.md#q07). As coleções e as chaves abaixo também são proposta.

## MER

```mermaid
erDiagram
  CONSENTIMENTO ||--o{ RECURSO : "tem"
  RECURSO ||--o{ FLUXO : "é coletado em"
  TRANSMISSORA ||--o{ FLUXO : "é chamada em"
  FLUXO ||--o{ AUDITORIA : "registra"
  FLUXO ||--o{ EVENTO_SAIDA : "gera (pela coleta)"
  INSTANCIA ||--o{ FLUXO : "tem lease de"
  INSTANCIA ||--o{ EVENTO_SAIDA : "tem lease de"
  EVENTO_SAIDA ||--o| DESCARTE : "pode virar"
  CONFIGURACAO ||--o{ HISTORICO : "muda em"

  CONSENTIMENTO {
    string consentId PK
    string transmissora
    string pseudonimo
    string versaoDaChave
    string status
    string[] permissoes
    datetime atualizadoEm
  }
  RECURSO {
    string resourceId PK
    string consentId FK
    string tipo
    string status
  }
  TRANSMISSORA {
    string organisationId PK
    string nome
    string urlBase
    long qca
  }
  FLUXO {
    string id PK "transmissora:familia:resourceId:fluxo"
    string transmissora FK
    string consentId FK
    string resourceId FK
    string familia
    string fluxo
    string estado "ativo, bloqueado, em_quarentena"
    date dataCoberta
    date dataCobertaAnterior
    datetime proximoVencimento
    int falhasSeguidas
    string ultimoDesfecho
    string ultimoCodigoDeErro
    datetime ultimaColetaEm
    string leaseDono
    datetime leaseAte
  }
  EVENTO_SAIDA {
    string eventId PK
    string eventType
    string schemaVersion
    string chaveDaColeta "fluxo + coleta, quando houver"
    datetime timestamp
    datetime gravadoEm
    string leaseDono
    datetime leaseAte
    int tentativas
    binary carga
  }
  DESCARTE {
    string eventId PK
    string motivo
    datetime em
  }
  AUDITORIA {
    objectId id PK
    string fluxoId FK
    string acao
    string usuario
    string motivo
    json antes
    json depois
    datetime em
  }
  CONFIGURACAO {
    string chave PK "fluxo, periodicidade, versão desligada, limites"
    json valor
  }
  HISTORICO {
    objectId id PK
    string chave FK
    string usuario
    json antes
    json depois
    datetime em
  }
  INSTANCIA {
    string instanceId PK
    string host
    datetime iniciadaEm
    datetime ultimoSinalEm
    datetime paradaEm
  }
```

## MongoDB
| Coleção | Conteúdo | Índices e observações |
|---|---|---|
| `consentimentos` | Cópia mínima do que o gestor informa: status, permissões, recursos e pseudônimo ([UC03](../01-requisitos/casos-de-uso/README.md#uc03)) | Por `consentId`. Sem documento em claro. A forma depende de [Q06](../07-gerenciamento/perguntas.md#q06) |
| `fluxos` | Um documento por recurso × fluxo: estado, data coberta, vencimento, falhas, lease | `{ transmissora: 1, proximoVencimento: 1 }` para o claim; `{ consentId: 1 }` para bloquear por consentimento; parcial `{ estado: 1, transmissora: 1 }` só para `bloqueado` e `em_quarentena`. Chave de shard planejada: `{ transmissora: 1, _id: "hashed" }` |
| `caixa_de_saida` | Eventos ainda não aceitos pela ingestão, com lease de envio ([RN62](../01-requisitos/regras-de-negocio.md#rn62)) | `{ leaseAte: 1, gravadoEm: 1 }` para reservar lote; `{ chaveDaColeta: 1 }` para o worker saber se todas as páginas foram aceitas ([RN16](../01-requisitos/regras-de-negocio.md#rn16)). Gravação com `writeConcern: majority` ([RNF04](../01-requisitos/requisitos.md#rnf04)). O documento sai quando é aceito |
| `descartes` | Eventos recusados pela ingestão, com o motivo ([RN63](../01-requisitos/regras-de-negocio.md#rn63)) | TTL igual à retenção ([Q09](../07-gerenciamento/perguntas.md#q09)) |
| `auditoria` | Reativações e mudanças de estado feitas pela operação ([RN84](../01-requisitos/regras-de-negocio.md#rn84)) | `{ fluxoId: 1, em: -1 }` |
| `configuracao` e `historico` | Fluxos, periodicidade, versões desligadas, limites do semáforo, com antes e depois | Lida por cache de até 30 s ([RNF12](../01-requisitos/requisitos.md#rnf12)) |
| `instancias` | Sinal de vida de cada instância ([RN80](../01-requisitos/regras-de-negocio.md#rn80)) | TTL de 24 h em `ultimoSinalEm` |
| `fotos_de_saude` | A cada minuto, por transmissora: vencidos, mais antigo, coletados, tamanho da caixa e descartes ([RN83](../01-requisitos/regras-de-negocio.md#rn83)) | TTL de 30 dias. Trava por minuto em `travas` (TTL de 1 h), para uma só instância gravar |

## Redis
| Chave | Conteúdo | Expira |
|---|---|---|
| `tpm:{transmissora}:{endpoint}` | Balde de fichas: fichas e último instante, pelo relógio do Redis, com script Lua atômico ([RN30](../01-requisitos/regras-de-negocio.md#rn30)) | Tempo de recarga + 60 s |
| `tpm-reduzido:{transmissora}` | Redução temporária depois de 529 ([RN38](../01-requisitos/regras-de-negocio.md#rn38)) | O tempo configurado |
| `cota:{transmissora}:{mes}:{endpoint}:{objeto}:{pseudonimo}` | Respostas 2XX no mês: as da coleta e as de outros sistemas, capturadas ([RN33](../01-requisitos/regras-de-negocio.md#rn33) a [RN35](../01-requisitos/regras-de-negocio.md#rn35)) | 40 dias |
| `cota-reservada:{...mesma chave}` | Reservas em andamento, devolvidas sem 2XX ([RN34](../01-requisitos/regras-de-negocio.md#rn34)) | 2 h |

O cliente entra na chave só como pseudônimo. Redis perdido zera os contadores: o risco é chamar além da cota e receber 423, que a transmissora controla ([R12](../07-gerenciamento/riscos.md)).

## O que não é gravado
- **Documento do cliente em claro:** vira pseudônimo no pipeline e é descartado ([RN71](../01-requisitos/regras-de-negocio.md#rn71)).
- **Credenciais:** `Authorization`, tokens, cookies e segredos são retirados no adaptador ([RN73](../01-requisitos/regras-de-negocio.md#rn73)). O token de acesso da coleta fica só em memória, pelo tempo de vida dele.
- **Transações e corpos de resposta:** não há base de transações. O corpo sai no evento `resposta.capturada` e só fica na caixa de saída até o aceite ([ADR-004](../05-adr/ADR-004-sem-armazenamento-de-transacoes.md), [Q12](../07-gerenciamento/perguntas.md#q12)).
- **`pagination-key`:** nunca vai para o banco. Uma queda no meio da paginação recomeça a janela da página 1 ([RN16](../01-requisitos/regras-de-negocio.md#rn16)).
