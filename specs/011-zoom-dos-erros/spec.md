# Feature Specification: Zoom dos erros da coleta

**Feature Branch**: `011-zoom-dos-erros` (commit direto na `main` local)

**Created**: 2026-12-03

**Status**: Implementada

**Input**: Pedido do back-office (C-12): o analista não acha os erros da coleta pela tela de saúde. O cartão "Coletas na última hora" mostra "13.890 · 10.227 deram certo · 3.663 com erro", todos os bancos aparecem em "Atenção" e a agenda parece normal, porque os fluxos com 500 seguem reagendados pelo backoff e só entram em quarentena na 5ª falha. Nome curto: zoom-dos-erros.

**Origem em `docs/`**:
- **Pedido:** C-12 do back-office (spec 013 de lá), para a tela T35 "Erros da coleta" do portal.
- **Regras:** [RN44](../../docs/01-requisitos/regras-de-negocio.md#rn44), [RN46a](../../docs/01-requisitos/regras-de-negocio.md#rn46a), [RN50](../../docs/01-requisitos/regras-de-negocio.md#rn50), [RN51](../../docs/01-requisitos/regras-de-negocio.md#rn51), [RN53](../../docs/01-requisitos/regras-de-negocio.md#rn53) e as regras novas [RN46b](../../docs/01-requisitos/regras-de-negocio.md#rn46b), [RN95](../../docs/01-requisitos/regras-de-negocio.md#rn95) e [RN96](../../docs/01-requisitos/regras-de-negocio.md#rn96).
- **Oficial:** [F07](../../docs/00-visao-geral/referencias.md#f07), Orientações da API de Recursos: o 202 com o corpo vazio enquanto a lista é preparada, até 5 minutos depois da criação do consentimento, o 504 depois disso e o retry exponencial recomendado à receptora.
- **Contrato:** [API de operação](../../docs/01-requisitos/api-de-operacao.md#zoom-dos-erros) e [OpenAPI 3.1](../../openapi/coletor-operacao.yaml), da 0.6.0 para a 0.7.0.
- **Cenários Gherkin:** [api-de-operacao.feature](../../docs/01-requisitos/gherkin/api-de-operacao.feature) e [falhas-e-quarentena.feature](../../docs/01-requisitos/gherkin/falhas-e-quarentena.feature).

## Clarifications

### Session 2026-12-03

- Q: O 202 da API de Recursos está certo como falha transitória? → A: não. A orientação oficial (F07) diz que o 202 com o corpo vazio é o estado de preparação da lista, permitido por até 5 minutos depois da criação do consentimento, e que a receptora repete com espera crescente; o erro vem depois, como 504. O Coletor contava o 202 como falha (RN46a), e isso inflava a taxa de erro: no ambiente local, 415 fluxos de recursos com 202 em seis bancos davam ao Banco Delta 51% de erro. A correção é o desfecho `em_preparacao` (RN46b). Fora do prazo, o 202 é desvio da transmissora e continua contando falha. O Simulador está certo: responde 202 durante a preparação e 504 depois (RN103 dele).
- Q: O que guardar da chamada que falhou? → A: decisão do usuário: a URL, o status, os identificadores, os `errors[].code` e o corpo só quando é o envelope de erro oficial, até 4 KB (RN96).
- Q: Onde guardar? → A: decisão do usuário: o que é volume vai para o ClickHouse, e o MongoDB fica só com o estado transacional. Isso vale também para a série por código e por hora. A primeira versão desta spec guardava a chamada no documento do fluxo e as contagens em hashes do Redis; as duas saíram. Fica uma tabela irmã da base de transações, `execucoes`, uma linha por coleta, com a chamada nas sem sucesso, TTL de 30 dias e a mesma chave de ligar e desligar da base ([ADR-012](../../docs/05-adr/ADR-012-execucoes-da-coleta-no-clickhouse.md)). O fluxo guarda só `ultimaFalhaEm`. A captura que vai aos Validadores foi conferida: o `chamada.capturada` leva o status, mas nunca o corpo nem a consulta, e o corpo do erro não vai a nenhum Validador.
- Q: E onde a base está desligada? → A: as rotas do zoom e da última falha respondem 503, e a tela diz que o dado não está disponível neste ambiente, como a leitura dos registros (RN47a).
- Q: A janela de 1 hora é a da saúde? → A: sim: os últimos 60 minutos. O "com erro" da saúde vem das contagens por minuto do Redis, e o zoom, da tabela de execuções; os dois contam as mesmas coletas.
- Q: Quem é "afetado"? → A: os fluxos que estão agora com aquele último desfecho e código, lidos na hora do MongoDB. As ocorrências contam coletas; os afetados contam fluxos.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - O analista vê os erros por código e endpoint (Priority: P1) 🎯 MVP

Como engenharia, quero ver as coletas sem sucesso da última hora por banco, endpoint e código, em ordem de impacto, com uma frase que explica o motivo e a regra, para saber o que está quebrando sem abrir o banco de dados.

**Independent Test**: com 140 coletas com 500 e 60 com sucesso nas transações da conta do Banco Delta, e 30 com 202 em preparação nos recursos, o resumo traz o 500 primeiro, com 140 ocorrências, 200 coletas no endpoint, os fluxos afetados e a regra RN50; o 202 vem sem contar falha, com a RN46b; os totais trazem 230 coletas e 140 com falha.

**Acceptance Scenarios**:

1. **Given** as contagens acima, **When** o BFF lê `GET /api/v1/erros` do Banco Delta, **Then** os itens vêm por ocorrências decrescentes, com o nome cadastrado, o endpoint, o desfecho, o código, `contaFalha`, `coletasDoEndpoint`, `fluxosAfetados`, `ultimaEm`, `aindaAcontecendo`, `explicacao` e `regra`.
2. **Then** `totais.comFalha` usa a mesma regra do "com erro" da saúde: só os desfechos que contam falha.
3. **When** `horas` vem fora de 1 a 48, **Then** 422 com o campo `horas`.

### User Story 2 - O analista vê a evolução do erro por hora (Priority: P1)

Como engenharia, quero ver um erro hora a hora, com o começo do problema marcado e se ele ainda está acontecendo.

**Acceptance Scenarios**:

1. **When** o BFF lê `GET /api/v1/erros/evolucao` do 500 do Banco Delta em 3 horas, **Then** vêm 3 linhas, da mais velha para a hora corrente, com as coletas do endpoint, as com falha e as ocorrências do código.
2. **Then** `inicioDoProblema` é a primeira hora da sequência de horas seguidas com ocorrência que termina na mais recente; se ela começa na primeira hora da janela, `comecouAntesDaJanela` vem verdadeiro.
3. **Then** `aindaAcontecendo` diz se houve ocorrência nos últimos 10 minutos.

### User Story 3 - O analista acha os fluxos daquele erro (Priority: P1)

Como engenharia, quero listar os fluxos com um último desfecho e código, e saber quantas falhas faltam para a quarentena.

**Acceptance Scenarios**:

1. **When** o BFF lista `GET /api/v1/fluxos` com `codigo=500` e `comFalha=true`, **Then** vêm só os fluxos com aquele código, cada um com `faltamParaQuarentena`, `ultimoCorrelationId` e `ultimaFalhaEm`.
2. **Then** `faltamParaQuarentena` é `5 − falhasSeguidas` no fluxo ativo cujo último desfecho conta falha, e nulo nos outros.

### User Story 4 - O analista vê a chamada que falhou (Priority: P1)

Como engenharia, quero ver a URL, o status, o corpo do erro e o `correlationId` da chamada que encerrou a última coleta de um fluxo.

**Acceptance Scenarios**:

1. **Given** um fluxo cuja coleta falhou com 500, **Then** o fluxo guarda a última falha com a URL, o status, o `x-fapi-interaction-id`, o `correlationId`, as repetições, os `errors[].code` e o envelope de erro.
2. **When** o BFF lê `GET /api/v1/fluxos/falha?id=`, **Then** vêm o fluxo, a última falha com a frase e a regra, e a chamada.
3. **Given** uma falha depois de uma página com dados (falha no envio), **Then** o corpo não é guardado, com o motivo `fora_do_envelope`.
4. **When** o fluxo não existe, **Then** 404; sem `id`, 400.

### User Story 5 - O 202 em preparação não é falha (Priority: P1)

**Acceptance Scenarios**:

1. **Given** um fluxo de recursos criado há 1 minuto, **When** a transmissora responde 202 sem corpo, **Then** o desfecho é `em_preparacao`, a contagem de falhas não muda e a nova tentativa vem em até 2 minutos.
2. **Given** um fluxo de recursos criado há 10 minutos, **When** a transmissora responde 202, **Then** é `falha_transitoria` com o código `202`, e a falha conta.

### Edge Cases

- **Coleta sem chamada** (sem cota, consentimento inativo, rota desconhecida): a última falha é guardada com `chamada` nula.
- **Fluxo sem falha na tabela** (falhou antes da 0.7.0 ou fora da retenção): `ultimaFalha` nula; o resto do fluxo vem igual.
- **Base de transações desligada** (produção até a Q12): 503 nas três leituras do zoom.
- **Instância nova, sem histórico:** a evolução vem com zeros nas horas sem coleta.
- **Endpoint que muda dentro do mesmo fluxo** (`transactions` e `transactions-current`): são linhas separadas no resumo, porque o template é outro.
- **Corpo do erro acima de 4 KB:** cortado num limite de caractere, com `corpoTruncado` verdadeiro.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: Cada coleta terminada DEVE virar uma linha na tabela de execuções da base de transações, com a transmissora, a família, o fluxo, o endpoint, o desfecho e o código, inclusive o sucesso, só com a base ligada (ADR-012).
- **FR-002**: `GET /api/v1/erros` DEVE responder os desfechos sem sucesso da janela (1 a 48 horas, padrão 1) em ordem de ocorrências, com os totais da janela, e filtrar pela transmissora.
- **FR-003**: Com 1 hora, a janela DEVE ser a mesma da saúde, e `comFalha` DEVE seguir a mesma regra do "com erro".
- **FR-004**: Cada item DEVE trazer uma frase com o motivo e a reação do Coletor e a regra que a decide.
- **FR-005**: `GET /api/v1/erros/evolucao` DEVE responder uma linha por hora (1 a 48, padrão 24), com o começo do problema, se ele começou antes da janela, a última ocorrência e se ainda acontece.
- **FR-006**: A lista de fluxos DEVE aceitar `fluxo`, `desfecho`, `codigo` e `comFalha`, e cada fluxo DEVE trazer `ultimoCorrelationId`, `ultimaFalhaEm` e `faltamParaQuarentena`.
- **FR-007**: Cada coleta sem sucesso DEVE gravar, na linha da tabela de execuções, a chamada que a encerrou, e o corpo só quando for o envelope de erro oficial, até 4 KB (RN96). O fluxo, no MongoDB, DEVE guardar só a hora da última falha.
- **FR-008**: `GET /api/v1/fluxos/falha` DEVE responder a última falha de um fluxo pelo id, da tabela de execuções.
- **FR-011**: Com a base de transações desligada, as três leituras do zoom DEVEM responder 503.
- **FR-009**: O 202 da API de Recursos dentro de 5 minutos da criação do fluxo DEVE terminar como `em_preparacao`, sem contar falha, com nova tentativa entre 30 s e 2 min (RN46b).
- **FR-010**: O contrato DEVE subir para 0.7.0 (MINOR, só acréscimos).

### Key Entities

- **Execução**: uma coleta terminada na tabela de execuções do ClickHouse, com a chamada nas sem sucesso.
- **Última falha**: a execução sem sucesso mais recente de um fluxo.
- **Chamada que falhou**: a URL, o status, os identificadores, as repetições, os códigos oficiais e o envelope de erro.

## Success Criteria *(mandatory)*

- **SC-001**: Do cartão da saúde até a chamada que falhou em no máximo quatro cliques no portal.
- **SC-002**: O total "com falha" do zoom bate com o "com erro" da saúde na mesma janela.
- **SC-003**: Com o 202 no prazo, a taxa de erro da saúde não sobe.
- **SC-004**: Nenhum corpo de dados de cliente é guardado na última falha.

## Assumptions

- O envelope de erro oficial não traz dado pessoal; os `detail` dos bancos são texto técnico.
- O fluxo de recursos nasce depois do consentimento; contar o prazo da criação do fluxo é mais tolerante que o oficial.
- O BFF passa a usar as leituras na spec 013 do back-office, e o portal na spec 014.
