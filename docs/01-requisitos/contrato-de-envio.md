# Contrato de envio

> **Rascunho, versão 0.5.0.** Este documento substitui o contrato de saída 0.1.0. A versão 0.1.0 previa uma API de ingestão única. A versão 0.2.0 prevê um ingestor por módulo ([ADR-001](../05-adr/ADR-001-um-ingestor-por-modulo.md)). A versão 0.3.0 segue a definição de `processTimespan` da release 2026D e troca `firstByteAt` e `lastByteAt` por `timeToFirstByte`. A versão 0.4.0 usa os mesmos nomes e valores do contrato de entrada do Validador PCM ([D17](#divergencias)). A versão 0.5.0 acrescenta o campo opcional `accountHash` ([D18](#divergencias)).
> O tratamento do corpo e a retenção ainda dependem do jurídico ([Q03](../07-gerenciamento/perguntas.md#q03), [Q09](../07-gerenciamento/perguntas.md#q09)). A infraestrutura atrás dos ingestores foi decidida em 23/11/2026: Kafka da plataforma com releitura de 30 dias ([Q07](../07-gerenciamento/perguntas.md#q07)).

Relacionados: [regras de negócio](regras-de-negocio.md) · [referências](../00-visao-geral/referencias.md) · [modelo de dados](../04-dados/modelo-de-dados.md) · [confronto com a POC](confronto-com-a-poc.md)

**Quem produz:** o **Coletor**, como gateway de medição na frente do proxy do fornecedor de Open Finance ([ADR-010](../05-adr/ADR-010-gateway-de-medicao.md)). Ele mede em dois lugares:
- nas chamadas que os sistemas da instituição fazem a outras participantes, passando pelo gateway (`CLIENT`, origem `trafego`);
- na coleta ativa do próprio Coletor, que passa pelo mesmo caminho (`CLIENT`, origem `coleta`).

As chamadas que outras participantes fazem às APIs da instituição (`SERVER`) ficam fora da primeira versão ([Q19](../07-gerenciamento/perguntas.md#q19)). Neste documento, "a biblioteca" é o pipeline de medição e envio do Coletor (projetos `Captura` e `Contrato`), que roda dentro do gateway.

**Quem recebe:** o **ingestor do Validador MQD** e o **ingestor do Validador PCM**. Cada módulo tem o seu ingestor, a sua fila, o seu validador e o seu armazenamento. Um campo só existe para o destino se estiver neste documento ([PR05](../00-visao-geral/premissas.md#pr05)).

**Nomes dos campos.** Os campos que existem no reporte oficial da PCM ([F14](../00-visao-geral/referencias.md#f14)) usam o nome e o sentido oficiais: `fapiInteractionId`, `endpoint`, `statusCode`, `httpMethod`, `timestamp`, `processTimespan`, `clientOrgId`, `serverOrgId`, `clientSSId`, `endpointUriPrefix`, `role`, `correlationId` e `additionalInfo` ([PR01](../00-visao-geral/premissas.md#pr01)). Os demais campos ficam em inglês e em camelCase. Os três módulos usam esses mesmos nomes.

## Destinos
| Destino | O que recebe | Eventos | Filtro na biblioteca |
|---|---|---|---|
| **Ingestor do Validador PCM** | Uma medição por chamada, nos dois papéis, com qualquer desfecho: 2XX, 4XX, 5XX e timeout. Inclui Token, DCR, Consentimentos e Recursos. Leva **só metadados**: o Validador PCM nunca recebe o corpo. | `chamada.capturada` | Nenhum. Toda chamada vai ([RN08](regras-de-negocio.md#rn08)). |
| **Ingestor do Validador MQD** | Os metadados mais o corpo de cada resposta `GET` 2XX com corpo, de endpoint conhecido, nos dois papéis. Recebe também o resumo de cada paginação da coleta ativa. O MQD oficial é obrigatório como transmissora e opcional como receptora, e valida só respostas de `GET` ([F17](../00-visao-geral/referencias.md#f17)). | `resposta.capturada`, `paginacao.concluida` | Configurável. Padrão: `GET`, status 2XX, corpo não vazio e endpoint do catálogo ([RN74](regras-de-negocio.md#rn74)). O filtro reduz o dado pessoal enviado, como pede a LGPD. |

O Coletor não encaminha nada ao MQD oficial nem à PCM oficial:
- o envio ao MQD oficial continua no sistema atual;
- quem reporta à PCM oficial é o fornecedor de Open Finance.

Os Validadores só validam e avisam.

## Envio
### Alternativas avaliadas
| # | Alternativa | A favor | Contra |
|---|---|---|---|
| A | Publicar direto num broker compartilhado | Releitura nativa | Expõe o broker, a topologia e as credenciais a cada sistema que usa a biblioteca |
| B | **Um ingestor por módulo; a biblioteca envia a cada um** | Cada Validador é dono da própria entrada, da capacidade e da retenção. O Validador PCM nunca recebe o corpo. Nenhum serviço compartilhado fica sem dono. | A biblioteca conhece dois destinos, e o metadado de uma resposta `GET` 2XX é enviado duas vezes |
| C | API de ingestão única, que distribui (contrato 0.1.0) | Um envio só | Um serviço a mais, sem dono claro. O corpo passa por um lugar que o Validador PCM não precisa. |
| D | Tabela analítica compartilhada (como na POC) | Simples | Acopla ao esquema físico, sem evento e sem backpressure |

**Decisão: B** ([ADR-001](../05-adr/ADR-001-um-ingestor-por-modulo.md)).

### Como a biblioteca chama cada ingestor
- `POST {urlDoIngestor}/ingestao/v1/{eventType}`, com um array JSON comprimido com gzip, de até **5.000 eventos ou 5 MB**. O limite de 5.000 é o mesmo do lote oficial da PCM. A URL e a credencial de cada ingestor vêm da configuração da biblioteca.
- **Transporte:** HTTP com JSON gzip, em lotes. gRPC entra só se o teste de carga mostrar que é preciso ([Q04](../07-gerenciamento/perguntas.md#q04)).
- **Autenticação:** token de serviço ou mTLS interno, como o ingestor exigir.
- **Respostas esperadas:**
  - **202:** o lote está gravado no log do ingestor. O corpo da resposta lista, por posição, os eventos recusados e o motivo de cada um (aceite parcial), no formato `{"rejected": [{"index": 0, "reason": "..."}]}`, com a posição a partir de 0. Sem `rejected`, o lote foi aceito inteiro.
  - **400:** o lote inteiro é inválido. A biblioteca descarta o lote com o motivo `lote_invalido`, gera alerta e não repete o envio. Se o corpo do 400 trouxer a lista dos recusados por posição, a biblioteca trata como aceite parcial: descarta só os recusados, e os outros contam como aceitos ([D19](#divergencias)).
  - **401:** a credencial está ausente ou é inválida. A biblioteca não repete o lote: os eventos ficam no buffer, o envio para aquele destino pausa, e sai um alerta crítico. A credencial é testada de novo a cada 5 minutos (configurável).
  - **413:** o lote passou do limite. A biblioteca divide o lote ao meio e reenvia. Um evento que sozinho ainda recebe 413 é descartado com o motivo `evento_grande_demais`.
  - **429** ou **503**, com `Retry-After`: o ingestor está sobrecarregado ou o log está fora do ar.
- **Fechamento do lote:** 5.000 eventos, 5 MB ou 1 s, o que vier primeiro. Os três valores são configuráveis ([UC09](casos-de-uso/README.md#uc09)).
- **Destinos independentes:** a biblioteca tem uma fila por destino. Um ingestor lento ou fora do ar não segura o outro.
- **Retry:** em 429, 503, 5xx, falha de rede ou resposta não esperada, a biblioteca loga o erro e reenvia o lote com espera exponencial a partir de 1 s, teto de 60 s e variação aleatória, por no máximo 15 minutos (configurável). Passado o prazo, desiste: os eventos são descartados com o motivo `envio_falhou`, com alerta crítico ([RN63](regras-de-negocio.md#rn63)). Com `Retry-After`, espera pelo menos o tempo pedido. Um evento recusado por validação é descartado, com alerta, e não é reenviado.
- **Backpressure:** ver [RN64](regras-de-negocio.md#rn64). A chamada observada nunca espera o envio ([PR04](../00-visao-geral/premissas.md#pr04)).
- **Corpo grande:** uma página de 1.000 transações tem perto de 480 KB e cabe num lote. Um corpo maior que o lote vai sozinho. Acima de um teto absoluto configurável, o corpo não é enviado, e o evento sai com `bodySkipReason` ([RN74](regras-de-negocio.md#rn74)). A biblioteca sempre envia `body` e nunca `bodyRef`. Se o corpo passar do limite de mensagem do log, o claim check (`bodyRef`) é feito dentro do ingestor, e não na biblioteca.

### Onde o evento espera o envio
| Onde a biblioteca roda | Buffer | Garantia |
|---|---|---|
| Gateway de medição (tráfego dos sistemas) | Em memória, com limite, uma fila por destino | Se a fila encher, o evento é descartado e contado, e a chamada segue. Se uma instância cair, o que estava no buffer dela se perde, e essa perda não tem contagem exata ([R14](../07-gerenciamento/riscos.md)). |
| Coleta ativa | Durável, no MongoDB do Coletor | Uma queda não perde o evento. A data coberta só avança quando o evento é aceito pelos dois ingestores ([RN16](regras-de-negocio.md#rn16)). |

Ver [ADR-005](../05-adr/ADR-005-buffer-de-envio.md).

## <a id="contexto-da-captura"></a>Contexto da captura
A chamada chega ao gateway como `{endereço do gateway}/{consentId}/{rota do Open Finance}`, com o token em `Authorization`. Ela não diz sozinha quem é o banco nem de quem é o dado, e o Coletor tira os dois do consentimento ([RN03a](regras-de-negocio.md#rn03a)):

| Valor | De onde vem |
|---|---|
| `clientOrgId`, `clientSSId` | Configuração do Coletor: são da própria instituição |
| `consentId` | Da URL |
| `endpoint`, `apiVersion`, `path` | Da rota na URL, pelo catálogo ([RN04](regras-de-negocio.md#rn04)) |
| `serverOrgId`, `endpointUriPrefix`, `documentHash` | Do registro de consentimentos do Coletor, pelo `consentId` ([UC03](casos-de-uso/README.md#uc03)). O `endpointUriPrefix` é o endereço do banco chamado, como no reporte oficial, e nunca o do proxy |
| `accountHash` | Do recurso do consentimento ou das respostas de contas que passam pelo gateway |
| `resourceId` | Da rota, quando ela traz o identificador do recurso |

Sem o banco (consentimento desconhecido), o registro não vira evento: vai para o descarte com o motivo `contexto_incompleto`, contado e alertado. O token é repassado ao proxy e nunca é guardado nem logado.

## Envelope comum
| Campo | Tipo | Obrigatório | Descrição |
|---|---|---|---|
| `eventId` | UUID v5 | Sim | Determinístico: o mesmo fato gera sempre o mesmo valor ([RN61](regras-de-negocio.md#rn61)). Ver [chave de idempotência](#chave-de-idempotência) |
| `eventType` | `chamada.capturada` \| `resposta.capturada` \| `paginacao.concluida` | Sim | |
| `schemaVersion` | SemVer | Sim | Versão deste contrato |
| `source` | `trafego` \| `coleta` \| `carga` | Sim | Tráfego de outro sistema, coleta ativa ou teste de carga |
| `environment` | texto | Sim | Marca do ambiente ([RN09](regras-de-negocio.md#rn09)) |
| `producer` | texto | Sim | Quem produziu o evento (o Coletor), a versão e a instância |
| `producedAt` | data-hora UTC com ms | Sim | Quando a biblioteca gerou o evento |

## <a id="chamada-capturada"></a>`chamada.capturada` (Validador PCM)
Um registro por chamada Open Finance. O papel vem em `role`, como no reporte oficial.

| Campo | Tipo | Obrigatório | Descrição | Campo oficial da PCM |
|---|---|---|---|---|
| `role` | `CLIENT` \| `SERVER` | Sim | `CLIENT`: a instituição pediu os dados (receptora). `SERVER`: a instituição respondeu (transmissora) | `role` |
| `fapiInteractionId` | UUID | Sim | No `CLIENT`, o valor enviado em `x-fapi-interaction-id`. No `SERVER`, o valor usado na resposta: o recebido ou, se não veio, o que a instituição gerou | `fapiInteractionId` |
| `receivedFapiInteractionId` | UUID ou vazio | Sim | No `CLIENT`, o valor que voltou na resposta, vazio se não houve resposta. No `SERVER`, o valor que veio na requisição, vazio se a instituição gerou o valor | — |
| `correlationId` | texto (até 100) | Não | Liga as páginas de uma consulta da coleta ativa ([RN05a](regras-de-negocio.md#rn05a)) | `correlationId` |
| `attempt` | inteiro ≥ 1 | Sim | 1 na primeira chamada; 2 ou mais nas repetições. Na coleta ativa, o Coletor numera as repetições. No tráfego dos produtos, a biblioteca não vê as repetições do sistema e envia sempre 1 | — |
| `clientOrgId` | UUID | Sim | Organização que fez a chamada | `clientOrgId` |
| `clientSSId` | UUID | Sim no `CLIENT`; no `SERVER`, quando conhecido | Software statement de quem chamou | `clientSSId` |
| `serverOrgId` | UUID | Sim | Organização chamada | `serverOrgId` |
| `endpoint` | texto | Sim, vazio se desconhecido | Template da lista de endpoints aceitos pela PCM ([RN93](regras-de-negocio.md#rn93)) | `endpoint` |
| `unknownEndpoint` | booleano | Sim | URL fora do catálogo ([RN04](regras-de-negocio.md#rn04)) | — |
| `path` | texto | Sim | Caminho chamado, **sem** query string, para o Validador PCM conferir o template ou resolver o de um endpoint fora do catálogo. Os identificadores do caminho são técnicos ([RN75](regras-de-negocio.md#rn75)) | — |
| `apiVersion`, `family`, `frequencyClass` | texto | Sim, vazios se desconhecido | Vêm do catálogo | — |
| `httpMethod` | `GET` \| `POST` \| `PUT` \| `DELETE` \| `PATCH` | Sim | | `httpMethod` |
| `endpointUriPrefix` | texto (até 200) | Sim no `CLIENT` | `https://{host}/{prefixo antes de /open-banking}`. Em `/token` e `/register`, a URL inteira | `endpointUriPrefix` |
| `statusCode` | inteiro de 200 a 599 ou vazio | Sim | Status HTTP. Timeout é **408** ([RN06a](regras-de-negocio.md#rn06a)). Nunca `0`: sem nenhum status, fica vazio e `outcome` diz por quê | `statusCode` |
| `outcome` | `response` \| `timeout` \| `connection-failure` \| `cancelled-before-send` | Sim | Como a chamada terminou. `cancelled-before-send`: a chamada não saiu da instituição. Uma chamada cancelada depois de enviada sai como `connection-failure`, ou como `timeout` se passou de 15 s ([RN06a](regras-de-negocio.md#rn06a)) | — |
| `statusOrigin` | `counterparty` \| `intermediary` | Sim | Se o status veio da contraparte ou de um intermediário no caminho (proxy, gateway, WAF) | — |
| `timestamp` | data-hora UTC com ms | Sim | `CLIENT`: logo antes do primeiro byte enviado. `SERVER`: chegada da chamada ([RN06](regras-de-negocio.md#rn06)) | `timestamp` |
| `processTimespan` | inteiro (ms), maior que zero | Sim | Pela definição oficial vigente na data da chamada ([F19](../00-visao-geral/referencias.md#f19)). Desde a release 2026D: no `CLIENT`, do `timestamp` até o **último byte** da resposta recebido, antes de qualquer processamento; no `SERVER`, da chegada até o último byte da resposta enviado. Em timeout, o tempo esperado ([RN06](regras-de-negocio.md#rn06)) | `processTimespan` |
| `timeToFirstByte` | inteiro (ms) ou vazio | Sim | Campo próprio, igual ao do Validador PCM: do `timestamp` até o primeiro byte da resposta, recebido no `CLIENT` e enviado no `SERVER`. Guarda a medida da definição anterior (2026B). Vazio quando não houve resposta | — |
| `responseBytes` | inteiro | Sim | Tamanho do corpo da resposta | — |
| `additionalInfo` | objeto | Sim (`{}` se vazio) | Atributos oficiais conhecidos na captura, sempre com o nome oficial: `consentId`, `personType`, `grantType`, `clientIp`, `dropReason`, `errorCodes` e outros da spec. `errorCodes` é o `errors[0].code` do corpo de um 4XX ou 5XX: a biblioteca lê o código e não envia o corpo | `additionalInfo` |
| `documentHash` | 64 hex ou vazio | Não | Pseudônimo do cliente: HMAC-SHA256 do documento, com a chave única da plataforma ([RN71](regras-de-negocio.md#rn71)) | — |
| `accountHash` | 64 hex ou vazio | Não | Pseudônimo da conta, só da família Contas: HMAC-SHA256 da conta normalizada, com a mesma chave do `documentHash`. Vazio quando a biblioteca não conhece a conta. Ver [pseudônimo da conta](#pseudonimo-da-conta) ([RN76](regras-de-negocio.md#rn76)) | — |
| `hmacKeyVersion` | texto | Sim se houver `documentHash` ou `accountHash` | Versão da chave usada nos dois ([RN72](regras-de-negocio.md#rn72)) | — |

**Nunca vão no evento:** o corpo, a query string, a URL com host e query string, o documento em claro e qualquer credencial ([RN73](regras-de-negocio.md#rn73)).

## <a id="resposta-capturada"></a>`resposta.capturada` (Validador MQD)
Um evento por resposta que passa no filtro do MQD, nos dois papéis, com o corpo ([RN60](regras-de-negocio.md#rn60), [RN74](regras-de-negocio.md#rn74)).

| Campo | Tipo | Obrigatório | Descrição |
|---|---|---|---|
| `role`, `fapiInteractionId`, `receivedFapiInteractionId`, `correlationId`, `clientOrgId`, `serverOrgId`, `endpoint`, `apiVersion`, `family`, `frequencyClass`, `httpMethod`, `statusCode`, `timestamp`, `documentHash`, `accountHash`, `hmacKeyVersion` | como em `chamada.capturada` | Sim (os pseudônimos, quando houver) | Ligam a resposta à medição da mesma chamada |
| `query` | texto | Sim (vazio se não houver) | Query string da requisição, para as regras de janela de datas |
| `consentId`, `resourceId` | texto | Não | Identificadores técnicos ([RN75](regras-de-negocio.md#rn75)) |
| `page` | inteiro ≥ 1 | Sim | Posição na paginação. Fora da coleta ativa, é 1 |
| `body` | JSON | Sim, salvo com `bodySkipReason` | O corpo inteiro, sem truncar e sem amostrar. Ele chega bruto ao ingestor. O tratamento no log do ingestor está no fim do documento, em [Retenção](#retenção) |
| `bodyBytes` | inteiro | Sim | Tamanho do corpo |
| `bodySkipReason` | `corpo_grande_demais` ou vazio | Não | Acima do teto absoluto, o corpo não é enviado ([RN74](regras-de-negocio.md#rn74)) |

## <a id="paginacao-concluida"></a>`paginacao.concluida` (Validador MQD)
Um evento por consulta paginada da coleta ativa que chegou ao fim, sem `links.next` ([RN46](regras-de-negocio.md#rn46)).
- Paginação encerrada antes do fim não gera o evento.
- O evento sai depois da `resposta.capturada` da última página ([RN65](regras-de-negocio.md#rn65)).

| Campo | Tipo | Obrigatório | Descrição |
|---|---|---|---|
| `correlationId` | texto | Sim | O mesmo das páginas |
| `role` | `CLIENT` | Sim | Só a coleta ativa pagina por conta própria |
| `serverOrgId`, `endpoint`, `apiVersion`, `family` | como acima | Sim | |
| `firstFapiInteractionId` | UUID | Sim | `fapiInteractionId` da primeira página, onde o Validador MQD grava os erros entre páginas |
| `pages[]` | lista | Sim | Para cada página: `page`, `fapiInteractionId`, `records`, `totalRecordsDeclared` e `totalPagesDeclared` (vazios quando o contrato do endpoint não os declara) e `recordIds[]` (`transactionId`, `billId` ou `paymentId`) |

## <a id="pseudonimo-da-conta"></a>Pseudônimo da conta (`accountHash`)
Serve para a busca do cliente pela conta no back-office. É opcional: sem ele, o evento continua válido.

**Normalização** ([RN76](regras-de-negocio.md#rn76)), sobre os campos da conta na API de Contas oficial ([F12](../00-visao-geral/referencias.md#f12)):
- `compeCode`: 3 dígitos, com zero à esquerda;
- `branchCode`: 4 dígitos, com zero à esquerda. Vazio só na conta pré-paga, em que a spec dispensa o campo;
- `number`: só os dígitos, sem zeros à esquerda;
- `checkDigit`: 1 caractere, em maiúscula, sem espaço.

O texto que entra no HMAC é `conta|{compeCode}|{branchCode}|{number}|{checkDigit}`. O prefixo `conta|` impede que uma conta e um documento deem o mesmo valor. A chave e a `hmacKeyVersion` são as mesmas do `documentHash`.

**Exemplo:** `compeCode` `001`, `branchCode` `6272`, `number` `0094088392`, `checkDigit` `4` viram `conta|001|6272|94088392|4`.

**Como o Coletor conhece a conta:**
- **Pelo consentimento:** o recurso da família Contas no registro de consentimentos já traz o `accountHash`.
- **No tráfego dos produtos:** o gateway lê as respostas 2XX de `GET /accounts/v2/accounts` e `GET /accounts/v2/accounts/{accountId}`, que já passam por ele, e guarda em memória o par `accountId` → `accountHash`, com TTL de 24 h e teto de entradas. As chamadas seguintes com aquele `accountId` no caminho levam o `accountHash`. Sem o par (processo novo ou conta nunca listada), o campo fica vazio.
- **`CLIENT`, na coleta ativa:** o worker guarda o `accountHash` no recurso do consentimento. Sem ele, o worker faz uma única chamada `GET /accounts/v2/accounts/{accountId}` ao criar o fluxo, dentro da cota da coleta ([RN34](regras-de-negocio.md#rn34)).

Cartão, investimentos e operações de crédito não têm `accountHash`: a spec não traz esses campos para eles.

## <a id="chave-de-idempotência"></a>Chave de idempotência
- A biblioteca dá a cada chamada um `captureId` (UUID v4). O mesmo valor vai em todo reenvio.
- `eventId` = UUID v5 de `eventType` + `captureId`. Para `paginacao.concluida`, UUID v5 de `eventType` + `correlationId`.
- O namespace do UUID v5 é `0338b241-8e4e-4b16-9f35-0eed76751e51`. O nome é o texto UTF-8 `{eventType}:{captureId}`, com o `captureId` em minúsculas e com hífens, ou `paginacao.concluida:{correlationId}`.
- O mesmo fato tem o mesmo `eventId` em qualquer reenvio. Os dois ingestores deduplicam por ele.
- Uma resposta `GET` 2XX gera um evento para cada ingestor. Os dois eventos têm `eventId` diferentes, porque o `eventType` é diferente, e o mesmo `fapiInteractionId`, que liga os dois.

## Garantias
- **Pelo menos uma vez** a partir do buffer, dentro do prazo de envio de 15 minutos. Depois do prazo, o evento é descartado e contado ([RN63](regras-de-negocio.md#rn63)). O destino deduplica pelo `eventId`.
- **Durabilidade** só na coleta ativa. Nos sistemas da instituição, o buffer fica em memória para não pesar na chamada ([PR04](../00-visao-geral/premissas.md#pr04)).
- **Sem ordem global.** A ordem só vale dentro de uma paginação ([RN65](regras-de-negocio.md#rn65)). O Validador PCM ordena pelo `timestamp`.
- **Atraso:** 99% dos eventos chegam ao ingestor em até 60 s ([RNF03](requisitos.md#rnf03)). O Validador PCM compara a medição com o que o fornecedor de Open Finance reporta, e o prazo do reporte oficial é 08:00 de D+1. Um evento que chega depois disso perde valor ([RN64a](regras-de-negocio.md#rn64a)).
- **Perda contada:** todo descarte vira métrica e alerta ([RN66](regras-de-negocio.md#rn66)).
- **Reenvio:** o produtor não reenvia sob demanda. Depois do aceite, o evento sai do buffer. Reprocessar é reler o log do ingestor dentro da retenção dele.

## Retenção
> **Proposta aprovada, pendente do jurídico** ([Q03](../07-gerenciamento/perguntas.md#q03), [Q09](../07-gerenciamento/perguntas.md#q09)).

- **No produtor:** nenhum evento depois do aceite do ingestor. Na coleta ativa, só o registro do aceite, sem dado do evento, até a coleta terminar ([RN62](regras-de-negocio.md#rn62)).
- **No log de cada ingestor:**
  - 30 dias de metadados;
  - no Validador MQD, o corpo bruto fica 7 dias, com acesso restrito.
- **Nos Validadores:**
  - eventos por 90 dias e resultados por 90 dias;
  - divergências e indicadores por 13 meses;
  - respostas inválidas guardadas com máscara, preservando o formato, por 7 dias.
- **A conferir pelo jurídico:** a regra oficial manda guardar por 5 anos os registros dos mecanismos de acompanhamento e controle ([RN70](regras-de-negocio.md#rn70), [F16](../00-visao-geral/referencias.md#f16)). Os prazos acima precisam ser conciliados com essa regra.

## Versionamento
- SemVer em `schemaVersion`. PATCH é correção de texto ou de exemplo, sem mudança no JSON Schema. Campo novo e opcional é MINOR. Remover um campo ou mudar o sentido dele é MAJOR.
- Toda versão nova é combinada com os times dos dois Validadores antes de ser publicada.
- Todo ingestor aceita um evento com campo opcional que ele não conhece e ignora o campo. É isso que permite a mudança MINOR sem combinar a data.
- Uma versão MAJOR convive com a anterior durante a transição, e cada ingestor aceita as duas. A transição é combinada caso a caso, dura no mínimo 30 dias e tem a data de fim escrita aqui ([UC14](casos-de-uso/README.md#uc14)).
- O contrato vira 1.0.0 quando os dois ingestores estiverem em produção. Até lá, campo novo e opcional sobe o MINOR. Uma mudança que quebra também sobe o MINOR em 0.x: ela é combinada com os dois times, mas não tem a transição de 30 dias, porque ainda não há ingestor em produção.
- A biblioteca é versionada junto com o contrato. Um sistema que não atualizou a biblioteca continua a enviar a versão anterior até o fim da transição.
- O JSON Schema de cada evento é publicado no repositório do Coletor, um arquivo por evento e por versão, em `contratos/envio/{versão}/`: `envelope`, os três eventos e `resposta-do-ingestor`. O CI da biblioteca valida todo evento contra ele.

## O que não está neste contrato
- O lote enviado à PCM oficial e a resposta dela: quem envia é o fornecedor de Open Finance.
- O envio ao MQD oficial: ele continua no sistema atual.
- A base de transações da coleta ativa: ela é interna ao Coletor e serve só para análise do time de engenharia de Open Finance ([ADR-004](../05-adr/ADR-004-base-de-transacoes-para-engenharia.md)).

## <a id="divergencias"></a>Divergências com os contratos de entrada
Fontes:
- o `contrato-de-entrada.md` do Validador MQD e o do Validador PCM, lidos em 22/11/2026;
- o ADR-003 do Validador MQD e o ADR-002 do Validador PCM;
- as decisões do usuário de 22/11/2026.

O Validador MQD já aplicou as decisões (commit `354df2b`). Ver [conferência com o Validador MQD](#conferencia-mqd). O Validador PCM ainda precisa acompanhá-las. Os campos de `chamada.capturada` já batem com o contrato de entrada dele: os de tempo (ponto 2 da lista dele) e os nomes e valores (ponto 1, [D17](#divergencias)).

| # | Ponto | Decisão | Situação |
|---|---|---|---|
| D1 | Transporte e dono da ingestão | Um ingestor por módulo. A biblioteca envia a cada um em HTTP com JSON gzip, em lotes. gRPC só se o teste de carga pedir. | ✅ Resolvido ([ADR-001](../05-adr/ADR-001-um-ingestor-por-modulo.md)). Atrás de cada ingestor, o Kafka da plataforma, com tópico, ACL e retenção por módulo ([Q07](../07-gerenciamento/perguntas.md#q07)) |
| D2 | Nome dos eventos | Um registro por chamada, `chamada.capturada`, com `role`, como no reporte oficial. Não há eventos separados por papel. | ✅ Resolvido |
| D3 | Língua e nomes dos campos | Nomes oficiais da PCM nos três módulos. O que não tem nome oficial fica em inglês. | ✅ Resolvido |
| D4 | Papel | `role` = `CLIENT` \| `SERVER` | ✅ Resolvido |
| D5 | Chave de idempotência | `eventId` UUID nos três módulos | ✅ Resolvido |
| D6 | Instantes | `timestamp`, `processTimespan` já calculado e `timeToFirstByte`, com os mesmos nomes do contrato de entrada do Validador PCM. `processTimespan` segue a release 2026D: até o último byte nos dois papéis ([F19](../00-visao-geral/referencias.md#f19)). A medida até o primeiro byte vai em `timeToFirstByte` | ✅ Resolvido |
| D7 | Timeout | `statusCode` 408, com `outcome` = `timeout` | ✅ Resolvido |
| D8 | Quem produz a medição `SERVER` | Fora da primeira versão: as chamadas recebidas não passam pelo gateway de medição ([ADR-010](../05-adr/ADR-010-gateway-de-medicao.md)) | ⏳ Pendente ([Q19](../07-gerenciamento/perguntas.md#q19)) |
| D9 | Respostas do ingestor | 202 com recusas por posição; 400, 413, 429 e 503 | ✅ Resolvido |
| D10 | Lote | Até 5.000 eventos ou 5 MB, gzip | ✅ Resolvido |
| D11 | Corpo grande | A biblioteca envia sempre `body`. O claim check com `bodyRef`, se for preciso, fica dentro do ingestor do Validador MQD. Acima do teto absoluto, o evento sai sem corpo e com `bodySkipReason` | ✅ Resolvido |
| D12 | Corpo sem máscara no log | Proposta: o corpo bruto fica 7 dias no log do Validador MQD, com acesso restrito. As respostas inválidas ficam com máscara por 7 dias. | ⏳ **Pendente do jurídico** ([Q03](../07-gerenciamento/perguntas.md#q03)) |
| D13 | Chave do HMAC | Chave única da plataforma, aleatória, guardada no cofre de segredos e versionada. A versão vai em cada registro. Só a biblioteca lê a chave. Dono: o Coletor. No ambiente local, a chave é falsa. | ✅ Resolvido ([ADR-006](../05-adr/ADR-006-pseudonimo-hmac.md)) |
| D14 | Retenção e reenvio | O produtor não guarda nada depois do aceite, e o reenvio é feito pela releitura do log. Prazos propostos: log por 30 dias, eventos e resultados por 90 dias, divergências e indicadores por 13 meses. | ✅ Reenvio resolvido. ⏳ **Prazos pendentes do jurídico** ([Q09](../07-gerenciamento/perguntas.md#q09)) |
| D15 | Encaminhar ao MQD oficial | Ninguém encaminha. O Validador MQD só valida e avisa, e o envio oficial continua no sistema atual. | ✅ Resolvido |
| D16 | MQD só em `GET` | A biblioteca filtra: só vai ao Validador MQD o `GET` 2XX com corpo, por filtro configurável. O Validador PCM recebe todas as chamadas. | ✅ Resolvido |
| D17 | Nomes e valores iguais aos do Validador PCM | Pela decisão de nomes iguais nos três módulos: `errorCodes` (nome oficial, dentro de `additionalInfo`) no lugar de `errorCode`; `documentHash` e `hmacKeyVersion` no lugar de `customerPseudonym` e `pseudonymKeyVersion`; `receivedFapiInteractionId` no lugar de `fapiInteractionIdResponse` e `fapiInteractionIdGenerated`; `outcome` com `response`, `timeout`, `connection-failure` e `cancelled-before-send`; `statusOrigin` com `counterparty` e `intermediary`. Entra `path`, sem query string. `attempt` já existia. No tráfego dos produtos, `attempt` é sempre 1, porque a biblioteca não vê as repetições do sistema | ✅ Resolvido. `errorCodes`, `consentId`, `grantType` e `personType` vão dentro de `additionalInfo`, como no reporte oficial, e o contrato de entrada do Validador PCM já os trata assim (commit `e07ee7a`) |
| D18 | Pseudônimo da conta | Pedido C-01 do back-office: `accountHash` opcional em `chamada.capturada` e `resposta.capturada`, com a mesma chave e a mesma `hmacKeyVersion` do `documentHash`. Mudança MINOR (0.5.0): o ingestor que ainda não conhece o campo aceita o evento e o ignora ([versionamento](#versionamento)). O Validador MQD e o Validador PCM precisam decidir se gravam o campo | ✅ Resolvido no Coletor. ⏳ Aviso aos dois Validadores |
| D19 | Código do aceite parcial | O contrato de entrada do Validador PCM usa 400 com a lista dos recusados por posição para o aceite parcial. Este contrato e o do Validador MQD usam 202 com a lista, e 400 para o lote inteiro inválido. A biblioteca lê o corpo de todo 400: com a lista, é aceite parcial; sem a lista, o lote inteiro vai para o descarte. Assim ela funciona com os dois ingestores e não conta como perda o que o ingestor gravou. O pedido para o Validador PCM usar o 202 vai junto com o aviso da 0.5.0 | ✅ Resolvido no Coletor. ⏳ Pedido ao Validador PCM |

### <a id="conferencia-mqd"></a>Conferência com o contrato de entrada do Validador MQD
Fonte: o `contrato-de-entrada.md` do Validador MQD, no commit `354df2b`, lido em 22/11/2026. A lista de diferenças dele foi feita contra o contrato 0.1.0.

| Ponto da lista do Validador MQD | Contrato de envio 0.2.0 | Situação |
|---|---|---|
| Destino: API de ingestão única | Ingestor próprio do Validador MQD, `POST /ingestao/v1/{eventType}` | ✅ Alinhado |
| Quem produz: o Coletor, com o gateway no lado `SERVER` | A biblioteca de captura, com handler no `CLIENT` e middleware no `SERVER` | ✅ Alinhado |
| Filtro: o Coletor envia todo 2XX, e o MQD filtra | A biblioteca envia só `GET` 2XX com corpo, por filtro configurável | ✅ Alinhado |
| Corpo sem máscara no log | Proposta de 7 dias com acesso restrito | ⏳ Pendente do jurídico (D12) |
| Nomes, `role` e `eventId` UUID | Nomes oficiais e UUID v5 | ✅ Alinhado |
| Resposta 401 do ingestor | Incluída na lista de respostas | ✅ Alinhado |
| `body` ou `bodyRef` | A biblioteca envia sempre `body`, e o `bodyRef` nasce dentro do ingestor | ✅ Compatível |
