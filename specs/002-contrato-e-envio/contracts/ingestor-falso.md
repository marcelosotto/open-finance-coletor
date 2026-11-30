# Contrato: ingestor falso

Ferramenta `tools/OpenFinance.Coletor.IngestorFalso`. Faz o papel do ingestor do Validador MQD ou do Validador PCM nos testes e no ambiente local, seguindo o [contrato de envio](../../../docs/01-requisitos/contrato-de-envio.md#como-a-biblioteca-chama-cada-ingestor). Não é um Validador: não guarda nada em disco e não julga a qualidade.

## Rotas do contrato

| Rota | Comportamento |
|---|---|
| `POST /ingestao/v1/{eventType}` | Lê o array JSON com gzip. Valida cada evento contra o JSON Schema de `contratos/envio/{versão}/` e responde 202. Os que não passam vão em `rejected`, por posição, com o primeiro erro do esquema como `reason`. Um corpo que não é array JSON dá 400 sem `rejected`. Um `eventType` da rota diferente do evento é recusado por posição |

O ingestor do Validador MQD aceita só `resposta.capturada` e `paginacao.concluida`; o do Validador PCM, só `chamada.capturada`. Outro tipo dá 404, o que também testa a resposta não esperada.

## Rotas de controle (só no falso)

| Rota | Uso |
|---|---|
| `POST /_falso/roteiro` | Programa as próximas respostas, em ordem. Cada item: `{"status": 503, "retryAfter": "10", "atrasoMs": 0, "rejected": [...], "vezes": 1}`. Com `"queda": true`, o falso fecha a conexão sem responder. Sem roteiro, ele responde pela validação |
| `GET /_falso/recebidos` | Os eventos aceitos, na ordem de chegada, com `eventId`, `eventType`, `correlationId`, `page` e a hora |
| `GET /_falso/tentativas` | Cada requisição recebida, com a hora e o status devolvido. Serve para contar as tentativas (SC-008) |
| `GET /_falso/contagem` | Os `chamada.capturada` aceitos por `source`, `serverOrgId`, `endpoint` e minuto cheio do `timestamp`, sem pseudônimo. Acrescentado pela spec 010, para a carga medir o TPM da coleta |
| `DELETE /_falso` | Zera o roteiro, os recebidos, as tentativas e a contagem |

## Opções

| Opção | Padrão | Uso |
|---|---|---|
| `--destino mqd\|pcm` | `mqd` | Os tipos aceitos |
| `--versao 0.5.0\|0.4.0` | `0.5.0` | Com `0.4.0`, valida com o esquema sem os campos da 0.5.0 e aceita `schemaVersion` 0.x. É o ingestor que "não conhece o campo novo" (US1, cenário 6) |
| `--porta` | `8080` | No compose: 18190 para o MQD e 18191 para o PCM |
| `--exigir-credencial` | desligado | Responde 401 sem `Authorization`. Prepara o teste do 401 sem depender do roteiro |
| `--guardar-ate N` | sem teto | Guarda só os N primeiros em `/_falso/recebidos`; a contagem continua. Usado no ambiente de carga (spec 010) |

## Uso nos testes

Os testes sobem dois falsos em processo, com Kestrel numa porta livre, e apontam `Coletor:Envio:Destinos` para eles. Ao fim de cada teste, conferem `GET /_falso/recebidos`. Como todo evento que chega é validado contra o esquema, o CI valida todo evento produzido nos testes (FR-002).
