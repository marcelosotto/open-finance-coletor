# Modelo de dados: Contrato e envio

**Spec**: [spec.md](spec.md) · **Plano**: [plan.md](plan.md) · **Pesquisa**: [research.md](research.md)

Os campos dos eventos são os do [contrato de envio 0.5.0](../../docs/01-requisitos/contrato-de-envio.md) e não se repetem aqui. Os JSON Schema em [contracts/](contracts/) são a forma executável deles. Este arquivo cobre o que o contrato não descreve: os tipos do envio, os estados e os documentos do MongoDB.

## Evento (projeto `Contrato`)

| Tipo | Campos | Regras |
|---|---|---|
| `Envelope` | `eventId`, `eventType`, `schemaVersion`, `source`, `environment`, `producer`, `producedAt` | Todos obrigatórios. `schemaVersion` é `0.5.0` nesta spec. `source` é `trafego`, `coleta` ou `carga`. `producedAt` é UTC com milissegundos |
| `ChamadaCapturada` | Envelope mais os campos da [seção do evento](../../docs/01-requisitos/contrato-de-envio.md#chamada-capturada) | Sem `body`, `query`, `url` nem `document` ([RN73](../../docs/01-requisitos/regras-de-negocio.md#rn73)). `hmacKeyVersion` é obrigatório quando houver `documentHash` ou `accountHash` |
| `RespostaCapturada` | Envelope mais os campos da [seção do evento](../../docs/01-requisitos/contrato-de-envio.md#resposta-capturada) | `body` é obrigatório, salvo com `bodySkipReason` `corpo_grande_demais`. O corpo vai inteiro |
| `PaginacaoConcluida` | Envelope mais os campos da [seção do evento](../../docs/01-requisitos/contrato-de-envio.md#paginacao-concluida) | `role` é sempre `CLIENT`. `pages[]` tem pelo menos 1 item |
| `IdDoEvento` | `De(eventType, captureId)` e `DaPaginacao(correlationId)` | UUID v5 com o namespace `0338b241-8e4e-4b16-9f35-0eed76751e51` e o nome `{eventType}:{captureId}` ou `paginacao.concluida:{correlationId}` ([R2](research.md#r2-eventid-em-uuid-v5)) |
| `RespostaDoIngestor` | `rejected[]`, cada item com `index` (inteiro ≥ 0) e `reason` (texto) | Posição fora do lote ou repetida torna a resposta inválida ([R9](research.md#r9-leitura-da-resposta-do-ingestor)) |

**Destino de cada evento** (FR-007): `chamada.capturada` → `ValidadorPcm`; `resposta.capturada` e `paginacao.concluida` → `ValidadorMqd`.

## Envio (projeto `Captura`, pasta `Envio`)

| Tipo | Campos | Regras |
|---|---|---|
| `Destino` | `ValidadorMqd`, `ValidadorPcm` | Enumeração fechada |
| `EventoNoBuffer` | `evento` (JSON pronto), `destino`, `eventType`, `eventId`, `correlationId?`, `sequencia`, `gravadoEm`, `prazoAte`, `tentativas`, `proximaTentativaEm` | `prazoAte = gravadoEm + Prazo` (15 min). `sequencia` cresce por `correlationId` |
| `Lote` | `destino`, `eventType`, `itens[]`, `bytes` | Um só `eventType`. Até `MaxEventos` (5.000) e `MaxBytes` (5 MB), salvo um evento que sozinho passa de `MaxBytes` e vai sozinho. Fecha com `MaxEspera` (1 s) desde o primeiro item |
| `ClassificacaoDaResposta` | `AceitoInteiro`, `AceiteParcial(recusados)`, `LoteInvalido`, `Credencial`, `Dividir`, `Repetir(retryAfter?, erroLogado)` | Tabela do [R9](research.md#r9-leitura-da-resposta-do-ingestor). Resposta não esperada e `rejected` com posição inválida são `Repetir` com o erro logado |
| `MotivoDeDescarte` | `fila_cheia`, `buffer_cheio`, `recusado_ingestor`, `lote_invalido`, `evento_grande_demais`, `envio_falhou` | O mesmo texto vai na métrica, no log e em `descartes` |
| `EstadoDoDestino` | `Ativo`, `Esperando(ate)`, `Pausado401(proximoTeste)` | Ver o diagrama abaixo |
| `OpcoesDoEnvio` | a seção `Coletor:Envio` do [R13](research.md#r13-prontidão-da-configuração) | `Prazo` > `Teto` > `Base` > 0. `MaxBytes` > `TetoDoCorpo`. `Credencial` é opcional e não aparece em `ToString()` |

### Estados de um evento no buffer

```mermaid
stateDiagram-v2
  [*] --> Pendente: gravado (TryWrite ou GravarAsync)
  [*] --> Descartado: fila cheia (fila_cheia) ou buffer acima do teto (buffer_cheio)
  Pendente --> Reservado: entra num lote (o anterior do mesmo correlationId já terminou)
  Reservado --> Aceito: 202 ou 400 com a posição fora de rejected
  Reservado --> Descartado: posição em rejected (recusado_ingestor), 400 sem rejected (lote_invalido) ou 413 sozinho (evento_grande_demais)
  Reservado --> Pendente: repetir, dividir ou 401, com proximaTentativaEm
  Pendente --> Desistido: prazoAte vencido (envio_falhou)
  Reservado --> Desistido: prazoAte vencido antes da próxima tentativa
  Aceito --> [*]: sai do buffer; na coleta ativa, grava em aceites
  Descartado --> [*]: métrica, alerta e, no durável, descartes
  Desistido --> [*]: métrica, alerta crítico, descartes e, na coleta ativa, desistencias
```

### Estados de um destino

```mermaid
stateDiagram-v2
  [*] --> Ativo
  Ativo --> Esperando: repetir (espera da R8 ou Retry-After)
  Esperando --> Ativo: espera vencida
  Ativo --> Pausado401: 401
  Pausado401 --> Ativo: teste de credencial a cada 5 min dá outro código
  Pausado401 --> Pausado401: 401 de novo
```

Um destino em `Esperando` ou `Pausado401` não segura o outro (FR-008). Em `Pausado401`, `/saude/pronto` mostra o destino como `fora` (FR-025).

## MongoDB (projeto `Infra`)

Complementa a tabela do [modelo de dados](../../docs/04-dados/modelo-de-dados.md#mongodb), atualizada neste commit.

### `buffer_de_envio`

| Campo | Tipo | Observação |
|---|---|---|
| `_id` | texto | `{eventId}:{destino}`. Gravar duas vezes o mesmo evento não duplica |
| `destino` | texto | `ValidadorMqd` ou `ValidadorPcm` |
| `eventType` | texto | Escolhe a rota do `POST` |
| `correlationId` | texto ou ausente | Ordem por paginação ([R6](research.md#r6-ordem-por-paginação)) |
| `sequencia` | inteiro longo | Crescente por `correlationId` |
| `gravadoEm`, `prazoAte` | data | `prazoAte` = `gravadoEm` + 15 min |
| `leaseAte`, `dono` | data, texto | Reserva por instância. Vencido o lease, outra instância pode reservar |
| `tentativas`, `proximaTentativaEm` | inteiro, data | Política de repetição ([R8](research.md#r8-repetição-e-prazo)) |
| `evento` | texto | O JSON do evento, como sai no lote |

**Índices:** `{ destino: 1, proximaTentativaEm: 1, leaseAte: 1 }` para reservar; `{ destino: 1, correlationId: 1, sequencia: 1 }` para a ordem; `{ prazoAte: 1 }` para a desistência. Gravação com `writeConcern: majority`.

### `aceites`

| Campo | Tipo | Observação |
|---|---|---|
| `_id` | texto | `{eventId}:{destino}` |
| `correlationId` | texto | A coleta confere as páginas aceitas pelos dois destinos ([RN16](../../docs/01-requisitos/regras-de-negocio.md#rn16)) |
| `destino`, `aceitoEm` | texto, data | Sem nenhum dado do evento ([RN62](../../docs/01-requisitos/regras-de-negocio.md#rn62)) |

Índice `{ correlationId: 1, destino: 1 }`. TTL de 7 dias em `aceitoEm`. A coleta apaga ao terminar ou ao marcar como não finalizada (spec 005). Só os eventos com `correlationId` geram aceite.

### `descartes` e `desistencias`

| Coleção | Campos | Observação |
|---|---|---|
| `descartes` | `eventId`, `destino`, `motivo`, `motivoDoIngestor?`, `correlationId?`, `em` | Sem o corpo. TTL de 30 dias |
| `desistencias` | `correlationId`, `destino`, `em` | Um documento por `correlationId` × destino. A coleta lê e marca como não finalizada (spec 005). TTL de 7 dias |

## Limites e valores padrão

| Valor | Padrão | Origem |
|---|---|---|
| Lote | 5.000 eventos, 5 MB ou 1 s | [UC09](../../docs/01-requisitos/casos-de-uso/README.md#uc09) |
| Espera | 1 s a 60 s, com variação | [RN63](../../docs/01-requisitos/regras-de-negocio.md#rn63) |
| Prazo de envio | 15 min | [RN63](../../docs/01-requisitos/regras-de-negocio.md#rn63) |
| Teste de credencial | 5 min | [UC09](../../docs/01-requisitos/casos-de-uso/README.md#uc09) |
| Timeout da requisição ao ingestor | 30 s | [R9](research.md#r9-leitura-da-resposta-do-ingestor) |
| Fila em memória | 10.000 eventos por destino | [R5](research.md#r5-fila-em-memória-e-lote), a calibrar no teste de carga |
| Buffer durável | 100.000 eventos para desacelerar a coleta; 120.000 para descartar como `buffer_cheio` | [RN64](../../docs/01-requisitos/regras-de-negocio.md#rn64), [R7](research.md#r7-buffer-durável-no-mongodb), a calibrar |
| Teto do corpo | 4 MB | [RN74](../../docs/01-requisitos/regras-de-negocio.md#rn74), [R13](research.md#r13-prontidão-da-configuração) |
