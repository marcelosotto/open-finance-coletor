# Modelo de dados: Gateway de medição

**Spec**: [spec.md](spec.md) · **Plano**: [plan.md](plan.md) · **Pesquisa**: [research.md](research.md)

Os campos dos eventos são os do [contrato de envio 0.5.0](../../docs/01-requisitos/contrato-de-envio.md) e não se repetem aqui. Este arquivo cobre o que o gateway guarda em memória entre o caminho da chamada e o envio.

## Registro de captura (`Captura/Gateway`)

Montado no caminho da chamada. Nunca leva cabeçalho de credencial (RN73).

| Campo | Tipo | Origem |
|---|---|---|
| `captureId` | UUID v4 | Gerado na chegada; dá o `eventId` dos eventos ([R2 da spec 002](../002-contrato-e-envio/research.md#r2-eventid-em-uuid-v5)) |
| `consentId` | texto | Da URL ([R5](research.md#r5-lendo-a-url-do-gateway)) |
| `metodo`, `rota`, `query` | texto | Da URL. A `rota` começa por `/open-banking/`, ou é `/token` ou `/register` |
| `endpointUriPrefix` | texto | Do consentimento resolvido: o endereço do banco chamado, `https://{host}/{prefixo antes de /open-banking}`, como a PCM oficial define. Em `/token` e `/register`, a URL inteira do banco. Nunca o endereço do proxy |
| `fapiEnviado`, `fapiRecebido` | texto | O `x-fapi-interaction-id` da requisição e o da resposta |
| `timestamp`, `primeiroByte`, `ultimoByte` | instante | Antes do primeiro byte enviado ao proxy, no primeiro e no último byte recebidos dele |
| `desfecho` | `response`, `timeout`, `connection-failure` | Do repasse ([RN06a](../../docs/01-requisitos/regras-de-negocio.md#rn06a)) |
| `status` | inteiro ou vazio | Do proxy; 408 no timeout |
| `bytesDaResposta` | inteiro | Contados no laço de cópia |
| `corpo` | bytes ou vazio | Só quando pode ir ao MQD, até o teto; ou até 64 KB num 4XX ou 5XX, para o `errorCodes` |
| `corpoAcimaDoTeto` | booleano | Passou do teto: o evento sai com `corpo_grande_demais` |
| `codificacaoDoCorpo` | texto ou vazio | `Content-Encoding` da resposta, para descomprimir a cópia do MQD |

## Consentimento resolvido (`Captura/Consentimentos`)

| Campo | Tipo | Regra |
|---|---|---|
| `consentId` | texto | Chave |
| `serverOrgId` | UUID | O banco do consentimento |
| `endpointUriPrefix` | texto, até 200 | O endereço do banco chamado, como no reporte oficial da PCM. Na spec 004, vem do Diretório; aqui, do arquivo de teste |
| `documentHash` | 64 hex | Calculado na carga; o documento em claro é descartado |
| `hmacKeyVersion` | texto | A versão usada no cálculo |
| `contas` | `accountId` → `accountHash` | Calculadas na carga, pela normalização da RN76 |

Consentimento desconhecido devolve vazio, e o registro vai para o descarte `contexto_incompleto` ([RN03a](../../docs/01-requisitos/regras-de-negocio.md#rn03a)).

## Versões da chave (`Pseudonimo`)

| Campo | Tipo | Regra |
|---|---|---|
| `versao` | texto | Única |
| `estado` | `ativa` ou `so-busca` | Exatamente uma `ativa` ([RN77](../../docs/01-requisitos/regras-de-negocio.md#rn77)) |
| `chave` | bytes | Só o `Pseudonimo` vê. Nunca vai para log nem para `ToString()` |

## Filtro do MQD (`Coletor:FiltroMqd`)

| Campo | Padrão | Regra |
|---|---|---|
| `Metodos` | `["GET"]` | Métodos aceitos |
| `StatusDe`, `StatusAte` | 200, 299 | Faixa aceita |
| `ExigirCorpo` | `true` | Corpo não vazio |
| `ExigirEndpointConhecido` | `true` | Endpoint do catálogo |
| `Versao` | texto | Mostrada na saúde |

## Cache de contas

`accountId` → `accountHash`, com TTL de 24 h e teto de 100.000 entradas. Alimentado pelas respostas 2XX de `GET /accounts/v2/accounts` e `GET /accounts/v2/accounts/{accountId}` ([R8](research.md#r8-aprender-a-conta-pelas-respostas)).

## Do registro ao evento

```mermaid
flowchart LR
  r["Registro de captura"] --> c{"Consentimento?"}
  c -->|"desconhecido"| d["Descarte: contexto_incompleto"]
  c -->|"resolvido"| e["Endpoint pelo catálogo"]
  e --> p["accountHash (cache ou consentimento)"]
  p --> cc["chamada.capturada → PCM"]
  p --> f{"Filtro do MQD?"}
  f -->|"passa"| rc["resposta.capturada → MQD"]
  f -->|"não passa"| n["Só chamada.capturada"]
```

## Motivos de descarte novos

| Motivo | Quando |
|---|---|
| `contexto_incompleto` | Consentimento desconhecido |

Os outros motivos são os da spec 002. O motivo novo entra no enum `MotivoDeDescarte` e na tabela de métricas do [guia de operação](../../docs/08-operacao/README.md).
