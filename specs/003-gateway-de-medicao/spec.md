# Feature Specification: Gateway de medição

**Feature Branch**: `003-gateway-de-medicao`

**Created**: 2026-11-24

**Status**: Draft

**Input**: User description: "Biblioteca de captura: handler CLIENT, middleware SERVER, catálogo embutido, pacote de pseudônimo (documento e conta, versões válidas), filtro do MQD lido da API de operação, contexto da captura e retirada de credenciais. Usar docs/ e os .feature captura-de-trafego e privacidade. Nome curto: biblioteca-de-captura". Durante o clarify, a captura passou a ser um gateway de medição ([ADR-010](../../docs/05-adr/ADR-010-gateway-de-medicao.md)), e a spec foi reescrita com esse escopo.

**Origem em `docs/`**: [ADR-010](../../docs/05-adr/ADR-010-gateway-de-medicao.md), [UC01](../../docs/01-requisitos/casos-de-uso/README.md#uc01), [UC13](../../docs/01-requisitos/casos-de-uso/README.md#uc13), [RN01](../../docs/01-requisitos/regras-de-negocio.md#rn01) a [RN09](../../docs/01-requisitos/regras-de-negocio.md#rn09), [RN03a](../../docs/01-requisitos/regras-de-negocio.md#rn03a), [RN06a](../../docs/01-requisitos/regras-de-negocio.md#rn06a), [RN71](../../docs/01-requisitos/regras-de-negocio.md#rn71) a [RN77](../../docs/01-requisitos/regras-de-negocio.md#rn77), [RN74a](../../docs/01-requisitos/regras-de-negocio.md#rn74a), [RNF01](../../docs/01-requisitos/requisitos.md#rnf01), [RNF08](../../docs/01-requisitos/requisitos.md#rnf08), [RNF12](../../docs/01-requisitos/requisitos.md#rnf12), [RNF15](../../docs/01-requisitos/requisitos.md#rnf15), [PR04](../../docs/00-visao-geral/premissas.md#pr04), [PR06](../../docs/00-visao-geral/premissas.md#pr06), [ADR-006](../../docs/05-adr/ADR-006-pseudonimo-hmac.md), [ADR-009](../../docs/05-adr/ADR-009-componente-de-pseudonimo.md), [contrato de envio](../../docs/01-requisitos/contrato-de-envio.md) (contexto da captura, pseudônimo da conta). Cenários Gherkin: [captura-de-trafego.feature](../../docs/01-requisitos/gherkin/captura-de-trafego.feature) e [privacidade.feature](../../docs/01-requisitos/gherkin/privacidade.feature). Depende da [spec 002](../002-contrato-e-envio/spec.md) (eventos e envio) e da [spec 001](../001-fundacao-e-catalogo/spec.md) (catálogo).

## Clarifications

### Session 2026-11-24

- Q: Se o Coletor subir sem conseguir ler a chave do pseudônimo, o que ele faz com as chamadas enquanto a chave não volta? → A: Fica pendente até o time de infra definir de onde vem a chave ([Q17](../../docs/07-gerenciamento/perguntas.md#q17), ligada à [Q15](../../docs/07-gerenciamento/perguntas.md#q15)). Nesta spec, a chave vem da configuração do Coletor na subida; sem ela, o Coletor registra um erro de configuração e os eventos saem sem pseudônimo da conta.
- Q: Onde a medição acontece: numa biblioteca dentro de cada sistema ou num ponto único? → A: Num ponto único. O Coletor vira o gateway de medição na frente do proxy do fornecedor: os sistemas chamam o Coletor no formato `{endereço do gateway}/{consentId}/{rota do Open Finance}`, com o token em `Authorization`, e ele repassa ao proxy (no local, ao Simulator), medindo no meio ([ADR-010](../../docs/05-adr/ADR-010-gateway-de-medicao.md)). A constituição foi para a versão 2.0.0.
- Q: De onde vêm o banco chamado e o cliente? → A: Do consentimento da URL, pelo registro de consentimentos do Coletor. A spec 004 entrega o registro real; esta spec define a consulta e usa uma implementação com os mesmos dados do Simulator ([RN03a](../../docs/01-requisitos/regras-de-negocio.md#rn03a)).
- Q: E as chamadas que outras participantes fazem às APIs da instituição (`SERVER`)? → A: Ficam fora desta spec e pendentes ([Q19](../../docs/07-gerenciamento/perguntas.md#q19)); o fornecedor já as reporta à PCM.
- Q: Quanto o gateway pode acrescentar de atraso? → A: No máximo 10 ms no p99 da chamada, com várias instâncias ([RNF01](../../docs/01-requisitos/requisitos.md#rnf01), [RNF15](../../docs/01-requisitos/requisitos.md#rnf15)).
- Q: O proxy envelopa a resposta? → A: Não se sabe ainda ([Q18](../../docs/07-gerenciamento/perguntas.md#q18)). Esta spec supõe que a resposta passa como o banco mandou.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Os sistemas chamam o Open Finance pelo gateway, sem perceber diferença (Priority: P1) 🎯 MVP

Como sistema da instituição, quero chamar o Coletor do mesmo jeito que chamo o proxy do fornecedor hoje e receber a mesma resposta, para passar a ser medido trocando só o endereço ([ADR-010](../../docs/05-adr/ADR-010-gateway-de-medicao.md), [RN02](../../docs/01-requisitos/regras-de-negocio.md#rn02)).

**Why this priority**: sem o repasse fiel, nenhum sistema troca o endereço, e nada é medido.

**Independent Test**: apontar um cliente de teste para o gateway, com o Simulator no lugar do proxy, e comparar as respostas com as que o Simulator dá direto.

**Acceptance Scenarios**:

1. **Given** o app chamando `{gateway}/{consentId}/open-banking/accounts/v2/accounts?page=1` com um token, **When** o proxy responde 200 com um corpo, **Then** o app recebe o mesmo status, os mesmos cabeçalhos de resposta e o mesmo corpo, byte a byte, e o proxy recebe o mesmo método, rota, consentimento, query string, cabeçalhos e token.
2. **Given** um proxy que responde 4XX ou 5XX, **When** a chamada passa pelo gateway, **Then** o app recebe exatamente essa resposta.
3. **Given** um proxy que não responde em 15 s, **When** a chamada passa pelo gateway, **Then** o app recebe 504, e o evento sai com `timeout` e status 408. **Given** um proxy inacessível, **Then** o app recebe 502, e o evento sai com `connection-failure` sem status ([RN06a](../../docs/01-requisitos/regras-de-negocio.md#rn06a)).
4. **Given** uma chamada sem consentimento ou sem rota na URL, **When** ela chega ao gateway, **Then** o gateway responde 400 em `problem+json`, sem chamar o proxy, e o caso vira métrica.
5. **Given** a carga de referência, **When** passa pelo gateway, **Then** ele acrescenta no máximo 10 ms no p99 da chamada, com os ingestores no ar e fora do ar.

---

### User Story 2 - Medir cada chamada como a PCM oficial (Priority: P1)

Como time do Validador PCM e do Validador MQD, quero que toda chamada que passa pelo gateway vire um `chamada.capturada` e, quando passar no filtro do MQD, um `resposta.capturada` com o corpo, medidos como a PCM oficial define ([UC01](../../docs/01-requisitos/casos-de-uso/README.md#uc01), [RN01](../../docs/01-requisitos/regras-de-negocio.md#rn01), [RN06](../../docs/01-requisitos/regras-de-negocio.md#rn06)).

**Why this priority**: é a primeira fonte de dados reais do Coletor.

**Independent Test**: passar chamadas conhecidas pelo gateway e conferir os eventos nos ingestores falsos da spec 002.

**Acceptance Scenarios**:

1. **Given** o consentimento "c-1" de Mariana no Banco Estável, **When** o app faz 10 chamadas GET 200 em endpoints do catálogo com "c-1", **Then** o ingestor do Validador PCM recebe 10 `chamada.capturada` com `role` `CLIENT`, `serverOrgId` do Banco Estável e `documentHash` de Mariana, e o do Validador MQD recebe 10 `resposta.capturada` com o corpo.
2. **Given** uma chamada que o gateway repassou às 10:00:00.000, com o primeiro byte da resposta do proxy às 10:00:00.200 e o último às 10:00:00.900, **When** sai o evento, **Then** `timestamp` é 10:00:00.000, `processTimespan` é 900 e `timeToFirstByte` é 200 ([RN06](../../docs/01-requisitos/regras-de-negocio.md#rn06)).
3. **Given** a rota `/open-banking/accounts/v99/accounts`, **When** o endpoint é identificado, **Then** o evento sai com `endpoint` vazio e `unknownEndpoint` verdadeiro ([RN04](../../docs/01-requisitos/regras-de-negocio.md#rn04)).
4. **Given** um consentimento que não está no registro, **When** a chamada passa, **Then** ela é repassada e respondida normalmente, nenhum evento sai, e o descarte `contexto_incompleto` é contado e alertado ([RN03a](../../docs/01-requisitos/regras-de-negocio.md#rn03a)).
5. **Given** chamadas a Token, DCR, Consentimentos, Recursos ou dados, **When** passam pelo gateway, **Then** sempre existe um `chamada.capturada` ([RN08](../../docs/01-requisitos/regras-de-negocio.md#rn08)).
6. **Given** um `x-fapi-interaction-id` devolvido diferente do enviado e um corpo fora do schema, **When** o Coletor registra a chamada, **Then** os dois valores e o corpo saem como vieram, sem erro atribuído pelo Coletor ([RN07](../../docs/01-requisitos/regras-de-negocio.md#rn07)).

---

### User Story 3 - Uma falha da medição nunca muda a chamada (Priority: P1)

Como sistema da instituição, quero que nada na medição mude, atrase além da meta ou derrube a minha chamada ([PR04](../../docs/00-visao-geral/premissas.md#pr04), [RN05](../../docs/01-requisitos/regras-de-negocio.md#rn05)).

**Why this priority**: o gateway está no caminho de todas as chamadas da instituição.

**Independent Test**: provocar falhas na medição, encher a fila e derrubar os ingestores durante uma carga, e conferir que as respostas não mudam.

**Acceptance Scenarios**:

1. **Given** uma falha ao montar o evento, **When** o app chama o gateway, **Then** o app recebe a resposta do proxy normalmente, e a falha vira log e métrica.
2. **Given** a fila do Validador PCM cheia, **When** chega uma chamada nova, **Then** a medição dela é descartada e contada como `fila_cheia`, e a chamada segue.
3. **Given** os dois ingestores fora do ar, **When** o app chama o gateway, **Then** o atraso fica dentro dos 10 ms no p99.
4. **Given** o registro de consentimentos lento ou fora do ar, **When** o app chama o gateway, **Then** a chamada não espera por ele: a consulta acontece em segundo plano.

---

### User Story 4 - Nenhum documento nem credencial em claro (Priority: P1)

Como analista de conformidade e privacidade, quero que o cliente e a conta saiam só como pseudônimo HMAC com a versão da chave, e que nenhum token saia do gateway, nem vá para log ([PR06](../../docs/00-visao-geral/premissas.md#pr06), [RN71](../../docs/01-requisitos/regras-de-negocio.md#rn71), [RN73](../../docs/01-requisitos/regras-de-negocio.md#rn73), [RN76](../../docs/01-requisitos/regras-de-negocio.md#rn76)).

**Why this priority**: o gateway passa a ver todos os tokens e todos os corpos da instituição.

**Independent Test**: passar chamadas com tokens, cookies, documentos e contas conhecidos e procurar os valores em claro em todos os eventos, logs, traces e buffers.

**Acceptance Scenarios**:

1. **Given** uma chamada com `Authorization`, `Cookie`, `client_secret` ou `client_assertion`, **When** a chamada passa, **Then** o proxy recebe esses valores, e nenhum deles aparece em evento, log, trace nem buffer.
2. **Given** o consentimento com o documento "900.123.456-78" ou "90012345678", **When** sai o evento, **Then** ele traz o mesmo `documentHash` nos dois formatos, com `hmacKeyVersion`, e nunca o documento.
3. **Given** a conta com `compeCode` 001, `branchCode` 6272, `number` 0094088392 e `checkDigit` 4, **When** o Coletor calcula o `accountHash`, **Then** ele é o HMAC-SHA256 de `conta|001|6272|94088392|4`, diferente do `documentHash` dos mesmos dígitos.
4. **Given** que passou pelo gateway uma resposta 200 de `/accounts/v2/accounts` com a conta `acc-1`, **When** o app chama `/accounts/v2/accounts/acc-1/transactions`, **Then** o evento traz o `accountHash` de `acc-1`. Sem ter visto a lista e sem a conta no consentimento, o campo fica vazio.
5. **Given** a chave na versão 2 `ativa` e a versão 1 `so-busca`, **When** o componente de pseudônimo lista as versões, **Then** traz as duas com o estado, e os pseudônimos novos usam só a versão 2, em até 5 minutos depois da troca ([RN77](../../docs/01-requisitos/regras-de-negocio.md#rn77)).
6. **Given** o Coletor no ambiente local, **Then** ele usa a chave falsa e fixa, e nunca outra.

---

### User Story 5 - O filtro do MQD sem deploy (Priority: P2)

Como time do Validador MQD, quero receber o corpo só das respostas que eu valido, por um filtro que eu mude sem deploy ([RN74](../../docs/01-requisitos/regras-de-negocio.md#rn74), [RN74a](../../docs/01-requisitos/regras-de-negocio.md#rn74a)).

**Why this priority**: o padrão resolve a primeira versão; a mudança sem deploy evita um release a cada ajuste.

**Independent Test**: passar chamadas que passam e que não passam no filtro e mudar o filtro com o Coletor no ar.

**Acceptance Scenarios**:

1. **Given** o filtro padrão, **When** passam uma GET 200 com corpo de endpoint conhecido, uma POST 201 com corpo, uma GET 404 e uma GET 200 fora do catálogo, **Then** só a primeira gera `resposta.capturada`, e todas geram `chamada.capturada` sem corpo.
2. **Given** o teto do corpo de 2 MB, **When** passa uma resposta 200 de 3 MB, **Then** o app recebe os 3 MB, e `resposta.capturada` sai sem o corpo, com `corpo_grande_demais`.
3. **Given** o filtro mudado na configuração para incluir 404, **When** passam 30 s, **Then** uma GET 404 com corpo passa a gerar `resposta.capturada`, sem reiniciar.

---

### Edge Cases

- **O app desiste no meio da resposta:** o gateway continua lendo a resposta do proxy até o fim, para medir até o último byte e ter o corpo inteiro, até o teto do corpo.
- **Resposta comprimida pelo proxy:** o app recebe os bytes como vieram. O corpo que vai ao MQD é descomprimido; `responseBytes` é o tamanho recebido.
- **Corpo que não é JSON numa resposta que passaria no filtro:** `chamada.capturada` sai; `resposta.capturada` não sai, e o caso vira métrica.
- **Cabeçalhos de salto** (`Connection`, `Transfer-Encoding`, `Keep-Alive` e afins): não são repassados, como em qualquer proxy HTTP.
- **Chave do pseudônimo ausente da configuração:** erro de configuração, registrado em log e métrica; os eventos saem sem `accountHash`. O caso com o cofre fica pendente ([Q17](../../docs/07-gerenciamento/perguntas.md#q17)).
- **Coleta ativa:** passa pelo mesmo gateway e é medida do mesmo jeito, com a origem `coleta` (spec 005).
- **Chamadas recebidas pela instituição (`SERVER`):** fora desta spec ([Q19](../../docs/07-gerenciamento/perguntas.md#q19)).

## Requirements *(mandatory)*

### Functional Requirements

**Repasse**

- **FR-001**: O Coletor MUST aceitar chamadas no formato `{endereço do gateway}/{consentId}/{rota do Open Finance}`, com qualquer método, query string, cabeçalhos e corpo, e repassá-las ao proxy do fornecedor configurado, no mesmo formato ([ADR-010](../../docs/05-adr/ADR-010-gateway-de-medicao.md)).
- **FR-002**: A resposta do proxy MUST voltar ao sistema sem mudança de status, cabeçalhos (salvo os de salto) nem corpo, no mesmo ritmo em que chega.
- **FR-003**: Sem resposta do proxy em 15 s, o Coletor MUST responder 504; com o proxy inacessível, 502. Depois dos cabeçalhos, 15 s sem nenhum byte do corpo MUST encerrar a leitura, com o evento como `timeout`. Uma URL sem consentimento ou sem rota MUST receber 400 em `problem+json`, sem chamar o proxy.
- **FR-004**: O endereço do proxy MUST vir da configuração. No ambiente local, é o Simulator.
- **FR-005**: No caminho da chamada, o Coletor MUST só repassar, copiar e enfileirar. Consulta de consentimento, identificação, pseudônimo, filtro e montagem MUST rodar em segundo plano ([RN05](../../docs/01-requisitos/regras-de-negocio.md#rn05)).
- **FR-006**: O gateway MUST acrescentar no máximo 10 ms no p99 da chamada e poder rodar em várias instâncias, sem estado no caminho da chamada ([RNF01](../../docs/01-requisitos/requisitos.md#rnf01), [RNF15](../../docs/01-requisitos/requisitos.md#rnf15)).
- **FR-007**: Nenhuma falha da medição MUST mudar ou derrubar a chamada repassada.

**Medição**

- **FR-008**: Toda chamada repassada MUST virar um `chamada.capturada`, inclusive 4XX, 5XX e sem resposta, com `role` `CLIENT` ([RN01](../../docs/01-requisitos/regras-de-negocio.md#rn01), [RN08](../../docs/01-requisitos/regras-de-negocio.md#rn08)).
- **FR-009**: Os instantes MUST seguir a PCM da release 2026D, do instante antes do primeiro byte enviado ao proxy até o último byte recebido dele, mais `timeToFirstByte` ([RN06](../../docs/01-requisitos/regras-de-negocio.md#rn06), [RN06a](../../docs/01-requisitos/regras-de-negocio.md#rn06a)).
- **FR-010**: O endpoint MUST ser identificado pela rota, pelo catálogo da spec 001; fora do catálogo, `endpoint` vazio e `unknownEndpoint` verdadeiro ([RN04](../../docs/01-requisitos/regras-de-negocio.md#rn04)).
- **FR-011**: O `serverOrgId` e o `documentHash` MUST vir do registro de consentimentos, pelo `consentId`; o `clientOrgId` e o `clientSSId`, da configuração. Sem o banco, o registro MUST ir para o descarte `contexto_incompleto`, contado e alertado ([RN03a](../../docs/01-requisitos/regras-de-negocio.md#rn03a)).
- **FR-012**: A consulta ao registro de consentimentos MUST ficar atrás de uma interface. Esta spec entrega uma implementação com os dados do Simulator; a spec 004 entrega a real.
- **FR-013**: O Coletor MUST registrar o que veio, sem corrigir nem julgar ([RN07](../../docs/01-requisitos/regras-de-negocio.md#rn07)).

**Privacidade**

- **FR-014**: Credenciais MUST ser repassadas ao proxy e retiradas da cópia antes de qualquer outra etapa, e nunca aparecer em evento, log, trace ou buffer ([RN73](../../docs/01-requisitos/regras-de-negocio.md#rn73)).
- **FR-015**: Na família Contas, a conta MUST virar `accountHash` pela normalização da [RN76](../../docs/01-requisitos/regras-de-negocio.md#rn76): do recurso do consentimento, ou aprendida das respostas 2XX de contas que passam pelo gateway, em memória, com TTL de 24 h e teto de entradas.
- **FR-016**: O cálculo MUST morar no componente de pseudônimo, o único código que lê a chave, publicado em pacote próprio e usado também pelo BFF. Ele MUST expor as versões válidas com o estado e relê-las a cada 5 minutos (configurável) ([ADR-009](../../docs/05-adr/ADR-009-componente-de-pseudonimo.md), [RN77](../../docs/01-requisitos/regras-de-negocio.md#rn77)).
- **FR-017**: Nenhum documento, conta nem credencial em claro MUST sair do Coletor ([RNF08](../../docs/01-requisitos/requisitos.md#rnf08)).

**Filtro e corpo**

- **FR-018**: `resposta.capturada` MUST sair só quando a chamada passa no filtro do MQD, com padrão `GET`, status 2XX, corpo não vazio e endpoint do catálogo ([RN74](../../docs/01-requisitos/regras-de-negocio.md#rn74)).
- **FR-019**: O filtro MUST vir da configuração do Coletor e valer em até 30 s depois de uma mudança, sem reiniciar ([RN74a](../../docs/01-requisitos/regras-de-negocio.md#rn74a), [RNF12](../../docs/01-requisitos/requisitos.md#rnf12)).
- **FR-020**: Acima do teto do corpo, `resposta.capturada` MUST sair sem o corpo, com `corpo_grande_demais`, pela fábrica da spec 002; o sistema recebe o corpo inteiro.
- **FR-021**: `consentId` e, quando a rota o trouxer, `resourceId` MUST sair no evento ([RN75](../../docs/01-requisitos/regras-de-negocio.md#rn75)).

**Cenários Gherkin**

- **FR-022**: Os cenários de `captura-de-trafego.feature` e `privacidade.feature` MUST rodar no CI, salvo os marcados para depois: `@pendente-q19` (lado `SERVER`), a paginação da coleta ativa ([RN05a](../../docs/01-requisitos/regras-de-negocio.md#rn05a)), a versão desligada para a coleta ([RN92](../../docs/01-requisitos/regras-de-negocio.md#rn92)), a base de transações ([RN47](../../docs/01-requisitos/regras-de-negocio.md#rn47)), a busca do back-office e a lista de endpoints da PCM ([RN93](../../docs/01-requisitos/regras-de-negocio.md#rn93)). Os cenários `@spec-003` das features da spec 002 passam a rodar.

### Key Entities

- **Chamada repassada**: método, consentimento, rota, query string, cabeçalhos e corpo da requisição; status, cabeçalhos e corpo da resposta do proxy; instantes de envio, primeiro e último byte.
- **Registro de captura**: a cópia da chamada, sem credenciais, que segue para a medição em segundo plano.
- **Consentimento resolvido**: `consentId` → `serverOrgId`, `documentHash`, `hmacKeyVersion` e as contas com `accountHash`.
- **Versão da chave**: número e estado (`ativa` ou `so-busca`); o segredo só o componente de pseudônimo vê.
- **Filtro do MQD**: métodos, faixas de status, corpo não vazio e endpoint conhecido.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Na carga de referência, o gateway acrescenta no máximo 10 ms no p99 da chamada, com os ingestores no ar e fora do ar.
- **SC-002**: Em 100% das chamadas de teste, o sistema recebe do gateway exatamente o status, os cabeçalhos de resposta e o corpo que o proxy devolveu.
- **SC-003**: 100% das chamadas de teste viram um `chamada.capturada` com o papel, as organizações e os instantes certos, ou um descarte contado com o motivo.
- **SC-004**: Um teste que percorre todos os eventos, logs, traces e buffers de um conjunto de chamadas com tokens, CPFs, CNPJs e contas conhecidos encontra 0 valores em claro ([RNF08](../../docs/01-requisitos/requisitos.md#rnf08)).
- **SC-005**: Os pseudônimos batem em 100% com os vetores fixos do componente de pseudônimo, que o BFF também confere.
- **SC-006**: Nenhuma falha provocada na medição muda a resposta que o sistema recebe.
- **SC-007**: Uma mudança no filtro do MQD vale em até 30 s em 100% das vezes, sem reiniciar.

## Assumptions

- Os eventos, o envio, os buffers e os ingestores falsos são os da spec 002. O tráfego usa o buffer em memória, para o caminho da chamada nunca esperar uma gravação.
- O Simulator faz o papel do proxy no ambiente local e precisa aceitar o formato `{consentId}/{rota}`. Se ele ainda não aceitar, a mudança é feita no Simulator, que é outro repositório; esta spec inclui um proxy falso nos testes até lá.
- A resposta do proxy passa como o banco mandou ([Q18](../../docs/07-gerenciamento/perguntas.md#q18)).
- O registro de consentimentos real vem com a spec 004; aqui, a implementação usa os consentimentos do Simulator, carregados de um arquivo de dados.
- A chave do pseudônimo vem da configuração do Coletor até o cofre ser definido ([Q15](../../docs/07-gerenciamento/perguntas.md#q15)); no local, é falsa e fixa.
- O tratamento do corpo no log do ingestor depende do jurídico ([Q03](../../docs/07-gerenciamento/perguntas.md#q03)) e não muda o que o Coletor envia.
- A contagem de cota dos produtos ([RN35](../../docs/01-requisitos/regras-de-negocio.md#rn35)) entra na spec 005, e passa a ser feita pelo próprio gateway.
- O tempo medido inclui o proxy do fornecedor, diferente do reporte do fornecedor, que mede no próprio proxy ([R17](../../docs/07-gerenciamento/riscos.md)).
- Alta disponibilidade em produção (balanceador, instâncias, atualização sem parada) depende de onde o Coletor vai rodar ([Q14](../../docs/07-gerenciamento/perguntas.md#q14)). Esta spec garante que o gateway não guarda estado no caminho da chamada e roda em várias instâncias.
