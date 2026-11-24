# Feature Specification: Biblioteca de captura

**Feature Branch**: `003-biblioteca-de-captura`

**Created**: 2026-11-24

**Status**: Draft

**Input**: User description: "Biblioteca de captura: handler CLIENT, middleware SERVER, catálogo embutido, pacote de pseudônimo (documento e conta, versões válidas), filtro do MQD lido da API de operação, contexto da captura e retirada de credenciais. Usar docs/ e os .feature captura-de-trafego e privacidade. Nome curto: biblioteca-de-captura"

**Origem em `docs/`**: [UC01](../../docs/01-requisitos/casos-de-uso/README.md#uc01), [UC02](../../docs/01-requisitos/casos-de-uso/README.md#uc02), [UC13](../../docs/01-requisitos/casos-de-uso/README.md#uc13), [RN01](../../docs/01-requisitos/regras-de-negocio.md#rn01) a [RN09](../../docs/01-requisitos/regras-de-negocio.md#rn09), [RN03a](../../docs/01-requisitos/regras-de-negocio.md#rn03a), [RN06a](../../docs/01-requisitos/regras-de-negocio.md#rn06a), [RN71](../../docs/01-requisitos/regras-de-negocio.md#rn71) a [RN77](../../docs/01-requisitos/regras-de-negocio.md#rn77), [RNF01](../../docs/01-requisitos/requisitos.md#rnf01), [RNF08](../../docs/01-requisitos/requisitos.md#rnf08), [RNF12](../../docs/01-requisitos/requisitos.md#rnf12), [PR04](../../docs/00-visao-geral/premissas.md#pr04), [PR06](../../docs/00-visao-geral/premissas.md#pr06), [ADR-003](../../docs/05-adr/ADR-003-captura-por-biblioteca.md), [ADR-006](../../docs/05-adr/ADR-006-pseudonimo-hmac.md), [ADR-009](../../docs/05-adr/ADR-009-componente-de-pseudonimo.md), [contrato de envio](../../docs/01-requisitos/contrato-de-envio.md) (contexto da captura, pseudônimo da conta). Cenários Gherkin: [captura-de-trafego.feature](../../docs/01-requisitos/gherkin/captura-de-trafego.feature) e [privacidade.feature](../../docs/01-requisitos/gherkin/privacidade.feature). Depende da [spec 002](../002-contrato-e-envio/spec.md) (eventos e envio) e da [spec 001](../001-fundacao-e-catalogo/spec.md) (catálogo).

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Capturar as chamadas que a instituição faz (Priority: P1) 🎯 MVP

Como time do Validador PCM e do Validador MQD, quero que toda chamada que um sistema da instituição faz a outra participante vire um `chamada.capturada` e, quando passar no filtro do MQD, um `resposta.capturada` com o corpo, medidos como a PCM oficial define ([UC01](../../docs/01-requisitos/casos-de-uso/README.md#uc01), [RN01](../../docs/01-requisitos/regras-de-negocio.md#rn01), [RN06](../../docs/01-requisitos/regras-de-negocio.md#rn06)).

**Why this priority**: é a primeira fonte de dados reais do Coletor. Sem ela, os Validadores não têm o que comparar com o reporte do fornecedor.

**Independent Test**: instalar a biblioteca num cliente HTTP de teste, chamar um servidor de teste com respostas conhecidas e conferir os eventos que chegam aos ingestores falsos da spec 002.

**Acceptance Scenarios**:

1. **Given** um sistema com a biblioteca e o `serverOrgId` do Banco Estável no contexto da captura, **When** ele faz 10 chamadas GET com resposta 200 em endpoints do catálogo, **Then** o ingestor do Validador PCM recebe 10 `chamada.capturada` com `role` `CLIENT`, e o do Validador MQD recebe 10 `resposta.capturada` com o corpo.
2. **Given** uma chamada que começou às 10:00:00.000, com o primeiro byte da resposta às 10:00:00.200 e o último às 10:00:00.900, **When** sai o `chamada.capturada`, **Then** `timestamp` é 10:00:00.000, `processTimespan` é 900 e `timeToFirstByte` é 200 ([RN06](../../docs/01-requisitos/regras-de-negocio.md#rn06)).
3. **Given** uma chamada sem resposta em 15 s, uma conexão recusada e uma chamada cancelada antes de sair, **When** saem os eventos, **Then** o `outcome` é `timeout` com status 408 e `processTimespan` igual ao tempo esperado, `connection-failure` sem status, e `cancelled-before-send` sem status, nessa ordem ([RN06a](../../docs/01-requisitos/regras-de-negocio.md#rn06a)).
4. **Given** uma chamada a `/open-banking/accounts/v99/accounts`, **When** o endpoint é identificado, **Then** o evento sai com `endpoint` vazio e `unknownEndpoint` verdadeiro ([RN04](../../docs/01-requisitos/regras-de-negocio.md#rn04)).
5. **Given** uma chamada sem `serverOrgId` no contexto, **When** o host da URL está no mapa da configuração, **Then** o evento traz o `organisationId` do mapa. **When** o host não está no mapa, **Then** nenhum evento sai, e o descarte com o motivo `contexto_incompleto` é contado e alertado ([RN03a](../../docs/01-requisitos/regras-de-negocio.md#rn03a)).
6. **Given** uma chamada a Token, DCR, Consentimentos, Recursos ou dados, **When** ela termina, **Then** sempre existe um `chamada.capturada` ([RN08](../../docs/01-requisitos/regras-de-negocio.md#rn08)).
7. **Given** um `x-fapi-interaction-id` devolvido diferente do enviado e um corpo fora do schema, **When** o Coletor registra a chamada, **Then** os dois valores e o corpo saem como vieram, sem erro atribuído pelo Coletor ([RN07](../../docs/01-requisitos/regras-de-negocio.md#rn07)).

---

### User Story 2 - Nenhum documento nem credencial em claro (Priority: P1)

Como analista de conformidade e privacidade, quero que o documento e a conta do cliente saiam só como pseudônimo HMAC com a versão da chave, e que nenhuma credencial saia do processo, para tratar só o necessário ([PR06](../../docs/00-visao-geral/premissas.md#pr06), [RN71](../../docs/01-requisitos/regras-de-negocio.md#rn71), [RN73](../../docs/01-requisitos/regras-de-negocio.md#rn73), [RN76](../../docs/01-requisitos/regras-de-negocio.md#rn76)).

**Why this priority**: a captura sem privacidade não pode ir para a produção, e o pseudônimo tem de ser igual nas duas pontas, na coleta ativa e no back-office.

**Independent Test**: passar documentos, contas e cabeçalhos de credencial conhecidos por chamadas de teste e procurar os valores em claro em todos os eventos, logs e buffers.

**Acceptance Scenarios**:

1. **Given** o documento "900.123.456-78" ou "90012345678", **When** ele aparece no contexto de uma chamada como receptora ou como transmissora, **Then** o evento traz o HMAC-SHA256 do documento normalizado, igual nos dois formatos, com `hmacKeyVersion`, e nunca o documento em claro.
2. **Given** a conta com `compeCode` 001, `branchCode` 6272, `number` 0094088392 e `checkDigit` 4, **When** a biblioteca calcula o `accountHash`, **Then** ele é o HMAC-SHA256 de `conta|001|6272|94088392|4`, diferente do `documentHash` dos mesmos dígitos ([RN76](../../docs/01-requisitos/regras-de-negocio.md#rn76)).
3. **Given** que o produto recebeu 200 em `/accounts/v2/accounts` com a conta `acc-1`, **When** ele chama `/accounts/v2/accounts/acc-1/transactions`, **Then** o evento traz o `accountHash` de `acc-1`. **Given** uma biblioteca que acabou de subir e nunca viu a lista, **Then** o campo fica vazio.
4. **Given** uma chamada com `Authorization`, `Cookie`, `client_secret` ou `client_assertion`, **When** a biblioteca monta os eventos, **Then** nenhum desses valores aparece em evento, log, trace nem buffer.
5. **Given** a chave na versão 2 `ativa` e a versão 1 `so-busca`, **When** o componente de pseudônimo lista as versões, **Then** a lista traz as duas com o estado, e os eventos novos usam só a versão 2. A troca de versão vale em até 5 minutos, sem reiniciar ([RN77](../../docs/01-requisitos/regras-de-negocio.md#rn77), [UC13](../../docs/01-requisitos/casos-de-uso/README.md#uc13)).
6. **Given** o Coletor no ambiente local, **Then** a biblioteca usa a chave falsa e fixa do ambiente local, e nunca outra.

---

### User Story 3 - Nunca no caminho da chamada (Priority: P1)

Como sistema da instituição que usa a biblioteca, quero que ela nunca atrase, bloqueie ou derrube a minha chamada, mesmo com os ingestores fora do ar ou com a fila cheia ([PR04](../../docs/00-visao-geral/premissas.md#pr04), [RN05](../../docs/01-requisitos/regras-de-negocio.md#rn05), [RNF01](../../docs/01-requisitos/requisitos.md#rnf01)).

**Why this priority**: sem essa garantia, nenhum time de produto aceita instalar a biblioteca.

**Independent Test**: medir a mesma carga de chamadas com e sem a biblioteca, com os ingestores no ar, fora do ar e com a fila cheia, e provocar falhas internas na biblioteca.

**Acceptance Scenarios**:

1. **Given** a biblioteca instalada, **When** a carga de referência roda, **Then** a biblioteca acrescenta no máximo 1 ms no p99 da chamada.
2. **Given** os dois ingestores fora do ar, **When** a instituição chama o Banco Estável, **Then** a chamada termina no mesmo tempo que terminaria sem a biblioteca.
3. **Given** a fila do Validador PCM cheia, **When** chega um registro novo, **Then** ele é descartado e contado como `fila_cheia`, e a chamada não percebe.
4. **Given** uma falha interna da biblioteca ao montar um evento, **When** a chamada acontece, **Then** a chamada recebe a resposta normal, e a falha vira log e métrica.
5. **Given** um produto que lê o corpo da resposta, **When** a biblioteca copia o corpo para o MQD, **Then** o produto recebe exatamente os mesmos bytes, no mesmo ritmo.

---

### User Story 4 - Capturar as chamadas que a instituição recebe (Priority: P2)

Como time do Validador PCM, quero que as chamadas que outras participantes fazem às APIs da instituição também sejam medidas, com `role` `SERVER` ([UC02](../../docs/01-requisitos/casos-de-uso/README.md#uc02), [RN02](../../docs/01-requisitos/regras-de-negocio.md#rn02)).

**Why this priority**: completa a medição nas duas pontas, mas a receptora sozinha já entrega valor.

**Independent Test**: instalar o middleware numa API de teste, chamá-la como o Banco Alfa e conferir o evento.

**Acceptance Scenarios**:

1. **Given** o middleware na API de contas e a API pondo no contexto o `organisationId` do Banco Alfa, tirado do token, **When** o Banco Alfa chama `/accounts/v2/accounts`, **Then** sai `chamada.capturada` com `role` `SERVER`, `clientOrgId` do Banco Alfa e `serverOrgId` da Instituição A.
2. **Given** a mesma chamada, **When** sai o evento, **Then** `processTimespan` vai da chegada da chamada ao último byte da resposta enviado, e `timeToFirstByte` até o primeiro byte enviado.
3. **Given** uma requisição sem `x-fapi-interaction-id`, **When** a API gera o valor da resposta, **Then** o evento traz o gerado em `fapiInteractionId` e `receivedFapiInteractionId` vazio.
4. **Given** uma resposta GET 200 com corpo de endpoint do catálogo, **When** passa no filtro, **Then** também sai `resposta.capturada` com o corpo.
5. **Given** uma chamada sem `clientOrgId` no contexto, **When** ela termina, **Then** o registro vai para o descarte como `contexto_incompleto`, e a resposta não muda.

---

### User Story 5 - O filtro do MQD e o corpo (Priority: P2)

Como time do Validador MQD, quero receber o corpo só das respostas que eu valido, por um filtro que eu possa mudar sem deploy, para receber o necessário e reduzir o dado pessoal enviado ([RN74](../../docs/01-requisitos/regras-de-negocio.md#rn74), [RNF12](../../docs/01-requisitos/requisitos.md#rnf12)).

**Why this priority**: o padrão já resolve a primeira versão. A mudança sem deploy é o que evita um release a cada ajuste.

**Independent Test**: passar chamadas que passam e que não passam no filtro, mudar o filtro com o processo no ar e conferir o que chega ao ingestor do MQD.

**Acceptance Scenarios**:

1. **Given** o filtro padrão, **When** chegam uma GET 200 com corpo de endpoint conhecido, uma POST 201 com corpo, uma GET 404 e uma GET 200 de URL fora do catálogo, **Then** só a primeira gera `resposta.capturada`, e todas geram `chamada.capturada` sem corpo.
2. **Given** o teto do corpo de 2 MB, **When** chega uma resposta 200 de 3 MB, **Then** `resposta.capturada` sai sem o corpo, com o motivo `corpo_grande_demais`.
3. **Given** o filtro mudado na configuração para incluir 404, **When** passam 30 s, **Then** uma GET 404 com corpo passa a gerar `resposta.capturada`, sem reiniciar o sistema.
4. **Given** uma chamada de dados, **When** sai o evento, **Then** ele traz `consentId` e `resourceId` quando o contexto os informa ([RN75](../../docs/01-requisitos/regras-de-negocio.md#rn75)).

---

### Edge Cases

- **O produto não lê o corpo, ou descarta a resposta antes do fim:** o registro sai com `outcome` `response` e `processTimespan` até o descarte da resposta; o `resposta.capturada` não sai, porque o corpo não foi recebido inteiro.
- **O produto cancela a chamada depois de enviada:** sai `connection-failure` ou, depois de 15 s, `timeout` ([RN06a](../../docs/01-requisitos/regras-de-negocio.md#rn06a)).
- **Corpo comprimido (gzip):** o corpo vai ao MQD descomprimido, como o produto o lê. `responseBytes` é o tamanho recebido.
- **Corpo que não é JSON numa resposta que passaria no filtro:** `chamada.capturada` sai; `resposta.capturada` não sai, e o caso vira métrica.
- **Contexto com documento inválido** (dígitos de menos, letras num CPF): o `documentHash` fica vazio e o caso vira métrica, sem impedir o evento.
- **Mesma conta listada de novo:** o par `accountId` → `accountHash` é renovado. A memória desses pares tem teto e TTL de 24 h.
- **Chave do pseudônimo indisponível na subida:** a biblioteca sobe, os eventos saem sem pseudônimos, e um alerta crítico sai até a chave voltar.
- **Endpoint de versão desligada para a coleta:** a captura de tráfego continua ([RN92](../../docs/01-requisitos/regras-de-negocio.md#rn92)).

## Requirements *(mandatory)*

### Functional Requirements

**Captura**

- **FR-001**: A biblioteca MUST capturar toda chamada Open Finance feita por um cliente HTTP em que ela está instalada (`CLIENT`) e toda chamada recebida por uma API em que ela está instalada (`SERVER`), inclusive 4XX, 5XX e chamadas sem resposta ([RN01](../../docs/01-requisitos/regras-de-negocio.md#rn01), [RN08](../../docs/01-requisitos/regras-de-negocio.md#rn08)).
- **FR-002**: Os instantes MUST seguir a definição da PCM oficial da release 2026D: no `CLIENT`, do instante antes do primeiro byte enviado até o último byte recebido; no `SERVER`, da chegada até o último byte enviado; mais `timeToFirstByte` ([RN06](../../docs/01-requisitos/regras-de-negocio.md#rn06)).
- **FR-003**: Chamada sem resposta MUST sair com `timeout` e status 408 depois de 15 s, `connection-failure` sem status, ou `cancelled-before-send` sem status ([RN06a](../../docs/01-requisitos/regras-de-negocio.md#rn06a)).
- **FR-004**: O endpoint MUST ser identificado pelo catálogo da spec 001, nunca pela URL real; fora do catálogo, `endpoint` vazio e `unknownEndpoint` verdadeiro ([RN04](../../docs/01-requisitos/regras-de-negocio.md#rn04)).
- **FR-005**: A biblioteca MUST registrar o que veio, sem corrigir nem julgar ([RN07](../../docs/01-requisitos/regras-de-negocio.md#rn07)).

**Contexto da captura**

- **FR-006**: O sistema que usa a biblioteca MUST poder informar, em cada chamada, o contexto da captura: `serverOrgId` no `CLIENT`, `clientOrgId` no `SERVER`, e documento, conta, `consentId` e `resourceId` nos dois ([RN03a](../../docs/01-requisitos/regras-de-negocio.md#rn03a)).
- **FR-007**: O `organisationId` e o `clientSSId` da instituição MUST vir da configuração. No `CLIENT`, sem `serverOrgId` no contexto, a biblioteca MUST procurar o host da URL num mapa da configuração.
- **FR-008**: Sem a contraparte, o registro MUST ir para o descarte com o motivo `contexto_incompleto`, contado e alertado ([RN66](../../docs/01-requisitos/regras-de-negocio.md#rn66)).

**Privacidade**

- **FR-009**: Credenciais (`Authorization`, cookies, tokens, `client_secret`, asserções) MUST ser retiradas antes de qualquer outra etapa e nunca aparecer em evento, log, trace ou buffer ([RN73](../../docs/01-requisitos/regras-de-negocio.md#rn73)).
- **FR-010**: O documento MUST virar `documentHash`, o HMAC-SHA256 do documento normalizado (CPF com 11 dígitos, CNPJ com 14 caracteres, inclusive o alfanumérico), com a versão da chave em `hmacKeyVersion` ([RN71](../../docs/01-requisitos/regras-de-negocio.md#rn71), [RN72](../../docs/01-requisitos/regras-de-negocio.md#rn72)).
- **FR-011**: Na família Contas, a conta MUST virar `accountHash` pela normalização da [RN76](../../docs/01-requisitos/regras-de-negocio.md#rn76), com a mesma chave. No `CLIENT`, a biblioteca MUST aprender o par `accountId` → `accountHash` das respostas 2XX de `GET /accounts/v2/accounts` e `GET /accounts/v2/accounts/{accountId}`, em memória, com TTL de 24 h e teto de entradas.
- **FR-012**: O cálculo MUST morar no componente de pseudônimo, o único código que lê a chave, publicado em pacote próprio e usado também pelo BFF ([ADR-009](../../docs/05-adr/ADR-009-componente-de-pseudonimo.md)). Ele MUST expor as versões válidas com o estado `ativa` ou `so-busca` e reler as versões a cada 5 minutos (configurável) ([RN77](../../docs/01-requisitos/regras-de-negocio.md#rn77)).
- **FR-013**: O documento e a conta em claro MUST ser descartados logo depois do cálculo, no segundo plano, e nunca sair do processo ([RNF08](../../docs/01-requisitos/requisitos.md#rnf08)).

**Caminho da chamada**

- **FR-014**: No caminho da chamada, a biblioteca MUST só copiar os dados e enfileirar. Identificação, pseudônimo, filtro e montagem MUST rodar em segundo plano ([RN05](../../docs/01-requisitos/regras-de-negocio.md#rn05)).
- **FR-015**: Nenhuma falha da biblioteca MUST chegar à chamada observada. A falha vira log e métrica.
- **FR-016**: O corpo da resposta MUST ser copiado sem mudar os bytes nem o ritmo que o produto recebe ou envia.

**Filtro e corpo**

- **FR-017**: `chamada.capturada` MUST sair sempre, sem corpo, para o Validador PCM. `resposta.capturada` MUST sair só quando a chamada passa no filtro do MQD, com padrão `GET`, status 2XX, corpo não vazio e endpoint do catálogo, nos dois papéis ([RN60](../../docs/01-requisitos/regras-de-negocio.md#rn60), [RN74](../../docs/01-requisitos/regras-de-negocio.md#rn74)).
- **FR-018**: O filtro MUST ser configurável e uma mudança MUST valer em até 30 s, sem reiniciar ([RNF12](../../docs/01-requisitos/requisitos.md#rnf12)).
- **FR-019**: Acima do teto do corpo, `resposta.capturada` MUST sair sem o corpo, com `bodySkipReason` `corpo_grande_demais`, pela fábrica da spec 002.
- **FR-020**: `consentId` e `resourceId` MUST sair no evento quando o contexto os informa ([RN75](../../docs/01-requisitos/regras-de-negocio.md#rn75)).

**Cenários Gherkin**

- **FR-021**: Os cenários de `captura-de-trafego.feature` e `privacidade.feature` MUST rodar no CI, salvo os que dependem de specs seguintes e ficam marcados: a paginação da coleta ativa ([RN05a](../../docs/01-requisitos/regras-de-negocio.md#rn05a)), a versão desligada para a coleta ([RN92](../../docs/01-requisitos/regras-de-negocio.md#rn92)), a base de transações ([RN47](../../docs/01-requisitos/regras-de-negocio.md#rn47)) e a busca do back-office. Os cenários `@spec-003` das features da spec 002 passam a rodar.

### Key Entities

- **Registro de captura**: o que a biblioteca copia no caminho da chamada: papel, método, URL, status, instantes, tamanhos, cabeçalhos sem credencial, `x-fapi-interaction-id` enviado e recebido, corpo (quando pode ir ao MQD) e o contexto.
- **Contexto da captura**: os valores que o sistema informa na chamada (contraparte, documento, conta, `consentId`, `resourceId`).
- **Pseudônimo**: `documentHash` ou `accountHash`, com a versão da chave.
- **Versão da chave**: número, estado (`ativa` ou `so-busca`) e o segredo, que só o componente de pseudônimo vê.
- **Filtro do MQD**: métodos, faixas de status, corpo não vazio e endpoint conhecido.
- **Mapa de hosts**: host da URL para o `organisationId` da contraparte.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Na carga de referência, a biblioteca acrescenta no máximo 1 ms no p99 da chamada observada, com os ingestores no ar e fora do ar ([RNF01](../../docs/01-requisitos/requisitos.md#rnf01)).
- **SC-002**: 100% das chamadas de teste, nos dois papéis, viram um `chamada.capturada` com o papel, as organizações e os instantes certos, ou um descarte contado com o motivo.
- **SC-003**: Um teste que percorre todos os eventos, logs, traces e buffers de um conjunto de chamadas com CPFs, CNPJs, contas e credenciais conhecidos encontra 0 valores em claro ([RNF08](../../docs/01-requisitos/requisitos.md#rnf08)).
- **SC-004**: Os pseudônimos da biblioteca batem em 100% com os vetores fixos do componente de pseudônimo, que o BFF também confere.
- **SC-005**: Uma mudança no filtro do MQD vale em até 30 s em 100% das vezes, sem reiniciar.
- **SC-006**: Nenhuma falha provocada dentro da biblioteca muda a resposta que o produto recebe ou envia.

## Assumptions

- Os eventos, o envio, os buffers e os ingestores falsos são os da spec 002. A biblioteca usa o buffer em memória nos sistemas da instituição.
- O filtro do MQD vem da configuração do sistema, com releitura sem reiniciar. A leitura direta da API de operação entra com a spec 008, que cria a API; até lá, o mesmo formato de seção (`filtro-mqd`) é usado na configuração.
- A chave do pseudônimo vem da configuração do sistema, como segredo, até o time de infra definir o cofre ([Q15](../../docs/07-gerenciamento/perguntas.md#q15)). No ambiente local, é falsa e fixa.
- O tratamento do corpo no log do ingestor depende do jurídico ([Q03](../../docs/07-gerenciamento/perguntas.md#q03)) e não muda o que a biblioteca envia: o corpo vai inteiro ao MQD, pelo filtro.
- A comparação do catálogo com a lista de endpoints aceitos pela PCM oficial ([RN93](../../docs/01-requisitos/regras-de-negocio.md#rn93)) precisa de uma captura dessa lista, como foi feito com a tabela F02. Sem a captura no repositório, o cenário fica marcado para quando ela existir.
- A contagem de cota dos produtos ([RN35](../../docs/01-requisitos/regras-de-negocio.md#rn35)) entra na spec 005.
- No lado `SERVER`, o middleware mede dentro da API, não na borda; a diferença para o fornecedor é conhecida ([R17](../../docs/07-gerenciamento/riscos.md)).
