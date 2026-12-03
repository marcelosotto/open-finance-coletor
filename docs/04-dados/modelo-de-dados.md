# Modelo de dados

Relacionados: [modelo de domínio](../03-design/classes/modelo-de-dominio.md) · [contrato de envio](../01-requisitos/contrato-de-envio.md) · [ADR-002](../05-adr/ADR-002-stack-e-execucao-local.md) · [ADR-004](../05-adr/ADR-004-base-de-transacoes-para-engenharia.md) · [ADR-005](../05-adr/ADR-005-buffer-de-envio.md) · [ADR-007](../05-adr/ADR-007-tpm-e-cota.md)

MongoDB, Redis e ClickHouse foram decididos em 23/11/2026 ([Q07](../07-gerenciamento/perguntas.md#q07), [ADR-002](../05-adr/ADR-002-stack-e-execucao-local.md)). O ClickHouse é gerenciado no modelo BYOC, dentro da conta de nuvem da instituição. As coleções, as chaves e a tabela abaixo continuam proposta.

Tudo aqui pertence à coleta ativa e à API de operação. A biblioteca de captura, nos sistemas da instituição, não grava nada: o buffer dela fica em memória.

## MER

```mermaid
erDiagram
  CONSENTIMENTO ||--o{ RECURSO : "tem"
  RECURSO ||--o{ FLUXO : "é coletado em"
  TRANSMISSORA ||--o{ FLUXO : "é chamada em"
  FLUXO ||--o{ AUDITORIA : "registra"
  FLUXO ||--o{ EVENTO_BUFFER : "gera (pela coleta)"
  FLUXO ||--o{ TRANSACAO : "grava (ClickHouse)"
  INSTANCIA ||--o{ FLUXO : "tem lease de"
  INSTANCIA ||--o{ EVENTO_BUFFER : "tem lease de"
  EVENTO_BUFFER ||--o| DESCARTE : "pode virar"
  CONFIGURACAO ||--o{ HISTORICO : "muda em"
  TRANSMISSORA ||--o{ ALERTA : "pode ter"

  CONSENTIMENTO {
    string consentId PK
    string transmissora
    string pseudonimo
    string versaoDaChave
    string status
    string[] permissoes
    string rejectedBy "rejection.rejectedBy oficial"
    string rejectionReasonCode "rejection.reason.code oficial"
    datetime atualizadoEm
  }
  RECURSO {
    string resourceId PK
    string consentId FK
    string tipo
    string status
    string accountHash "só na família Contas"
    string versaoDaChave
  }
  TRANSMISSORA {
    string organisationId PK
    string nome
    string urlBase
    long qca
    string referenciaDoCertificado "nome do segredo no cofre"
    bool ativa
  }
  FLUXO {
    string id PK "transmissora:familia:resourceId:fluxo"
    string transmissora FK
    string consentId FK
    string resourceId FK
    string familia
    string fluxo
    string estado "ativo, desligado, bloqueado, em_quarentena"
    date dataCoberta
    date dataCobertaAnterior
    datetime proximoVencimento
    int falhasSeguidas "sobe na falha transitória; zera no sucesso e na reativação"
    string ultimoDesfecho
    string ultimoCodigoDeErro
    string motivo "do bloqueio ou da quarentena: consentimento_revogado, nao_autorizado, recurso_indisponivel, falhas_seguidas"
    datetime ultimaColetaEm
    string leaseDono
    datetime leaseAte
    long leaseNumero "cresce a cada claim; cerca da gravação"
  }
  EVENTO_BUFFER {
    string eventId PK
    string destino PK "validador_mqd, validador_pcm"
    string eventType
    string schemaVersion
    string correlationId "a paginação, quando houver"
    long sequencia "crescente por correlationId"
    datetime gravadoEm
    datetime prazoAte "gravadoEm + 15 min"
    string leaseDono
    datetime leaseAte
    int tentativas
    datetime proximaTentativaEm
    string evento "o JSON do evento"
  }
  DESCARTE {
    string eventId PK
    string destino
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
    string chave PK "seção: fluxos (spec 006); as outras na spec 008"
    long versao "cresce a cada mudança; base do ETag"
    json valor "na seção fluxos: ligados, periodicidadeDeRecursos e versoesDesligadas"
    datetime atualizadoEm
  }
  HISTORICO {
    objectId id PK
    string chave FK
    long versao
    string usuario
    string perfil
    string motivo
    string aprovador
    string propostaId
    string correlationId
    json antes
    json depois
    datetime em
  }
  TRANSACAO {
    string recordId "transactionId, billId ou paymentId"
    string familia
    string transmissora
    string resourceId
    string pseudonimo
    string versaoDaChave
    string correlationId
    string fapiInteractionId
    date mes "partição"
    json registro
    datetime coletadoEm
  }
  ALERTA {
    string alertaId PK
    string tipo
    string nivel "vermelho, amarelo, informativo"
    string estado "aberto, resolvido"
    string transmissora
    string detalhe
    datetime abertoEm
    datetime resolvidoEm
  }
  INSTANCIA {
    string instanceId PK
    string host
    string[] papeis "coleta, gateway, operacao"
    datetime iniciadaEm
    datetime ultimoSinalEm
    datetime ultimoCicloEm
    datetime paradaEm
  }
```

<!-- svg: 04-dados--modelo-de-dados--1.svg --><sub>🔍 [Abrir o diagrama em tela cheia (SVG, com zoom)](../diagramas/04-dados--modelo-de-dados--1.svg)</sub>

## MongoDB
| Coleção | Conteúdo | Índices e observações |
|---|---|---|
| `consentimentos` | Cópia mínima do que o sistema de consentimentos informa por evento: status, permissões, `rejection` oficial (`rejectedBy` e `reason.code`), recursos e pseudônimo. Os recursos da família Contas levam o `accountHash` ([UC03](../01-requisitos/casos-de-uso/README.md#uc03), [RN76](../01-requisitos/regras-de-negocio.md#rn76)) | Por `consentId`. `{ pseudonimo: 1, versaoDaChave: 1 }` e `{ "recursos.accountHash": 1 }` para a consulta do back-office ([RNF14](../01-requisitos/requisitos.md#rnf14)). Sem documento nem conta em claro. `conferidoEm` para a conferência periódica, e `{ estado: 1, conferidoEm: 1 }` para os ausentes da lista inteira. Gravação condicional pela versão mais nova (`atualizadoEm`) |
| `fluxos` | Um documento por recurso × fluxo, mais o fluxo `recursos` de cada consentimento: estado, data coberta (`dataCoberta`, só com o aceite dos dois ingestores), vencimento, falhas, lease com `leaseNumero`, e as cópias do consentimento e do recurso usadas no claim (`consentimentoAutorizado`, `expiraEm`, `recursoDisponivel`) | `{ transmissora: 1, proximoVencimento: 1 }` para o claim; `{ consentId: 1 }` para bloquear por consentimento; parcial `{ estado: 1, transmissora: 1 }` só para `bloqueado` e `em_quarentena`. `{ estado: 1, _id: 1 }` (`lista`) para a lista de fluxos da API por estado (spec 009). `{ estado: 1, proximoVencimento: 1, _id: 1 }` (`agenda`) para a lista pela próxima coleta; sem estado, a lista pede os quatro estados e o MongoDB junta as faixas do índice. Chave de shard planejada: `{ transmissora: 1, _id: "hashed" }` |
| `conferencias` | Uma rodada da conferência de consentimentos: tipo (do que mudou ou lista inteira), `atualizadoDesde`, início, fim, resultado, contagens e o motivo curto da falha (`falha`, nulo quando deu certo, [RN81a](../01-requisitos/regras-de-negocio.md#rn81a)) ([RN18a](../01-requisitos/regras-de-negocio.md#rn18a)). O início da última que deu certo define o `atualizadoDesde` da seguinte | `{ resultado: 1, tipo: 1, inicio: -1 }`. TTL de 30 dias |
| `travas` | Travas com lease de quem roda uma tarefa única entre as instâncias, como a conferência de consentimentos, e o pedido de leitura inteira da lista depois da troca da chave ([RN18a](../01-requisitos/regras-de-negocio.md#rn18a), [RN77](../01-requisitos/regras-de-negocio.md#rn77)) | Por `_id`, o nome da trava |
| Redis `tpm:*`, `freio:*` e `cota:*` | O TPM por transmissora × endpoint × minuto cheio, o freio depois de um 529 e a cota por transmissora × endpoint × objeto × cliente × mês, com a parte da coleta, a dos produtos e a reservada ([ADR-007](../05-adr/ADR-007-tpm-e-cota.md), spec 005) | O cliente é o `documentHash`. Expiram em 2 minutos, no tempo do freio e em 40 dias |
| `buffer_de_envio` | Eventos da coleta ativa ainda não aceitos pelo ingestor, um documento por evento × destino, com lease de envio ([RN62](../01-requisitos/regras-de-negocio.md#rn62)). Traz `correlationId` e `sequencia`, para a página seguinte esperar o aceite da anterior ([RN65](../01-requisitos/regras-de-negocio.md#rn65)), e `prazoAte` | `{ destino: 1, proximaTentativaEm: 1, leaseAte: 1 }` para reservar lote; `{ destino: 1, correlationId: 1, sequencia: 1 }` para a ordem; `{ prazoAte: 1 }` para a desistência. Gravação com `writeConcern: majority` ([RNF04](../01-requisitos/requisitos.md#rnf04)). O documento sai quando é aceito ou quando o prazo de envio de 15 minutos acaba ([RN63](../01-requisitos/regras-de-negocio.md#rn63)) |
| `aceites` | Registro mínimo do aceite da coleta ativa: `eventId`, destino, `correlationId` e hora, sem dado do evento ([RN62](../01-requisitos/regras-de-negocio.md#rn62)) | `{ correlationId: 1, destino: 1 }` para o worker conferir as páginas aceitas pelos dois destinos ([RN16](../01-requisitos/regras-de-negocio.md#rn16)). Sai quando a coleta termina ou é marcada como não finalizada, com TTL de segurança de 7 dias |
| `desistencias` | `correlationId` e destino das paginações cujo envio desistiu depois do prazo, para a coleta marcar como não finalizada ([RN63](../01-requisitos/regras-de-negocio.md#rn63)) | Um documento por `correlationId` × destino. TTL de 7 dias |
| `descartes` | `eventId`, destino e motivo dos eventos da coleta que não vão chegar: recusados pelo ingestor ou desistidos depois do prazo de envio (`envio_falhou`), sem o corpo ([RN63](../01-requisitos/regras-de-negocio.md#rn63)) | TTL de 30 dias |
| `auditoria` | Reativações e mudanças de estado feitas pela operação, com `usuario`, `perfil`, `motivo`, `aprovador`, `propostaId`, `correlationId`, antes e depois ([RN84](../01-requisitos/regras-de-negocio.md#rn84), [RN86](../01-requisitos/regras-de-negocio.md#rn86)) | `{ fluxoId: 1, em: -1 }`, lido pela API da mais nova para a mais antiga |
| `transmissoras` | Cadastro das transmissoras (spec 008): `nome`, `ativa`, `versao` e `atualizadoEm`. Sem endereço, certificado nem QCA, porque a coleta vai pelo proxy e o QCA é calculado ([ADR-010](../05-adr/ADR-010-gateway-de-medicao.md)). Com `ativa` falso, os fluxos dela ficam fora do claim; sem documento, a transmissora conta como ativa | Por `organisationId`. `versao` para o `ETag`, com gravação condicional ([RN87](../01-requisitos/regras-de-negocio.md#rn87)). As mudanças vão para `historico`, na seção `transmissoras`, na mesma transação |
| `alertas` | Alertas do Coletor, com nível da plataforma e estado ([RN89](../01-requisitos/regras-de-negocio.md#rn89)) | `{ estado: 1, nivel: 1, abertoEm: -1 }`; único parcial `{ tipo: 1, transmissora: 1 }` só para `estado: "aberto"`, para um só aberto por tipo e transmissora. Os resolvidos saem com TTL de 90 dias em `resolvidoEm` |
| `configuracao` e `historico` | Uma seção por documento (`_id`, `versao`, `valor`, `atualizadoEm`): `fluxos` (spec 006), `cota`, `filtro-mqd`, `semaforo`, `coleta` e `destinos-de-alerta` (spec 008). Sem documento, a primeira leitura grava a versão 1 com o valor da configuração do serviço. O histórico guarda `secao`, `chave`, `versao`, `acao` (`semente`, `alterar`, `cadastrar_transmissora`, `alterar_transmissora`), antes, depois e os cabeçalhos da [RN86](../01-requisitos/regras-de-negocio.md#rn86) | `versao` por seção para o `ETag`, com gravação condicional ([RN87](../01-requisitos/regras-de-negocio.md#rn87)). A mudança e o registro no histórico gravam numa transação só: sem histórico, a mudança não vale ([RN84](../01-requisitos/regras-de-negocio.md#rn84)). Toda instância relê a cada 30 s ([RNF12](../01-requisitos/requisitos.md#rnf12)). `{ secao: 1, em: -1 }` no histórico |
| `instancias` | Sinal de vida de cada instância, a cada 30 s: `host`, `papeis`, `iniciadaEm`, `ultimoSinalEm`, `ultimoCicloEm` e `paradaEm` ([RN80](../01-requisitos/regras-de-negocio.md#rn80)) | Por `_id`, o nome da instância. TTL de 24 h em `ultimoSinalEm` |
| `fotos_de_saude` | Um documento por minuto: `transmissoras[]` (`organisationId`, `vencidos`, `maisAntigoEm`, `coletas`) e `buffer` (`tamanho`, `idadeMaisAntigoSegundos`, `descartes`) ([RN83](../01-requisitos/regras-de-negocio.md#rn83)) | Por `_id`, o minuto. TTL de 30 dias em `em`. Trava do minuto em `travas` (`_id` = `saude:{aaaaMMddHHmm}`, com `expiraEm` e TTL de 1 h), para uma só instância gravar |

## Redis
| Chave | Conteúdo | Expira |
|---|---|---|
| `tpm:{transmissora}:{endpoint}` | Balde de fichas: fichas e último instante, pelo relógio do Redis, com script Lua atômico ([RN30](../01-requisitos/regras-de-negocio.md#rn30)) | Tempo de recarga + 60 s |
| `tpm-reduzido:{transmissora}` | Redução temporária depois de 529 ([RN38](../01-requisitos/regras-de-negocio.md#rn38)) | O tempo configurado |
| `cota-coleta:{transmissora}:{mes}:{endpoint}:{objeto}:{pseudonimo}` | Respostas 2XX da coleta no mês, para o teto de 20% ([RN33](../01-requisitos/regras-de-negocio.md#rn33), [RN34](../01-requisitos/regras-de-negocio.md#rn34)) | 40 dias |
| `cota-produtos:{...mesma chave}` | Respostas 2XX dos produtos no mês, pela contagem da biblioteca, para o teto de 70% do total ([RN35](../01-requisitos/regras-de-negocio.md#rn35)) | 40 dias |
| `cota-reservada:{...mesma chave}` | Reservas em andamento, devolvidas sem 2XX ([RN34](../01-requisitos/regras-de-negocio.md#rn34)) | 2 h |
| `saude:{aaaaMMddHHmm}` | Hash das contagens da saúde no minuto, somadas por todas as instâncias: `coletas\|{t}`, `falhas\|{t}`, `r429\|{t}`, `r423\|{t}`, `r529\|{t}`, `quarentenas\|{t}`, `parametros_invalidos`, `base\|{resultado}`, `gateway\|{resultado}`, `gateway_descarte\|{motivo}`, `aceites\|{destino}` e `descartes\|{destino}\|{motivo}` ([RN81](../01-requisitos/regras-de-negocio.md#rn81), spec 007) | 2 h |

O cliente entra na chave só como pseudônimo. Redis perdido zera os contadores: o risco é chamar além da cota e receber 423, que a transmissora controla ([R12](../07-gerenciamento/riscos.md)).

## ClickHouse
| Tabela | Conteúdo | Observações |
|---|---|---|
| `transacoes` | Um registro por item de `data[]` das páginas da coleta ativa ([RN47](../01-requisitos/regras-de-negocio.md#rn47)) | `MergeTree` particionada por mês, ordenada por `transmissora`, `familia`, `resourceId`, `recordId`. TTL igual à retenção, pendente do jurídico ([Q09](../07-gerenciamento/perguntas.md#q09)). Roda no ClickHouse BYOC; o acesso de operação do fornecedor também depende do jurídico ([Q12](../07-gerenciamento/perguntas.md#q12)). Acesso só do time de engenharia de Open Finance. A deduplicação fica na leitura ([RN15](../01-requisitos/regras-de-negocio.md#rn15)) |
| `execucoes` | Uma linha por coleta terminada, com a chamada que falhou e o envelope de erro oficial até 4 KB nas coletas sem sucesso ([RN95](../01-requisitos/regras-de-negocio.md#rn95), [RN96](../01-requisitos/regras-de-negocio.md#rn96), [ADR-012](../05-adr/ADR-012-execucoes-da-coleta-no-clickhouse.md)) | `MergeTree` particionada por dia, ordenada por `transmissora`, `familia`, `fluxo`, `em`, com bloom filter no `fluxoId`. TTL de 30 dias, configurável. Mesma chave de ligar e desligar da `transacoes` e o mesmo acesso restrito |

## O que não é gravado
- **Documento do cliente em claro:** vira pseudônimo na biblioteca e é descartado ([RN71](../01-requisitos/regras-de-negocio.md#rn71)).
- **Conta em claro:** vira `accountHash` e é descartada. O par `accountId` → `accountHash` da biblioteca fica só em memória ([RN76](../01-requisitos/regras-de-negocio.md#rn76)).
- **Certificado da transmissora:** fica no cofre. O Coletor guarda só a referência.
- **Credenciais:** `Authorization`, tokens, cookies e segredos são retirados na biblioteca ([RN73](../01-requisitos/regras-de-negocio.md#rn73)). O token de acesso da coleta fica só em memória, pelo tempo de vida dele.
- **Corpos de resposta:** o corpo sai no evento `resposta.capturada` e só fica no buffer até o aceite. A base de transações guarda os registros de `data[]`, não o corpo inteiro ([ADR-004](../05-adr/ADR-004-base-de-transacoes-para-engenharia.md)).
- **Tráfego dos sistemas da instituição:** a biblioteca não grava nada. Fora do buffer em memória, o evento só existe nos ingestores.
- **`pagination-key`:** nunca vai para o banco. Uma queda no meio da paginação recomeça a janela da página 1 ([RN16](../01-requisitos/regras-de-negocio.md#rn16)).
