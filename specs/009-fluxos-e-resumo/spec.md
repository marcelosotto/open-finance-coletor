# Feature Specification: Fluxos e resumo por transmissora

**Feature Branch**: `009-fluxos-e-resumo`

**Created**: 2026-11-27

**Status**: Draft

**Input**: User description: "Fluxos e resumo: na API de operação do Coletor (openapi/coletor-operacao.yaml, hoje 0.2.0), GET /api/v1/fluxos passa a listar todos os fluxos (estado opcional, aceitando também ativo), e entra GET /api/v1/fluxos/resumo com os números dos fluxos por transmissora (total, ativos, em quarentena, bloqueados, vencidos, atraso), lidos do MongoDB no papel operacao, para a Engenharia ver todos os fluxos e o resumo por transmissora no portal pelo BFF. Linha 6 da \"Primeira entrega visível\" da sequência de specs do back-office; pedidos C-05 e C-06. Nome curto: fluxos-e-resumo"

**Origem em `docs/`**:
- **Pedido:** linha 6 da "Primeira entrega visível" na sequência de specs do back-office ("o que falta na API do Coletor para a Engenharia ver todos os fluxos, não só os parados, e o resumo por transmissora"), ligada aos pedidos C-05 e C-06 e às telas T30 e T31 do back-office.
- **Caso de uso:** [UC17](../../docs/01-requisitos/casos-de-uso/README.md#uc17), fluxo alternativo "fluxos parados", que vira "fluxos e resumo".
- **Regras:** [RN23](../../docs/01-requisitos/regras-de-negocio.md#rn23), [RN81](../../docs/01-requisitos/regras-de-negocio.md#rn81), [RN85](../../docs/01-requisitos/regras-de-negocio.md#rn85), [RN88](../../docs/01-requisitos/regras-de-negocio.md#rn88) e a regra nova [RN94](../../docs/01-requisitos/regras-de-negocio.md#rn94).
- **Contrato:** [API de operação](../../docs/01-requisitos/api-de-operacao.md) e [OpenAPI 3.1](../../openapi/coletor-operacao.yaml), da versão 0.2.0 para a 0.3.0.
- **Cenários Gherkin:** [api-de-operacao.feature](../../docs/01-requisitos/gherkin/api-de-operacao.feature).
- **Dependências:** a [spec 008](../008-api-do-back-office/spec.md) (a API, a portaria, a paginação e a lista dos parados) e a [spec 007](../007-saude-e-operacao/spec.md) (a definição de "vencido" usada na saúde).

## Clarifications

### Session 2026-11-27

Resolvidas pela documentação, pelo contrato do BFF e pela spec 008, sem pergunta nova ao usuário:

- Q: A lista mostra os fluxos `desligado`? → A: sim. "Todos os fluxos" inclui os desligados pela configuração (spec 006), e o valor entra no `enum` do `estado`. A consulta de consentimentos já podia devolver esse valor; o contrato passa a dizer isso. O BFF trata um valor novo como texto (princípio V).
- Q: O resumo é paginado? → A: não. As transmissoras são poucas (centenas no máximo), e o BFF precisa da tabela inteira para ordenar e somar. A resposta é `{ atualizadoEm, totais, itens }`.
- Q: Em que ordem vêm as linhas do resumo? → A: pelo `organisationId`, que é estável; a tela ordena como quiser.
- Q: Uma transmissora sem cadastro está ativa? → A: sim. Sem cadastro, a coleta não a desliga (spec 008), então `ativa` vem verdadeiro e o nome vem como o `organisationId`.
- Q: O resumo tem filtro? → A: não nesta spec. A tela de fluxos filtra pela lista; o resumo é a visão geral.
- Q: Quem pode ler? → A: o BFF, com o token de serviço; o `X-Perfil` é só registro, como nas outras leituras (perfil `engenharia` no BFF, e `configuracao` para o resumo).
- Q: O atraso de um fluxo ativo sem consentimento valendo conta? → A: não. O atraso do resumo usa só os vencidos na fila, como a saúde; o `atrasoMinutos` de cada fluxo na lista continua como na spec 008.
- Q: Muda a versão do contrato como? → A: 0.3.0. Só há acréscimos: um valor novo de filtro, um campo novo (`motivo`), um valor novo de `estado` e uma rota nova.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - A engenharia vê todos os fluxos, e não só os parados (Priority: P1) 🎯 MVP

Como engenharia, quero listar os fluxos em qualquer estado, com filtros por estado, transmissora e família, para achar um fluxo ativo atrasado ou desligado sem precisar saber o cliente ([UC17](../../docs/01-requisitos/casos-de-uso/README.md#uc17)).

**Why this priority**: hoje a lista só aceita `em_quarentena` ou `bloqueado`; é a primeira metade do pedido.

**Independent Test**: com fluxos ativos, desligados, em quarentena e bloqueados de duas transmissoras, a lista sem `estado` traz todos, paginada; com `estado=ativo` traz só os ativos; os pedidos antigos com `em_quarentena` e `bloqueado` continuam iguais.

**Acceptance Scenarios**:

1. **Given** fluxos nos quatro estados, **When** o BFF lista sem `estado`, **Then** vêm todos, em páginas, sem repetir nem pular.
2. **Given** os mesmos fluxos, **When** o BFF lista com `estado=ativo` e uma transmissora, **Then** vêm só os ativos daquela transmissora.
3. **When** o BFF lista com `estado=em_quarentena` ou `estado=bloqueado`, **Then** a resposta é a mesma da versão 0.2.0.
4. **When** o BFF manda um `estado` desconhecido, **Then** a resposta é 422 com o campo `estado` em `errors`.
5. **Given** um fluxo desligado pela configuração ou bloqueado pela revogação, **Then** ele vem com o `estado` e o `motivo` gravados.

---

### User Story 2 - A engenharia vê o resumo dos fluxos por transmissora (Priority: P1)

Como engenharia, quero ver, por transmissora, quantos fluxos existem em cada estado, quantos estão vencidos e há quanto tempo o mais antigo espera, para saber onde olhar primeiro ([RN94](../../docs/01-requisitos/regras-de-negocio.md#rn94)).

**Why this priority**: é a segunda metade do pedido e a porta de entrada da tela de fluxos.

**Independent Test**: com o Banco Estável (3 ativos, 1 em quarentena) e o Banco Lento (2 ativos vencidos há 90 min, 1 bloqueado), o resumo traz duas linhas com os números certos, o atraso de 90 min no Banco Lento, a divisão por família e os totais; uma instância só com o papel `operacao` responde.

**Acceptance Scenarios**:

1. **Given** os fluxos acima, **When** o BFF lê o resumo, **Then** cada transmissora vem com `total`, `ativos`, `desligados`, `emQuarentena`, `bloqueados`, `vencidos`, o vencido mais antigo, `atrasoMinutos` e a última coleta.
2. **Given** o Banco Estável cadastrado com nome e o Banco Lento sem cadastro, **Then** o primeiro vem com o nome cadastrado e o segundo com o `organisationId` no lugar do nome.
3. **Given** o Banco Alfa cadastrado e sem nenhum fluxo, **Then** ele vem com todos os números em zero.
4. **Given** o Banco Lento desligado da coleta (`ativa` falso), **Then** ele vem com `ativa` falso e os números dos fluxos dele.
5. **Then** a resposta traz, por transmissora, os mesmos números divididos por família, e os totais de todas as transmissoras.
6. **Given** uma instância só com o papel `operacao`, sem a coleta, **When** o BFF lê o resumo, **Then** a resposta é 200.

---

### Edge Cases

- **Nenhum fluxo e nenhuma transmissora cadastrada:** o resumo responde 200 com `itens` vazio e os totais em zero.
- **Fluxo ativo com o consentimento sem validade ou o recurso indisponível:** conta como ativo, mas não como vencido, porque não está na fila ([spec 007](../007-saude-e-operacao/spec.md)).
- **Fluxo em quarentena com vencimento no passado:** não conta como vencido nem tem atraso; o atraso é só dos ativos na fila.
- **Cursor de outra rota ou de outro filtro de estado:** 422, como os outros cursores da API.
- **MongoDB fora do ar:** 503, como as outras leituras.
- **`familia` vazia ou de família que não existe:** a lista volta vazia; não há erro.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: A lista de fluxos DEVE aceitar `estado` opcional com os valores `ativo`, `desligado`, `em_quarentena` e `bloqueado`; sem `estado`, DEVE trazer os fluxos em todos os estados.
- **FR-002**: Um `estado` fora desses valores DEVE responder 422 com o campo `estado` em `errors`.
- **FR-003**: A lista DEVE manter os filtros `transmissora` e `familia`, a paginação por cursor da API e a ordem estável, sem repetir nem pular fluxos entre as páginas.
- **FR-004**: Os pedidos já aceitos na versão 0.2.0 (`estado=em_quarentena` ou `estado=bloqueado`) DEVEM responder igual.
- **FR-005**: Cada fluxo da lista e da consulta de consentimentos DEVE trazer também o `motivo` gravado com o estado (por exemplo, consentimento revogado ou fluxo desligado), nulo quando não há. O `estado` passa a poder ser `desligado` também no contrato.
- **FR-006**: DEVE existir uma leitura do resumo dos fluxos por transmissora, com uma linha por transmissora que tem fluxo ou cadastro.
- **FR-007**: Cada linha DEVE trazer o `organisationId`, o nome cadastrado (ou o `organisationId`, sem cadastro), se a transmissora está ativa na coleta, o total de fluxos, os ativos, os desligados, os em quarentena, os bloqueados, os vencidos, o vencimento do vencido mais antigo, o atraso em minutos e a última coleta.
- **FR-008**: "Vencido" DEVE seguir a mesma definição da saúde: fluxo ativo, consentimento e recurso valendo, e vencimento já passado. O atraso é o tempo desde o vencimento do vencido mais antigo, em minutos inteiros, e zero sem vencido.
- **FR-009**: Cada linha DEVE trazer os mesmos números divididos por família, e a resposta DEVE trazer os totais de todas as transmissoras e a hora do cálculo.
- **FR-010**: O resumo DEVE ser lido na hora, só do banco de estado, e responder em instâncias só com o papel `operacao`.
- **FR-011**: As duas leituras DEVEM seguir as regras comuns da API: token de serviço ([RN85](../../docs/01-requisitos/regras-de-negocio.md#rn85)), `X-Correlation-Id`, problem+json e nenhum dado de cliente em claro ([RN88](../../docs/01-requisitos/regras-de-negocio.md#rn88)).
- **FR-012**: O contrato DEVE subir para a versão 0.3.0 (MINOR, só acréscimos), e a documentação da API, o UC17 e os cenários Gherkin DEVEM descrever as duas leituras.

### Key Entities

- **Fluxo**: o que a coleta busca para um recurso de um consentimento; tem transmissora, família, estado, motivo, vencimento e última coleta.
- **Resumo da transmissora**: os números dos fluxos de uma transmissora, no total e por família, com o nome e se ela está ativa na coleta.
- **Totais**: os números de todas as transmissoras juntos.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: A engenharia acha qualquer fluxo, em qualquer estado, pela lista, sem precisar do documento do cliente.
- **SC-002**: Os números do resumo batem com a contagem dos fluxos no banco em 100% dos cenários de teste, e os vencidos batem com os da saúde.
- **SC-003**: O resumo responde em até 1 s no p95 com 100 mil fluxos no ambiente local.
- **SC-004**: O BFF de hoje continua funcionando sem mudança com a versão nova do contrato.

## Assumptions

- O número de transmissoras é pequeno (centenas, no máximo), então o resumo vem numa resposta só, sem paginação.
- A rota do resumo fica em `/fluxos/resumo`, para não se confundir com `/transmissoras/{organisationId}`.
- A saúde (`GET /saude`) continua como está; o resumo não traz contagem de respostas 429, 423 e 529 nem taxa de erro, que vêm das contagens da coleta.
- O `motivo` e o valor `desligado` já existem no banco desde a spec 006; a spec só os mostra.
- O BFF passa a usar as leituras novas na spec dele; o back-office é só leitura nesta spec.
