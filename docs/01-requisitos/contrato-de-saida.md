# Contrato de saída

> **Rascunho, versão 0.1.0.** Não está aprovado. Depende das [perguntas](../07-gerenciamento/perguntas.md) Q03, Q04, Q09 e Q10. O mecanismo de entrega está no [ADR-001](../05-adr/ADR-001-entrega-por-api-de-ingestao.md), com status **Proposto**.

Relacionados: [regras de negócio](regras-de-negocio.md) · [referências](../00-visao-geral/referencias.md) · [modelo de dados](../04-dados/modelo-de-dados.md) · [confronto com a POC](confronto-com-a-poc.md)

O Coletor é o **produtor**, e o MQD e o PCM são os **consumidores**. Este documento é a fonte do contrato entre eles: um campo só existe para o consumidor se estiver aqui ([PR05](../00-visao-geral/premissas.md#pr05)).

**Nomes dos campos.** Quando o campo existe no reporte oficial do PCM ([F14](../00-visao-geral/referencias.md#f14)), o nome e o sentido são os oficiais: `fapiInteractionId`, `endpoint`, `statusCode`, `httpMethod`, `timestamp`, `processTimespan`, `clientOrgId`, `serverOrgId`, `clientSSId`, `endpointUriPrefix`, `role`, `correlationId` e `additionalInfo` ([PR01](../00-visao-geral/premissas.md#pr01)). Os demais campos seguem o mesmo estilo, em inglês e camelCase.

## Consumidores
| Consumidor | O que precisa | Eventos |
|---|---|---|
| **MQD** | O corpo completo de cada resposta 2XX de endpoint conhecido, nos dois papéis, com template, versão, query string, `x-fapi-interaction-id` e o resumo de cada paginação. O MQD oficial é obrigatório como transmissora e opcional como receptora, e valida só `GET` ([F17](../00-visao-geral/referencias.md#f17), [F18](../00-visao-geral/referencias.md#f18)) | `resposta.capturada`, `paginacao.concluida` |
| **PCM** | Uma medição por chamada, nas duas pontas (`CLIENT` e `SERVER`), com os campos do reporte oficial, inclusive 4XX, 5XX e timeout | `chamada.capturada` |

## Entrega
O Coletor **não publica num broker**. Ele envia lotes para uma **API de ingestão única da plataforma**. Atrás dela ficam o log durável com releitura, a distribuição por consumidor, a validação e o ClickHouse ([ADR-001](../05-adr/ADR-001-entrega-por-api-de-ingestao.md)). O MQD e o PCM propõem o mesmo desenho nos ADRs de ingestão deles.

### Alternativas avaliadas
| # | Alternativa | A favor | Contra |
|---|---|---|---|
| A | Publicar direto num broker compartilhado (Kafka ou RabbitMQ) | Desacoplamento, releitura nativa | Expõe broker, topologia e credenciais a cada produtor. Trocar o broker obriga a mudar todos os produtores. |
| B | Push do Coletor para o endpoint de cada consumidor | Cada consumidor controla a própria entrada | O corpo é enviado duas vezes, o Coletor conhece os consumidores, e um consumidor lento segura a coleta. Um terceiro consumidor obriga a mudar o Coletor. |
| C | **API de ingestão única, que distribui para os dois** | Um envio só. Broker escondido. Backpressure, idempotência e autenticação num lugar só. | Um serviço a mais, que precisa de dono ([Q10](../07-gerenciamento/perguntas.md#q10)) |
| D | Tabela analítica compartilhada (como na POC) | Simples | Acopla ao esquema físico, sem evento e sem backpressure |

**Proposta: C.**

### Como o Coletor chama a ingestão
- `POST /ingestao/v1/{eventType}`, com um array JSON comprimido com gzip, de até **5.000 eventos ou 5 MB**. O limite de 5.000 é o mesmo do lote oficial do PCM. O transporte é HTTP/2, e gRPC fica como opção do mesmo contrato.
- Autenticação do Coletor como produtor: mTLS interno ou token de serviço.
- Respostas esperadas:
  - **202:** o lote está gravado no log. O corpo da resposta lista, por posição, os eventos recusados e o motivo de cada um (aceite parcial).
  - **400:** o lote inteiro é inválido.
  - **413:** passou do limite.
  - **429** ou **503**, com `Retry-After`: sobrecarga ou log fora do ar.
- **Retry:** em 429, 503, 5xx ou falha de rede, o Coletor reenvia o lote com backoff e variação ([RN63](regras-de-negocio.md#rn63)). Um evento recusado por validação vai para o descarte, com alerta, e não é reenviado.
- **Backpressure:** ver [RN64](regras-de-negocio.md#rn64). A captura nunca espera a ingestão.
- **Corpo grande:** acima do limite de mensagem da ingestão, o corpo vai para um armazenamento de objetos, e o evento leva `bodyRef` (claim check). Onde fica esse armazenamento depende de [Q10](../07-gerenciamento/perguntas.md#q10).

## Envelope comum
| Campo | Tipo | Obrigatório | Descrição |
|---|---|---|---|
| `eventId` | UUID v5 | Sim | Determinístico: o mesmo fato gera sempre o mesmo valor ([RN61](regras-de-negocio.md#rn61)). Ver [chave de idempotência](#chave-de-idempotência) |
| `eventType` | `chamada.capturada` \| `resposta.capturada` \| `paginacao.concluida` | Sim | |
| `schemaVersion` | SemVer | Sim | Versão deste contrato |
| `source` | `trafego` \| `coleta` \| `carga` | Sim | Captura de tráfego, coleta ativa ou teste de carga |
| `environment` | texto | Sim | Marca do ambiente ([RN09](regras-de-negocio.md#rn09)) |
| `producer` | texto | Sim | Instância e versão do Coletor |
| `producedAt` | data-hora UTC com ms | Sim | Quando o Coletor gerou o evento |

## <a id="chamada-capturada"></a>`chamada.capturada` (PCM)
Uma por chamada Open Finance, em qualquer papel e com qualquer desfecho. Inclui Token, DCR, Consentimentos e Recursos ([RN08](regras-de-negocio.md#rn08)).

| Campo | Tipo | Obrigatório | Descrição | Campo oficial do PCM |
|---|---|---|---|---|
| `role` | `CLIENT` \| `SERVER` | Sim | `CLIENT`: a instituição pediu os dados (receptora). `SERVER`: a instituição devolveu (transmissora) | `role` |
| `fapiInteractionId` | UUID | Sim, exceto sem valor em nenhuma ponta | No `CLIENT`, o valor enviado. No `SERVER`, o recebido ou, sem ele, o que a instituição gerou | `fapiInteractionId` |
| `fapiInteractionIdResponse` | UUID ou vazio | Sim | O valor que voltou na resposta. Vazio sem resposta | — |
| `fapiInteractionIdGenerated` | booleano | Sim | No `SERVER`, se a instituição gerou o valor porque ele não veio | — |
| `correlationId` | texto (até 100) | Não | Liga as páginas de uma consulta da coleta ativa ([RN05a](regras-de-negocio.md#rn05a)) | `correlationId` |
| `attempt` | inteiro ≥ 1 | Sim | 1 na primeira chamada, 2 ou mais nas repetições da coleta ativa. No tráfego capturado, sempre 1 | — |
| `clientOrgId` | UUID | Sim | Organização que disparou a chamada | `clientOrgId` |
| `clientSSId` | UUID | Sim no `CLIENT`; no `SERVER`, quando conhecido | Software statement de quem chamou | `clientSSId` |
| `serverOrgId` | UUID | Sim | Organização chamada | `serverOrgId` |
| `endpoint` | texto | Sim, vazio se desconhecido | Template da lista de endpoints aceitos pelo PCM ([RN93](regras-de-negocio.md#rn93)) | `endpoint` |
| `unknownEndpoint` | booleano | Sim | URL fora do catálogo ([RN04](regras-de-negocio.md#rn04)) | — |
| `apiVersion`, `family`, `frequencyClass` | texto | Sim, vazios se desconhecido | Do catálogo | — |
| `httpMethod` | `GET` \| `POST` \| `PUT` \| `DELETE` \| `PATCH` | Sim | | `httpMethod` |
| `endpointUriPrefix` | texto (até 200) | Sim no `CLIENT` | `https://{host}/{prefixo antes de /open-banking}`; em `/token` e `/register`, a URL inteira | `endpointUriPrefix` |
| `statusCode` | inteiro ou vazio | Sim | Status HTTP. Timeout é **408** ([RN06a](regras-de-negocio.md#rn06a)). Vazio só em erro de rede | `statusCode` |
| `outcome` | `resposta` \| `timeout` \| `rede` \| `cancelada` | Sim | Como a chamada terminou | — |
| `statusOrigin` | `contraparte` \| `intermediario` | Sim | Se o status veio da contraparte ou de um proxy ou gateway da instituição | — |
| `errorCode` | texto ou vazio | Não | `errors[0].code` do corpo de um 4XX ou 5XX | — |
| `timestamp` | data-hora UTC com ms | Sim | `CLIENT`: antes do primeiro byte enviado. `SERVER`: chegada da chamada ([RN06](regras-de-negocio.md#rn06)) | `timestamp` |
| `firstByteAt` | data-hora UTC com ms ou vazio | Sim | `CLIENT`: primeiro byte da resposta recebido | — |
| `lastByteAt` | data-hora UTC com ms ou vazio | Sim | `CLIENT`: último byte recebido. `SERVER`: fim do envio da resposta | — |
| `processTimespan` | inteiro (ms) | Sim | Calculado como o PCM define: `CLIENT` até o primeiro byte; `SERVER` até o fim do envio; timeout = tempo esperado | `processTimespan` |
| `responseBytes` | inteiro | Sim | Tamanho do corpo da resposta | — |
| `additionalInfo` | objeto | Sim (`{}` se vazio) | Atributos oficiais conhecidos na captura: `consentId`, `personType`, `grantType`, `clientIp`, `dropReason` e outros da spec, sempre com o nome oficial | `additionalInfo` |
| `customerPseudonym` | 64 hex ou vazio | Não | HMAC-SHA256 do documento ([RN71](regras-de-negocio.md#rn71)) | — |
| `pseudonymKeyVersion` | texto | Sim se houver pseudônimo | Versão da chave ([RN72](regras-de-negocio.md#rn72)) | — |

**Fora do evento:** corpo, query string, URL real com identificadores, documento em claro e qualquer credencial ([RN73](regras-de-negocio.md#rn73)).

## <a id="resposta-capturada"></a>`resposta.capturada` (MQD)
Uma por resposta 2XX de endpoint conhecido, nos dois papéis, com o corpo ([RN60](regras-de-negocio.md#rn60), [RN74](regras-de-negocio.md#rn74)).

| Campo | Tipo | Obrigatório | Descrição |
|---|---|---|---|
| `role`, `fapiInteractionId`, `fapiInteractionIdResponse`, `correlationId`, `clientOrgId`, `serverOrgId`, `endpoint`, `apiVersion`, `family`, `frequencyClass`, `httpMethod`, `statusCode`, `timestamp` | como em `chamada.capturada` | Sim | Ligam a resposta à medição |
| `query` | texto | Sim (vazio se não houver) | Query string da requisição, para as regras de janela de datas |
| `consentId`, `resourceId` | texto | Não | Identificadores técnicos ([RN75](regras-de-negocio.md#rn75)) |
| `page` | inteiro ≥ 1 | Sim | Posição na paginação; 1 fora da coleta ativa |
| `body` | JSON | Um de `body` ou `bodyRef` | O corpo inteiro, sem truncar e sem amostrar. A máscara depende de [Q03](../07-gerenciamento/perguntas.md#q03) |
| `bodyRef` | URI | Um de `body` ou `bodyRef` | Referência no armazenamento de objetos (claim check) |
| `bodyBytes` | inteiro | Sim | Tamanho do corpo |
| `bodySkipReason` | `corpo_grande_demais` ou vazio | Não | Acima do teto absoluto, o corpo não é enviado ([RN74](regras-de-negocio.md#rn74)) |

## <a id="paginacao-concluida"></a>`paginacao.concluida` (MQD)
Uma por consulta paginada da coleta ativa que chegou ao fim, sem `links.next` ([RN46](regras-de-negocio.md#rn46)). Paginação encerrada antes do fim não gera o evento. Sai depois da `resposta.capturada` da última página ([RN65](regras-de-negocio.md#rn65)).

| Campo | Tipo | Obrigatório | Descrição |
|---|---|---|---|
| `correlationId` | texto | Sim | O mesmo das páginas |
| `role` | `CLIENT` | Sim | Só a coleta ativa pagina por conta própria |
| `serverOrgId`, `endpoint`, `apiVersion`, `family` | como acima | Sim | |
| `firstFapiInteractionId` | UUID | Sim | `fapiInteractionId` da primeira página, onde o MQD grava os erros entre páginas |
| `pages[]` | lista | Sim | Por página: `page`, `fapiInteractionId`, `records`, `totalRecordsDeclared` e `totalPagesDeclared` (vazios quando o contrato do endpoint não os declara) e `recordIds[]` (`transactionId`, `billId` ou `paymentId`) |

## <a id="chave-de-idempotência"></a>Chave de idempotência
- Todo registro de captura recebe um `captureId` (UUID v4) no adaptador. O valor se repete em todo reenvio do adaptador.
- `eventId` = UUID v5 de `eventType` + `captureId`. Para `paginacao.concluida`, UUID v5 de `eventType` + `correlationId`.
- Assim, o mesmo fato tem o mesmo `eventId` em qualquer reenvio, e o formato UUID atende ao PCM.

## Garantias
- **Pelo menos uma vez.** O consumidor deduplica pelo `eventId`.
- **Sem ordem global.** A ordem só vale dentro de uma paginação ([RN65](regras-de-negocio.md#rn65)). O PCM ordena pelo `timestamp`.
- **Atraso:** 99% dos eventos chegam à ingestão em até 60 s ([RNF03](requisitos.md#rnf03)). Evento parado na caixa de saída há mais de 6 dias gera alerta crítico, porque o PCM oficial recusa reporte com mais de 7 dias ([RN64a](regras-de-negocio.md#rn64a)).
- **Perda contada:** todo descarte vira métrica e alerta ([RN66](regras-de-negocio.md#rn66)).
- **Sem reenvio sob demanda:** depois do aceite da ingestão, o evento sai da caixa de saída. Reprocessar é reler o log da ingestão dentro da retenção dela.

## Retenção
- **No Coletor:** o evento fica só até o aceite da ingestão.
- **No log da ingestão:** a definir ([Q09](../07-gerenciamento/perguntas.md#q09)). Os dois consumidores propõem 7 dias, porque o corpo está sem máscara ali.
- **Nos consumidores:** os registros dos mecanismos de acompanhamento e controle ficam por 5 anos à disposição do Banco Central ([RN70](regras-de-negocio.md#rn70), [F16](../00-visao-geral/referencias.md#f16)).

## Versionamento
- SemVer em `schemaVersion`. Campo novo e opcional é MINOR. Remover campo ou mudar o sentido é MAJOR.
- Uma versão MAJOR convive com a anterior durante a transição combinada, e a ingestão aceita as duas ([UC14](casos-de-uso/README.md#uc14)).
- O JSON Schema de cada evento é publicado junto com este documento, e o CI do Coletor valida todo evento contra ele.

## O que não está neste contrato
- O lote de reporte enviado à PCM oficial e a resposta dela (`reporte.lote` e `reporte.resposta` no contrato do PCM): o produtor é o sistema de reporte, não o Coletor.

## <a id="divergencias"></a>Divergências com os contratos de entrada
Fontes: o `contrato-de-entrada.md` do MQD e do PCM, o ADR-003 do MQD e o ADR-002 do PCM, lidos em 22/11/2026. Os itens marcados como "Decidir" ficam para o usuário.

| # | Ponto | Coletor | MQD | PCM | Situação |
|---|---|---|---|---|---|
| D1 | Transporte | API de ingestão única, log com releitura atrás | Igual (ADR-003) | Igual (ADR-002) | ✅ Alinhado. Falta o dono ([Q10](../07-gerenciamento/perguntas.md#q10)) e o broker (Kafka ou RabbitMQ Streams) |
| D2 | Nome dos eventos | `chamada.capturada`, `resposta.capturada`, `paginacao.concluida` | Iguais | `medicao.client` e `medicao.server` | **Decidir.** Proposta: um evento com `role`, como no reporte oficial |
| D3 | Língua e nomes dos campos | Nomes oficiais do PCM; demais em inglês | Em português (`papel`, `versaoContrato`, `contraparteOrgId`, `momento`) | Mistura (`chaveDoEvento`, `inicioEnvio`, `fapiInteractionId`) | **Decidir.** Proposta: nomes oficiais, pela Regra de aderência ([PR01](../00-visao-geral/premissas.md#pr01)) |
| D4 | Papel | `role` = `CLIENT` \| `SERVER` | `papel` = `transmissora` \| `receptora` | `CLIENT` / `SERVER` | **Decidir.** Proposta: o termo oficial |
| D5 | Chave de idempotência | `eventId` UUID v5 | `traceId:pagina:tipo` | `chaveDoEvento` UUID | ⚠️ O UUID v5 atende ao PCM; o MQD precisa aceitar UUID |
| D6 | Instantes | `timestamp`, `firstByteAt`, `lastByteAt` e `processTimespan` já calculado | `momento` | `inicioEnvio`, `fimResposta`, `primeiroByteResposta` | ⚠️ Mesmo conteúdo com outros nomes. Pela spec v3.9.3, `processTimespan` do `CLIENT` vai até o **primeiro byte**, e não até `fimResposta` |
| D7 | Timeout | `statusCode` 408 e `outcome` = `timeout` | — | `statusCode` 0 e `desfecho` | **Decidir.** O 408 é a regra oficial do PCM |
| D8 | Quem produz a medição `SERVER` | O Coletor, pelo exportador do gateway ([ADR-003](../05-adr/ADR-003-captura-por-adaptadores.md)) | — | "Gateway, a definir" | ⚠️ Proposta: o gateway envia ao Coletor, e o Coletor à ingestão |
| D9 | Respostas da ingestão | 202 com recusas por posição; 400, 413, 429, 503 | Aceite parcial | 202; 400 com a lista; 413, 429, 503 | ✅ Compatível |
| D10 | Lote | Até 5.000 eventos ou 5 MB, gzip | — | Igual | ✅ |
| D11 | Corpo grande | `bodyRef` (claim check) | `corpoRef` | Sem corpo | ✅ No conteúdo, ver D3 para o nome |
| D12 | Corpo sem máscara no log | Depende de [Q03](../07-gerenciamento/perguntas.md#q03) | Pergunta se pode ficar 7 dias | — | **Decidir** (Q03) |
| D13 | Chave do HMAC | Do Coletor, versionada, no cofre | Não usa | Exige a mesma chave entre módulos | ⚠️ Chave única da plataforma, com dono a definir |
| D14 | Retenção no produtor | Só até o aceite | — | Pergunta por quanto tempo o Coletor guarda | ⚠️ Proposta: reenvio pela releitura do log, e não pelo Coletor |
| D15 | Encaminhar ao MQD oficial | Fora do Coletor | Pergunta se o Coletor encaminha ao cliente oficial | — | **Decidir.** Proposta: o módulo MQD encaminha, porque o envio ao servidor central é dele |
| D16 | MQD só em `GET` | O Coletor envia todo 2XX conhecido | O MQD oficial valida só `GET` | — | ⚠️ Proposta: o Coletor envia todos, e o MQD filtra |
