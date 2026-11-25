# Feature Specification: Coleta e limites

**Feature Branch**: `005-coleta-e-limites`

**Created**: 2026-11-25

**Status**: Draft

**Input**: User description: "Coleta e limites: execução dos fluxos (recursos e de dados) pelo proxy do fornecedor com o token do proxy, janela pela data coberta, TPM por transmissora × endpoint, contagem de cota dos produtos pelo gateway, cota com os tetos de 20% e 70%, paginação oficial e base de transações, contra o Simulator. Usar docs/ e os .feature cota-e-limites e paginacao. Nome curto: coleta-e-limites"

**Origem em `docs/`**:
- **Casos de uso e requisitos:** [UC05](../../docs/01-requisitos/casos-de-uso/README.md#uc05), [UC06](../../docs/01-requisitos/casos-de-uso/README.md#uc06) e [UC15](../../docs/01-requisitos/casos-de-uso/README.md#uc15), todos aprovados; [RF06](../../docs/01-requisitos/requisitos.md#rf06) e [RF07](../../docs/01-requisitos/requisitos.md#rf07).
- **Regras:**
  - coleta: [RN05a](../../docs/01-requisitos/regras-de-negocio.md#rn05a), [RN06a](../../docs/01-requisitos/regras-de-negocio.md#rn06a), [RN10](../../docs/01-requisitos/regras-de-negocio.md#rn10) a [RN17](../../docs/01-requisitos/regras-de-negocio.md#rn17) e [RN19](../../docs/01-requisitos/regras-de-negocio.md#rn19);
  - TPM e cota: [RN30](../../docs/01-requisitos/regras-de-negocio.md#rn30) a [RN39](../../docs/01-requisitos/regras-de-negocio.md#rn39);
  - paginação: [RN40](../../docs/01-requisitos/regras-de-negocio.md#rn40) a [RN46](../../docs/01-requisitos/regras-de-negocio.md#rn46);
  - base de transações: [RN47](../../docs/01-requisitos/regras-de-negocio.md#rn47);
  - envio: [RN62](../../docs/01-requisitos/regras-de-negocio.md#rn62) e [RN65](../../docs/01-requisitos/regras-de-negocio.md#rn65);
  - pseudônimo: [RN71](../../docs/01-requisitos/regras-de-negocio.md#rn71);
  - versões: [RN92](../../docs/01-requisitos/regras-de-negocio.md#rn92).
- **Requisitos não funcionais:** [RNF04](../../docs/01-requisitos/requisitos.md#rnf04), [RNF06](../../docs/01-requisitos/requisitos.md#rnf06), [RNF07](../../docs/01-requisitos/requisitos.md#rnf07), [RNF08](../../docs/01-requisitos/requisitos.md#rnf08), [RNF11](../../docs/01-requisitos/requisitos.md#rnf11) e [RNF12](../../docs/01-requisitos/requisitos.md#rnf12).
- **ADRs:** [ADR-004](../../docs/05-adr/ADR-004-base-de-transacoes-para-engenharia.md), [ADR-005](../../docs/05-adr/ADR-005-buffer-de-envio.md), [ADR-007](../../docs/05-adr/ADR-007-tpm-e-cota.md) e [ADR-010](../../docs/05-adr/ADR-010-gateway-de-medicao.md). Perguntas abertas: [Q12](../../docs/07-gerenciamento/perguntas.md#q12) e [Q21](../../docs/07-gerenciamento/perguntas.md#q21).
- **Cenários Gherkin:**
  - [cota-e-limites.feature](../../docs/01-requisitos/gherkin/cota-e-limites.feature) e [paginacao.feature](../../docs/01-requisitos/gherkin/paginacao.feature);
  - os cenários `@spec-005` de [agendamento-e-lease.feature](../../docs/01-requisitos/gherkin/agendamento-e-lease.feature), [captura-de-trafego.feature](../../docs/01-requisitos/gherkin/captura-de-trafego.feature), [envio-aos-ingestores.feature](../../docs/01-requisitos/gherkin/envio-aos-ingestores.feature) e [privacidade.feature](../../docs/01-requisitos/gherkin/privacidade.feature).
- **Dependências:**
  - a [spec 002](../002-contrato-e-envio/spec.md): eventos, buffer durável e registro de aceites;
  - a [spec 003](../003-gateway-de-medicao/spec.md): o gateway, que passa a contar a cota dos produtos;
  - a [spec 004](../004-estado-e-agendamento/spec.md): fluxos, agendador e a interface de execução que esta spec implementa.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - O Coletor coleta um fluxo de dados pelo proxy (Priority: P1) 🎯 MVP

Como engenheira de plataforma, quero que cada fluxo vencido de transações, faturas ou pagamentos seja coletado pelo proxy do fornecedor, com a janela certa, e que a data coberta só avance quando todas as páginas chegarem aos dois Validadores ([UC05](../../docs/01-requisitos/casos-de-uso/README.md#uc05), [RN13](../../docs/01-requisitos/regras-de-negocio.md#rn13) a [RN16](../../docs/01-requisitos/regras-de-negocio.md#rn16)).

**Why this priority**: é o tráfego que os Validadores medem. Sem isso, a coleta ativa não existe.

**Independent Test**: um fluxo `transacoes` vencido contra o Simulator, com os ingestores falsos, conferindo a URL chamada, os eventos e a data coberta.

**Acceptance Scenarios**:

1. **Given** um fluxo sem data coberta, **When** o Coletor coleta, **Then** chama `/transactions` dos 12 meses anteriores até hoje, com `fromBookingDate`, `toBookingDate` e `page-size=1000`.
2. **Given** a data coberta de ontem, **When** o Coletor coleta, **Then** chama `/transactions-current` de ontem até hoje, e o dia coberto entra de novo.
3. **Given** um fluxo `pagamentos`, **When** o Coletor coleta, **Then** chama `/contracts/{contractId}/payments` sem datas nem paginação.
4. **Given** uma coleta de 3 páginas, **When** ela termina, **Then** saem 3 `chamada.capturada` com a origem `coleta` e o mesmo `correlationId`, 3 `resposta.capturada` e um `paginacao.concluida`. Cada requisição leva um `x-fapi-interaction-id` novo.
5. **Given** a página 3 ainda não aceita pelos dois ingestores, **Then** a data coberta não avança. Com o aceite, ela avança para hoje, e o fluxo ganha o próximo vencimento.
6. **Given** uma instância que caiu depois da página 2, **When** o fluxo é coletado de novo, **Then** a coleta recomeça pela página 1 da mesma janela.
7. **Given** a chamada ao proxy, **Then** ela leva o token do proxy no `Authorization`, e nenhum token é gravado nem logado.
8. **Given** uma versão de endpoint desligada para a coleta, **Then** a coleta não usa essa versão, mas o gateway continua capturando as chamadas dos sistemas nela.

---

### User Story 2 - O Coletor consulta a API de Recursos (Priority: P1)

Como engenheira de plataforma, quero que o fluxo `recursos` chame a API de Recursos do consentimento e atualize os fluxos dele, para a coleta saber o que está disponível ([RN11](../../docs/01-requisitos/regras-de-negocio.md#rn11)).

**Why this priority**: sem os recursos, nenhum fluxo de dados nasce.

**Independent Test**: um consentimento novo, com recursos conhecidos no Simulator; o fluxo `recursos` roda, e os fluxos de dados aparecem.

**Acceptance Scenarios**:

1. **Given** o fluxo `recursos` vencido, **When** o Coletor coleta, **Then** chama a API de Recursos pelo proxy, com cota e TPM, pagina e aplica o resultado aos fluxos do consentimento.
2. **Given** um recurso que mudou para `TEMPORARILY_UNAVAILABLE`, **When** o fluxo `recursos` roda de novo, **Then** o fluxo daquele recurso sai da fila.

---

### User Story 3 - O ritmo respeita o TPM da transmissora (Priority: P1)

Como instituição receptora, quero que a coleta nunca passe do TPM de cada endpoint, contando todas as instâncias, para não causar 429 a quem usa o mesmo limite ([RN30](../../docs/01-requisitos/regras-de-negocio.md#rn30) a [RN32](../../docs/01-requisitos/regras-de-negocio.md#rn32), [RN36](../../docs/01-requisitos/regras-de-negocio.md#rn36), [RN38](../../docs/01-requisitos/regras-de-negocio.md#rn38)).

**Why this priority**: passar do TPM prejudica os produtos da instituição.

**Independent Test**: várias instâncias contra o mesmo contador, contando as fichas por minuto e por transmissora × endpoint.

**Acceptance Scenarios**:

1. **Given** um endpoint com TPM 1000 e a fração de 90%, **When** o Coletor chama no mesmo minuto, **Then** para em 900 chamadas, somando as instâncias.
2. **Given** `/accounts` no máximo do minuto, **When** o Coletor quer chamar `/accounts/{accountId}`, **Then** a chamada tem ficha.
3. **Given** uma coleta de 3 páginas com uma repetição, **Then** são pedidas 4 fichas.
4. **Given** o máximo às 10h25m59s, **When** o Coletor tenta às 10h26m00s, **Then** tem ficha.
5. **Given** a classe alta e o QCA de 2 milhões, **Then** o TPM é 5000, pelas faixas oficiais.
6. **Given** um 429 com `Retry-After` 30 (ou sem ele), **Then** a coleta espera 30 s (ou 60 s) e repete, sem contar falha.
7. **Given** um 529, **Then** a coleta termina com o desfecho `falha_transitoria`, e o ritmo naquela transmissora cai pelo tempo configurado.

---

### User Story 4 - A cota da instituição é respeitada, com os produtos primeiro (Priority: P1)

Como instituição receptora, quero que a coleta use no máximo 20% da cota mensal e pare quando o total chegar a 70%, somando o que os produtos consomem pelo gateway, para os produtos nunca receberem 423 por causa da coleta ([RN33](../../docs/01-requisitos/regras-de-negocio.md#rn33) a [RN35](../../docs/01-requisitos/regras-de-negocio.md#rn35), [RN37](../../docs/01-requisitos/regras-de-negocio.md#rn37), [RN17](../../docs/01-requisitos/regras-de-negocio.md#rn17)).

**Why this priority**: a cota é da instituição, e um 423 diante do cliente é o pior desfecho.

**Independent Test**: um endpoint com cota 30, a coleta e os produtos consumindo, conferindo quando a coleta deixa de chamar.

**Acceptance Scenarios**:

1. **Given** a cota 30 e 6 respostas 2XX da coleta no mês para o objeto e o cliente, **When** o fluxo vence, **Then** o Coletor não chama, e o fluxo volta no início do mês seguinte.
2. **Given** 2 respostas da coleta e 19 dos produtos, **When** o fluxo vence, **Then** o Coletor não chama.
3. **Given** a primeira página respondeu 200, **Then** o consumo soma 1; com 429 ou 500, soma 0, e a reserva é devolvida.
4. **Given** uma consulta de 5 páginas, **Then** o consumo soma 1.
5. **Given** 10 respostas 2XX de um app pelo gateway em `/accounts/{accountId}/balances` para a conta de Mariana, **When** o Coletor calcula a cota desse endpoint, objeto e cliente, **Then** soma as 10 ao consumo total.
6. **Given** um 423 em 2026-11-22, **Then** o fluxo volta no início de dezembro, sem contar falha.
7. **Given** um endpoint com cota mensal de 8, **When** o engenheiro configura a periodicidade diária, **Then** a configuração é recusada.

---

### User Story 5 - A paginação segue a regra oficial (Priority: P1)

Como instituição receptora, quero buscar todas as páginas pelo `links.next` oficial, sem gastar cota a mais e sem guardar a paginação inteira em memória ([UC06](../../docs/01-requisitos/casos-de-uso/README.md#uc06), [RN40](../../docs/01-requisitos/regras-de-negocio.md#rn40) a [RN46](../../docs/01-requisitos/regras-de-negocio.md#rn46)).

**Why this priority**: a paginação completa é o que o Validador MQD confere.

**Independent Test**: paginações do Simulator com tamanhos, falhas e chaves recusadas, conferindo as URLs e os eventos.

**Acceptance Scenarios**:

1. **Given** um `links.next` com a `pagination-key` k1, **When** o Coletor busca a página seguinte, **Then** chama exatamente essa URL.
2. **Given** um banco que entrega no máximo 500 por página, **Then** o Coletor aceita páginas de 500.
3. **Given** uma paginação que passa do teto de 50 minutos, **Then** o Coletor a encerra, e a próxima coleta começa pela página 1.
4. **Given** um 422 `PAGINATION_KEY_EXPIRED` na página 4, **Then** a coleta termina com `paginacao_recusada`, sem repetir a página, e o `chamada.capturada` do 422 é entregue.
5. **Given** a página 2 com 500 nas duas primeiras tentativas, **Then** a terceira segue. Com timeout nas 4 tentativas, a paginação termina.
6. **Given** uma página repetida 2 vezes, **Then** a cota continua 1, e cada repetição pediu ficha de TPM.
7. **Given** a página 1 de 10, **When** ela chega, **Then** o `resposta.capturada` dela vai para o buffer antes de a página 2 ser pedida.
8. **Given** um endpoint sem `meta.totalRecords` no contrato, **Then** o `paginacao.concluida` sai sem o total declarado. Uma paginação encerrada antes do fim não emite o resumo.

---

### User Story 6 - A base de transações guarda o que foi coletado (Priority: P2)

Como analista de engenharia, quero consultar as transações, faturas e pagamentos coletados, só com o pseudônimo do cliente, com a retenção aplicada ([UC15](../../docs/01-requisitos/casos-de-uso/README.md#uc15), [RN47](../../docs/01-requisitos/regras-de-negocio.md#rn47)).

**Why this priority**: serve à análise; os Validadores não dependem dela, e em produção ela fica desligada até o jurídico.

**Independent Test**: uma coleta com a base ligada, consultando a base depois.

**Acceptance Scenarios**:

1. **Given** a base ligada, **When** a página 1 chega, **Then** os registros dela vão para a base com o pseudônimo do cliente, a transmissora, a família, o fluxo e o mês.
2. **Given** a base desligada, **Then** nada é gravado, e a coleta segue igual.
3. **Given** uma falha na gravação, **Then** ela é contada e alertada, e a coleta segue.
4. **Given** o prazo de retenção passado para um mês, **Then** a partição daquele mês é apagada.

---

### Edge Cases

- **Token do proxy vencido no meio de uma paginação:** o Coletor renova antes de vencer. Com um 401 do proxy, ele pede um token novo uma vez e repete a mesma página.
- **Timeout de 15 s:** a chamada termina com o desfecho `timeout` e é capturada com o status 408 ([RN39](../../docs/01-requisitos/regras-de-negocio.md#rn39), [RN06a](../../docs/01-requisitos/regras-de-negocio.md#rn06a)).
- **Desistência do envio:** se um evento da paginação passar do prazo de envio sem aceite, a data coberta não avança, e a coleta termina com falha ([RN63](../../docs/01-requisitos/regras-de-negocio.md#rn63)).
- **Lease perdido no meio:** a coleta para sem avançar a data coberta. A reserva de cota sem 2XX é devolvida.
- **Mês da cota:** o mês é o civil, no fuso de Brasília, até a [PA02](../../docs/01-requisitos/regras-de-negocio.md#pa02) ser conferida.
- **Contagem dos produtos perdida:** uma contagem do gateway que falha é contada e alertada, e não para nada ([ADR-007](../../docs/05-adr/ADR-007-tpm-e-cota.md)).
- **Identificador provisório:** uma transação que muda de identificador entre coletas não é erro; o Coletor entrega o que veio ([RN15](../../docs/01-requisitos/regras-de-negocio.md#rn15)).

## Requirements *(mandatory)*

### Functional Requirements

**Execução**

- **FR-001**: O Coletor MUST implementar a execução de fluxo da spec 004 e chamar as transmissoras só pelo proxy do fornecedor, no formato `{proxy}/{consentId}/{rota do Open Finance}` ([ADR-010](../../docs/05-adr/ADR-010-gateway-de-medicao.md)).
- **FR-002**: Cada chamada MUST levar o token do proxy no `Authorization`. O token é um só para todos os consentimentos, reutilizado até perto de vencer, renovado pelo refresh e mantido só em memória. Com 401 do proxy, o Coletor MUST pedir um token novo uma vez e repetir. A obtenção do token MUST ficar atrás de uma interface ([RN19](../../docs/01-requisitos/regras-de-negocio.md#rn19), [Q21](../../docs/07-gerenciamento/perguntas.md#q21)).
- **FR-003**: A janela MUST sair da data coberta: sem data coberta, `/transactions` dos 12 meses anteriores; com a data coberta nos últimos 7 dias, `/transactions-current` dela até hoje; mais antiga, `/transactions` só do trecho que falta. O dia coberto entra de novo. Os nomes dos filtros e os limites MUST ser os do contrato oficial de cada família ([RN13](../../docs/01-requisitos/regras-de-negocio.md#rn13) a [RN15](../../docs/01-requisitos/regras-de-negocio.md#rn15)).
- **FR-004**: O fluxo `recursos` MUST chamar a API de Recursos do consentimento, paginar e aplicar o resultado pelo passo da spec 004 ([RN11](../../docs/01-requisitos/regras-de-negocio.md#rn11)).
- **FR-005**: Cada requisição MUST levar um `x-fapi-interaction-id` novo, UUID, e ser capturada com a origem `coleta`. As páginas de uma consulta MUST compartilhar o `correlationId` ([RN05a](../../docs/01-requisitos/regras-de-negocio.md#rn05a), [RN10](../../docs/01-requisitos/regras-de-negocio.md#rn10)).
- **FR-006**: A data coberta MUST avançar só quando todas as páginas e o resumo da coleta forem aceitos pelos dois ingestores. Uma coleta interrompida MUST recomeçar da primeira página da mesma janela ([RN16](../../docs/01-requisitos/regras-de-negocio.md#rn16), [RN62](../../docs/01-requisitos/regras-de-negocio.md#rn62)).
- **FR-007**: A execução MUST devolver um desfecho: `sucesso`, `sem_cota`, `limite_mensal` (423), `aguardando_retry` (429), `falha_transitoria`, `timeout`, `paginacao_recusada`, `nao_autorizado` ou `falha_no_envio`. Cada desfecho MUST marcar o próximo vencimento pela regra dele:
  - `sucesso`: a periodicidade do fluxo;
  - `sem_cota` e `limite_mensal`: o início do mês seguinte;
  - `aguardando_retry`: o `Retry-After` (sem ele, 60 s);
  - `falha_transitoria`, `timeout`, `paginacao_recusada`, `nao_autorizado` e `falha_no_envio`: 5 minutos, o primeiro passo do backoff da [RN50](../../docs/01-requisitos/regras-de-negocio.md#rn50), até a spec 006 trazer a contagem de falhas, o backoff completo e a quarentena.
- **FR-008**: Uma versão de endpoint desligada para a coleta por configuração MUST NOT ser usada pela coleta. A captura do gateway não muda ([RN92](../../docs/01-requisitos/regras-de-negocio.md#rn92)).

**TPM**

- **FR-009**: Antes de **cada** requisição, inclusive páginas seguintes e repetições, o Coletor MUST pegar uma ficha do contador compartilhado por transmissora × endpoint, no minuto cheio, com a fração configurável do TPM (padrão 90%) ([RN30](../../docs/01-requisitos/regras-de-negocio.md#rn30), [RN32](../../docs/01-requisitos/regras-de-negocio.md#rn32), [ADR-007](../../docs/05-adr/ADR-007-tpm-e-cota.md)).
- **FR-010**: O TPM MUST seguir a classe do endpoint no catálogo: baixa 1000, média 1500, média-alta 2000. Na alta, ele vem das faixas oficiais pelo QCA, contado na base de consentimentos da instituição com a transmissora ([RN31](../../docs/01-requisitos/regras-de-negocio.md#rn31)).
- **FR-011**: Um 429 MUST esperar o `Retry-After` (sem ele, 60 s) e repetir, sem contar falha. Um 529 MUST reduzir o ritmo naquela transmissora por um tempo configurável ([RN36](../../docs/01-requisitos/regras-de-negocio.md#rn36), [RN38](../../docs/01-requisitos/regras-de-negocio.md#rn38)).
- **FR-012**: O Coletor MUST esperar até 15 s por resposta. Sem resposta, encerra a chamada, captura com o status 408 e termina com `timeout` ([RN39](../../docs/01-requisitos/regras-de-negocio.md#rn39)).

**Cota**

- **FR-013**: Antes da primeira página, o Coletor MUST reservar a cota por transmissora × endpoint × objeto × cliente × mês, num contador compartilhado. A reserva MUST respeitar os dois tetos configuráveis: a coleta no máximo em 20% da cota mensal, contando as repetições, e o total da instituição (coleta e produtos) no máximo em 70%. Sem cota, o fluxo volta no início do mês seguinte ([RN33](../../docs/01-requisitos/regras-de-negocio.md#rn33), [RN34](../../docs/01-requisitos/regras-de-negocio.md#rn34)).
- **FR-014**: Só a resposta 2XX da primeira página MUST contar. Uma reserva que não terminou em 2XX MUST ser devolvida. As páginas seguintes MUST NOT contar.
- **FR-015**: O gateway MUST contar, em segundo plano, as respostas 2XX dos produtos em endpoints com limite operacional, por transmissora × endpoint × objeto × cliente × mês, e somar ao consumo total. Uma contagem perdida é contada e alertada e não para nada ([RN35](../../docs/01-requisitos/regras-de-negocio.md#rn35), [ADR-007](../../docs/05-adr/ADR-007-tpm-e-cota.md)).
- **FR-016**: Um 423 MUST levar o fluxo ao início do mês seguinte, sem contar falha. O mês é o civil, no fuso de Brasília ([RN37](../../docs/01-requisitos/regras-de-negocio.md#rn37)).
- **FR-017**: A configuração de fluxos MUST recusar uma periodicidade que agende, no mês, mais chamadas que os 20% da cota mensal do endpoint do fluxo ([RN17](../../docs/01-requisitos/regras-de-negocio.md#rn17)).

**Paginação**

- **FR-018**: O Coletor MUST pedir `page-size=1000`, aceitar o tamanho que vier e seguir o `links.next` exatamente como veio, até não haver `next` ([RN40](../../docs/01-requisitos/regras-de-negocio.md#rn40), [RN41](../../docs/01-requisitos/regras-de-negocio.md#rn41)).
- **FR-019**: Uma paginação que passe do teto configurável (padrão 50 minutos) MUST ser encerrada e recomeçada depois, da primeira página ([RN42](../../docs/01-requisitos/regras-de-negocio.md#rn42)).
- **FR-020**: Um 422 de chave de paginação MUST encerrar com `paginacao_recusada`, sem repetir ([RN43](../../docs/01-requisitos/regras-de-negocio.md#rn43)).
- **FR-021**: Uma página com 5xx, timeout ou erro de rede MUST ser repetida na mesma URL até 3 vezes, com espera crescente. A repetição pede ficha de TPM e não reserva cota ([RN44](../../docs/01-requisitos/regras-de-negocio.md#rn44)).
- **FR-022**: Cada página MUST ir ao buffer durável assim que chega, antes de pedir a seguinte. A paginação inteira MUST NOT ficar em memória. Ao fim de uma paginação completa, sai o `paginacao.concluida`; uma paginação encerrada antes do fim não emite o resumo ([RN45](../../docs/01-requisitos/regras-de-negocio.md#rn45), [RN46](../../docs/01-requisitos/regras-de-negocio.md#rn46), [RNF07](../../docs/01-requisitos/requisitos.md#rnf07)).

**Base de transações**

- **FR-023**: Com a base ligada por configuração, os registros de cada página MUST ser gravados com o pseudônimo do cliente, a transmissora, a família, o fluxo, o recurso e o mês, nunca com documento ou conta em claro. A tabela MUST ser particionada por mês, com TTL configurável (padrão 90 dias). Uma falha na gravação MUST ser contada e alertada sem segurar a coleta. Em produção, a base fica desligada até o jurídico ([RN47](../../docs/01-requisitos/regras-de-negocio.md#rn47), [Q12](../../docs/07-gerenciamento/perguntas.md#q12)).

**Operação e testes**

- **FR-024**: A coleta MUST gerar métricas: coletas por desfecho, requisições por status, fichas de TPM esperadas, reservas de cota aceitas e recusadas por teto, consumo dos produtos contado e perdido, páginas e gravações na base de transações ([RNF05](../../docs/01-requisitos/requisitos.md#rnf05)).
- **FR-025**: No ambiente local, o `docker compose` MUST usar o Simulator como proxy da coleta e do gateway, com o ClickHouse para a base de transações. O Simulator responde como os bancos, e o token do proxy é fixo ([RNF11](../../docs/01-requisitos/requisitos.md#rnf11)).
- **FR-026**: Os cenários de `cota-e-limites.feature` e `paginacao.feature` e os `@spec-005` das outras features MUST rodar no CI, sem a tag.

### Key Entities

- **Execução de um fluxo:** o fluxo pego, a janela, o `correlationId`, as páginas, o desfecho e o próximo vencimento.
- **Janela:** endpoint, data inicial e final e os nomes oficiais dos filtros.
- **Data coberta:** até onde o fluxo foi coletado com aceite; é guardada no fluxo.
- **Token do proxy:** um por instância, em memória, com a validade.
- **Ficha de TPM:** por transmissora × endpoint × minuto.
- **Reserva de cota:** por transmissora × endpoint × objeto × cliente × mês, com a parte da coleta e a dos produtos.
- **Registro da base de transações:** o item de `data[]` com o pseudônimo, a transmissora, a família, o fluxo, o recurso, o mês e o `correlationId`.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Com 3 instâncias e o TPM de 1000 a 90%, nenhum minuto passa de 900 requisições por transmissora × endpoint.
- **SC-002**: Em nenhum mês a coleta passa de 20% da cota de um endpoint, objeto e cliente, nem chama com o total da instituição em 70% ou mais.
- **SC-003**: 100% das coletas completas avançam a data coberta só depois do aceite dos dois ingestores, e 100% das interrompidas recomeçam da página 1.
- **SC-004**: Numa paginação de 100 páginas, a memória da instância não cresce com o número de páginas.
- **SC-005**: Um teste que percorre os eventos, a base de transações, o MongoDB, o Redis e os logs depois de uma coleta encontra 0 documentos, contas ou tokens em claro.
- **SC-006**: Contra o Simulator, uma coleta de transações com 3 páginas termina, do claim ao avanço da data coberta, em até 30 s no ambiente local.

## Assumptions

- O proxy do Simulator aceita qualquer `Bearer` e põe o token do consentimento; um emissor de token falso cobre a renovação e o 401 nos testes. A obtenção real depende da [Q21](../../docs/07-gerenciamento/perguntas.md#q21).
- O merge do branch do Simulator com o formato do proxy e a lista de consentimentos é pré-requisito do ambiente local e dos testes contra o Simulator. Os testes de CI usam o proxy falso da spec 003, que ganha as respostas dos bancos necessárias.
- A cota mensal e a classe de cada endpoint vêm do catálogo da spec 001. O mês da cota é o civil de Brasília até a [PA02](../../docs/01-requisitos/regras-de-negocio.md#pa02).
- A contagem de falhas, o backoff, a quarentena e a reativação são da spec 006. Aqui, cada desfecho só marca o próximo vencimento.
- A configuração de versões desligadas para a coleta vem da configuração do Coletor, relida em até 30 s; a mudança pela API de operação, com histórico, é da spec 008.
- A base de transações usa o ClickHouse da [ADR-004](../../docs/05-adr/ADR-004-base-de-transacoes-para-engenharia.md); o acesso restrito do time de engenharia é configuração de infraestrutura.
