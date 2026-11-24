# Feature Specification: Fundação e catálogo

**Feature Branch**: `001-fundacao-e-catalogo`

**Created**: 2026-11-24

**Status**: Draft

**Input**: User description: "Fundação e catálogo: solução .NET 10, docker compose local com MongoDB, Redis, ClickHouse e Redpanda, CI com cobertura, catálogo de endpoints das specs oficiais fixadas por commit e teste da tabela oficial. Usar docs/. Nome curto: fundacao-e-catalogo"

**Origem em `docs/`**: [UC11](../../docs/01-requisitos/casos-de-uso/README.md#uc11), [RN04](../../docs/01-requisitos/regras-de-negocio.md#rn04), [RN90](../../docs/01-requisitos/regras-de-negocio.md#rn90), [RN91](../../docs/01-requisitos/regras-de-negocio.md#rn91), [RNF09](../../docs/01-requisitos/requisitos.md#rnf09), [RNF10](../../docs/01-requisitos/requisitos.md#rnf10), [RNF11](../../docs/01-requisitos/requisitos.md#rnf11), [RNF13](../../docs/01-requisitos/requisitos.md#rnf13), [PR01](../../docs/00-visao-geral/premissas.md#pr01), [ADR-002](../../docs/05-adr/ADR-002-stack-e-execucao-local.md), [ADR-003](../../docs/05-adr/ADR-003-captura-por-biblioteca.md), [ADR-008](../../docs/05-adr/ADR-008-catalogo-das-specs.md), [F02](../../docs/00-visao-geral/referencias.md#f02), [F12](../../docs/00-visao-geral/referencias.md#f12), [estratégia de testes](../../docs/06-testes/estrategia-de-testes.md), [confronto com a POC](../../docs/01-requisitos/confronto-com-a-poc.md). Cenários Gherkin: [catalogo.feature](../../docs/01-requisitos/gherkin/catalogo.feature) (RN04, RN90, RN91 e UC11), que roda no CI desde esta spec.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Catálogo das APIs a partir das specs fixadas (Priority: P1)

Como engenheiro, quero que o Coletor conheça as operações Open Finance (consentimento, recursos e dados) lendo as specs oficiais de `open-finance-specs` no mesmo commit fixado pelo Simulator, sem nenhuma rota escrita à mão ([RN90](../../docs/01-requisitos/regras-de-negocio.md#rn90), [ADR-008](../../docs/05-adr/ADR-008-catalogo-das-specs.md)).

**Why this priority**: a captura (spec 003), a coleta (spec 005) e o limite por endpoint dependem do catálogo. Na POC o cadastro era manual e errava a classe de 25 dos 69 endpoints de dados.

**Independent Test**: carregar o catálogo no commit fixado e conferir que toda operação das specs fixadas aparece com API, versão, método e template de caminho.

**Acceptance Scenarios**:

1. **Given** o arquivo de travamento aponta para o commit fixado e os hashes conferem, **When** o catálogo é carregado, **Then** toda operação das specs fixadas está presente, com API, família, versão, método e template de caminho.
2. **Given** o catálogo empacotado, **When** é carregado sem acesso à rede, **Then** traz as mesmas operações, porque as specs vão dentro do pacote.
3. **Given** o mesmo commit fixado no Simulator e no Coletor, **When** os dois catálogos são comparados, **Then** listam as mesmas operações.

---

### User Story 2 - Identificar o endpoint de uma chamada (Priority: P1)

Como biblioteca de captura, quero transformar a URL real de uma chamada no template oficial, com versão, família, grupo e classe, e marcar como desconhecida a URL fora do catálogo, para que o Validador PCM e o Validador MQD recebam o endpoint oficial e nunca a URL com identificadores ([RN04](../../docs/01-requisitos/regras-de-negocio.md#rn04)).

**Why this priority**: é o uso principal do catálogo e a primeira coisa que a captura faz com cada chamada.

**Independent Test**: passar uma lista de URLs reais (com identificadores, query string e prefixo de servidor) e conferir o template devolvido para cada uma.

**Acceptance Scenarios**:

1. **Given** a chamada `GET https://{servidor}/open-banking/accounts/v2/accounts/abc-123/transactions?page=2`, **When** o endpoint é identificado, **Then** o resultado é o template `/open-banking/accounts/v2/accounts/{accountId}/transactions`, a versão vem da URL, e família, grupo e classe vêm do catálogo.
2. **Given** uma URL fora do catálogo, **When** o endpoint é identificado, **Then** o resultado tem endpoint vazio e `unknownEndpoint = true`, sem erro.
3. **Given** caminhos iguais em APIs diferentes (`/accounts` em Contas e em Cartão de Crédito), **When** o endpoint é identificado, **Then** cada um resolve para a sua própria API e classe.
4. **Given** um caminho fixo e um com parâmetro que casam a mesma URL (por exemplo, `/transactions-current` e `/{id}`), **When** o endpoint é identificado, **Then** vence o caminho fixo.

---

### User Story 3 - Tabela oficial de frequência e limites por endpoint (Priority: P1)

Como engenheiro, quero que cada endpoint do catálogo traga classe de frequência, TPM, limite operacional mensal, SLA e timeout da [tabela oficial](../../docs/00-visao-geral/referencias.md#f02), e que um teste no CI quebre se algum valor divergir ([RN91](../../docs/01-requisitos/regras-de-negocio.md#rn91)).

**Why this priority**: o TPM por endpoint (spec 005), a cota e o timeout de 15 s dependem desses valores. A POC usava 30 s de timeout e TPM por classe ([confronto com a POC](../../docs/01-requisitos/confronto-com-a-poc.md)).

**Independent Test**: rodar o teste da tabela; alterar um valor de propósito e conferir que falha nomeando endpoint e campo.

**Acceptance Scenarios**:

1. **Given** o arquivo da tabela oficial, **When** o teste roda, **Then** confere classe, TPM, limite mensal e SLA de cada endpoint, e o timeout comum de 15 s.
2. **Given** um endpoint com valor diferente da tabela, **When** o teste roda, **Then** falha e aponta o endpoint e o campo.
3. **Given** uma operação do catálogo sem linha na tabela, ou uma linha sem operação, **When** o CI roda, **Then** o build falha e nomeia a operação, salvo se ela estiver na lista de exclusões com motivo.
4. **Given** um endpoint com TPM "Faixa QCA", **When** o catálogo é consultado, **Then** ele vem marcado como dependente dos consentimentos ativos; o cálculo fica para a spec 005.

---

### User Story 4 - Atualizar a versão das specs com conferência no CI (Priority: P2)

Como engenheiro, quero trocar o commit fixado num PR e ver o CI conferir os hashes e listar as operações novas, alteradas e removidas ([UC11](../../docs/01-requisitos/casos-de-uso/README.md#uc11)).

**Why this priority**: fixar por commit só é seguro se a troca for revisável; mas a primeira entrega já roda com o commit inicial.

**Independent Test**: abrir um PR que muda o commit e conferir o relatório; adulterar um hash e conferir que o build falha.

**Acceptance Scenarios**:

1. **Given** um PR que muda o commit e os hashes conferem, **When** o CI roda, **Then** mostra as operações novas, alteradas e removidas.
2. **Given** um arquivo de spec com SHA-256 diferente do registrado, ou faltando, ou sobrando, **When** o CI roda, **Then** o build falha e nomeia o arquivo.

---

### User Story 5 - Fundação: solução, execução local e portões de CI (Priority: P2)

Como engenheiro, quero a solução com os projetos do Coletor (biblioteca de captura, componente de pseudônimo, serviço da coleta ativa e API de operação), as dependências subindo com um comando e um CI que bloqueia o merge quando algo falha ([RNF10](../../docs/01-requisitos/requisitos.md#rnf10), [RNF11](../../docs/01-requisitos/requisitos.md#rnf11), [ADR-002](../../docs/05-adr/ADR-002-stack-e-execucao-local.md)).

**Why this priority**: é a base das histórias acima e das specs seguintes, mas sozinha não entrega comportamento.

**Independent Test**: clonar numa máquina limpa, subir o ambiente com um comando, rodar os testes de integração e abrir um PR que derruba a cobertura do domínio.

**Acceptance Scenarios**:

1. **Given** uma máquina com o ambiente de contêineres, **When** o engenheiro sobe o ambiente com um comando, **Then** o log durável, a base analítica, a base de estado e o contador compartilhado ficam no ar e saudáveis.
2. **Given** um PR com cobertura do domínio abaixo de 100% ou total abaixo de 80%, **When** o CI roda, **Then** o merge é bloqueado.
3. **Given** um teste de integração e nenhuma infraestrutura disponível, **When** o CI roda, **Then** o teste falha em vez de ser pulado em silêncio.
4. **Given** um projeto que usa por dentro outro projeto sem passar pela fronteira pública, **When** o CI roda, **Then** a análise aponta a violação.
5. **Given** o serviço da coleta e a API de operação no ar, **When** se consulta `/saude/vivo` e `/saude/pronto`, **Then** respondem com o estado das dependências.

---

### Edge Cases

- **Arquivo de travamento ausente ou malformado:** o build falha antes de empacotar, nomeando o problema.
- **Commit inexistente no repositório de specs:** o build falha; nada é empacotado.
- **URL com barra final, maiúsculas no host, query string ou fragmento:** são ignorados na identificação; o caminho é comparado como na spec.
- **URL com prefixo de servidor antes de `/open-banking`:** o prefixo é ignorado.
- **Versão na URL que não existe no catálogo** (por exemplo, `v9`): tratada como endpoint desconhecido.
- **Mesmo caminho em várias famílias de crédito** (`/contracts`): cada família resolve pela sua API.
- **Operação fora do escopo da primeira versão** (pagamentos): os contratos nem entram no arquivo de travamento. A lista de exclusões, com motivo, serve para uma operação travada que não tem linha na tabela oficial.

## Requirements *(mandatory)*

### Functional Requirements

**Catálogo de specs**

- **FR-001**: O sistema MUST ler as specs oficiais de `open-finance-specs` no commit registrado num arquivo de travamento, começando pelo mesmo commit do Simulator (`7bdb9c1a6c4c265d7aabcdbc662f94c61718135e`) ([RN90](../../docs/01-requisitos/regras-de-negocio.md#rn90)).
- **FR-002**: O build MUST conferir o SHA-256 de cada arquivo de spec e falhar, nomeando o arquivo, se algum divergir, faltar ou sobrar.
- **FR-003**: O catálogo MUST ir embutido no pacote da biblioteca de captura, para identificar o endpoint no próprio processo e sem rede ([ADR-003](../../docs/05-adr/ADR-003-captura-por-biblioteca.md), [ADR-008](../../docs/05-adr/ADR-008-catalogo-das-specs.md)).
- **FR-004**: O catálogo MUST cobrir consentimento, recursos e as famílias de dados da tabela oficial.
- **FR-005**: O catálogo MUST expor, para cada operação, API, família, grupo, versão, método e template de caminho.
- **FR-006**: O CI MUST, num PR que troca o commit, listar as operações novas, alteradas e removidas ([UC11](../../docs/01-requisitos/casos-de-uso/README.md#uc11)).

**Identificação do endpoint**

- **FR-007**: O sistema MUST transformar método e URL real no template da spec oficial, com versão, família, grupo e classe, nunca usando a URL real como endpoint ([RN04](../../docs/01-requisitos/regras-de-negocio.md#rn04)).
- **FR-008**: URL fora do catálogo MUST resultar em endpoint vazio e `unknownEndpoint = true`, sem exceção.
- **FR-009**: Quando um caminho fixo e um com parâmetro casam a mesma URL, MUST vencer o fixo.
- **FR-010**: A identificação MUST ser pura (sem rede nem estado) e rápida o bastante para rodar em segundo plano em toda chamada capturada; a meta de desempenho é a de [RNF01](../../docs/01-requisitos/requisitos.md#rnf01), medida na spec 003.

**Tabela oficial**

- **FR-011**: O sistema MUST manter um arquivo versionado com classe de frequência, TPM (valor ou "Faixa QCA"), limite operacional mensal e SLA de cada endpoint, mais o timeout comum de 15 s, copiado da tabela oficial [F02](../../docs/00-visao-geral/referencias.md#f02) com a fonte e a data da captura ([RN91](../../docs/01-requisitos/regras-de-negocio.md#rn91)).
- **FR-012**: O arquivo MUST distinguir endpoints de mesmo caminho em APIs diferentes.
- **FR-013**: Um teste MUST comparar o catálogo com a tabela e falhar no valor divergente, nomeando endpoint e campo.
- **FR-014**: O CI MUST falhar se houver operação sem linha na tabela, ou linha sem operação, salvo operação registrada numa lista de exclusões com motivo.

**Fundação**

- **FR-015**: A solução MUST ter projetos com fronteira explícita: biblioteca de captura (pacote distribuído aos sistemas), componente de pseudônimo (pacote próprio, [ADR-009](../../docs/05-adr/ADR-009-componente-de-pseudonimo.md)), catálogo, serviço da coleta ativa e API de operação. Nesta spec eles nascem vazios, com só o necessário para o catálogo e a saúde.
- **FR-016**: O ambiente local MUST subir com um único comando, com log durável compatível com Kafka, base analítica, base de estado e contador compartilhado ([RNF11](../../docs/01-requisitos/requisitos.md#rnf11), [ADR-002](../../docs/05-adr/ADR-002-stack-e-execucao-local.md)).
- **FR-017**: Os testes de integração MUST usar contêineres descartáveis e falhar, nunca pular, sem infraestrutura.
- **FR-018**: O CI MUST bloquear o merge quando falhar formatação, análise estática, testes, cenários Gherkin, cobertura (100% no domínio e 80% no total), conferência de hashes ou o teste da tabela oficial ([RNF10](../../docs/01-requisitos/requisitos.md#rnf10)).
- **FR-019**: Relógio MUST ser injetável desde a fundação, para que nenhum teste dependa de hora real.
- **FR-020**: O serviço da coleta e a API de operação MUST expor `/saude/vivo` e `/saude/pronto`, e emitir logs, métricas e traces em OpenTelemetry ([RNF09](../../docs/01-requisitos/requisitos.md#rnf09)).
- **FR-021**: Endereços, certificados e credenciais MUST vir de configuração, nunca do código, para que o mesmo código rode em todo ambiente ([RNF13](../../docs/01-requisitos/requisitos.md#rnf13)).

### Key Entities

- **Travamento das specs**: repositório, commit fixado e SHA-256 de cada arquivo usado.
- **Operação do catálogo**: API, família, grupo, versão, método e template de caminho.
- **Classe do endpoint**: API, endpoint, frequência, TPM (valor ou "Faixa QCA"), limite mensal e SLA; mais o timeout comum.
- **Endpoint identificado**: template, versão, família, grupo, classe e `unknownEndpoint`.
- **Exclusão**: operação das specs deixada fora do catálogo, com motivo.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: 100% das operações das specs fixadas no escopo aparecem no catálogo, e 0 rotas são escritas à mão.
- **SC-002**: 100% dos endpoints da tabela oficial têm valores iguais aos da tabela; uma única divergência proposital quebra o CI.
- **SC-003**: Um hash adulterado quebra o build em 100% das tentativas.
- **SC-004**: Numa lista de URLs reais de teste cobrindo todas as operações do catálogo, 100% resolvem para o template certo e 100% das URLs fora do catálogo saem como desconhecidas.
- **SC-005**: O catálogo do Coletor e o do Simulator, no mesmo commit, listam as mesmas operações. Isso é garantido por usarem o mesmo arquivo de travamento e a mesma tabela oficial, conferidos contra cópias de referência do Simulator.
- **SC-006**: Um engenheiro novo sobe o ambiente local numa máquina limpa com um comando, em menos de 10 minutos.
- **SC-007**: Nenhum PR entra com cobertura abaixo de 100% no domínio ou 80% no total.

## Assumptions

- O repositório `open-finance-specs` é público, e o download não exige token.
- O arquivo da tabela oficial parte do arquivo já conferido pelo Simulator (captura de 30/10/2026 da [F02](../../docs/00-visao-geral/referencias.md#f02)); a fonte fica registrada no próprio arquivo.
- O escopo é o da primeira versão: consentimento, recursos e dados. Os contratos de pagamentos ficam fora do arquivo de travamento ([PR01](../../docs/00-visao-geral/premissas.md#pr01)).
- O cálculo do TPM "Faixa QCA", o balde de fichas e a cota ficam para a spec 005; aqui o catálogo só traz os valores.
- O Simulator no compose do Coletor entra na spec 005, quando a coleta passa a chamar as transmissoras.
- Nada do cadastro manual de endpoints da POC é aproveitado; o que vem da POC entra nas specs 004 a 007 ([confronto com a POC](../../docs/01-requisitos/confronto-com-a-poc.md)).
- Os cenários do catálogo saíram de `captura-de-trafego.feature` para `catalogo.feature`, para rodarem já nesta spec. O cenário do evento com endpoint desconhecido continua em `captura-de-trafego.feature`, para a spec 003.
