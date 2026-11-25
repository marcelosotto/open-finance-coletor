# Feature Specification: Falhas e reativação

**Feature Branch**: `006-falhas-e-reativacao`

**Created**: 2026-11-25

**Status**: Draft

**Input**: User description: "Falhas e reativação: política de desfecho, backoff, quarentena, bloqueio e reativação auditada. Usar docs/ e falhas-e-quarentena.feature. Nome curto: falhas-e-reativacao"

**Origem em `docs/`**:
- **Casos de uso:** [UC07](../../docs/01-requisitos/casos-de-uso/README.md#uc07), [UC08](../../docs/01-requisitos/casos-de-uso/README.md#uc08) e [UC12](../../docs/01-requisitos/casos-de-uso/README.md#uc12), aprovados em 25/11/2026.
- **Regras:**
  - desfechos: [RN36](../../docs/01-requisitos/regras-de-negocio.md#rn36) a [RN39](../../docs/01-requisitos/regras-de-negocio.md#rn39);
  - falhas, quarentena e bloqueio: [RN50](../../docs/01-requisitos/regras-de-negocio.md#rn50) a [RN54](../../docs/01-requisitos/regras-de-negocio.md#rn54);
  - reativação: [RN55](../../docs/01-requisitos/regras-de-negocio.md#rn55);
  - configuração: [RN12](../../docs/01-requisitos/regras-de-negocio.md#rn12), [RN17](../../docs/01-requisitos/regras-de-negocio.md#rn17) e [RN92](../../docs/01-requisitos/regras-de-negocio.md#rn92);
  - auditoria: [RN84](../../docs/01-requisitos/regras-de-negocio.md#rn84) e os campos da [RN86](../../docs/01-requisitos/regras-de-negocio.md#rn86).
- **Requisitos não funcionais:** [RNF12](../../docs/01-requisitos/requisitos.md#rnf12).
- **Dados:** `fluxos`, `auditoria`, `configuracao` e `historico` do [modelo de dados](../../docs/04-dados/modelo-de-dados.md).
- **Cenários Gherkin:** [falhas-e-quarentena.feature](../../docs/01-requisitos/gherkin/falhas-e-quarentena.feature) e os cenários de configuração (RN12, RN17) de [agendamento-e-lease.feature](../../docs/01-requisitos/gherkin/agendamento-e-lease.feature).
- **Dependências:**
  - a [spec 004](../004-estado-e-agendamento/spec.md): fluxos, estados, claim e lease com cerca, a configuração de fluxos relida e o reconciliador;
  - a [spec 005](../005-coleta-e-limites/spec.md): a execução da coleta e os desfechos, que hoje só marcam o próximo vencimento.

## Clarifications

### Session 2026-11-25

Resolvidas pela documentação, sem pergunta ao usuário (ele pediu o Spec Kit fluido):

- Q: Como distinguir o 401 do proxy (token) do 401 do banco (consentimento)? → A: pelo envelope: o do banco vem com `errors[]` do Open Finance; o do proxy, em `application/problem+json`, como no contrato do proxy do Simulator. Pendente de confirmação com o fornecedor na [Q18](../../docs/07-gerenciamento/perguntas.md#q18).
- Q: A quarentena e o bloqueio valem para um fluxo desligado durante a coleta? → A: o bloqueio sim, porque `bloqueado` vence `desligado` (data model da spec 004); a quarentena não: o fluxo continua `desligado`, com a contagem.
- Q: Um fluxo reativado cujo fluxo ou versão está desligado volta como `ativo`? → A: não, volta como `desligado`, para não coletar o que a configuração desligou.
- Q: Outros status (404, 400, 403 sem código conhecido)? → A: falha transitória; na quinta, quarentena. A RN50 não lista todos, e a quarentena torna o problema visível.
- Q: Onde fica o alerta? → A: métrica com regra documentada em `docs/08-operacao` e log de erro, como na spec 005; a coleção `alertas` é das specs 007 e 008.
- Q: Por onde o operador reativa e configura antes da spec 008? → A: pela ferramenta de operação, como decidido no UC08 e no UC12 aprovados.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Uma falha transitória espera cada vez mais e para na quinta (Priority: P1) 🎯 MVP

Como operador Open Finance, quero que uma falha transitória seja repetida com esperas crescentes e que, na quinta falha seguida, o fluxo pare em quarentena com alerta, para não gastar cota nem esconder o problema ([UC07](../../docs/01-requisitos/casos-de-uso/README.md#uc07), [RN50](../../docs/01-requisitos/regras-de-negocio.md#rn50), [RN51](../../docs/01-requisitos/regras-de-negocio.md#rn51)).

**Why this priority**: hoje toda falha volta em 5 minutos, para sempre. Um banco fora do ar gasta TPM e cota sem parar e ninguém fica sabendo.

**Independent Test**: um fluxo contra o banco falso que responde 500; cada coleta grava a contagem e o próximo vencimento, e a quinta põe o fluxo em quarentena.

**Acceptance Scenarios**:

1. **Given** um fluxo com 0, 1, 2 ou 3 falhas seguidas, **When** a coleta falha com 500, **Then** o próximo vencimento é em 5 min, 30 min, 2 h ou 6 h, com variação de até 20%, e a contagem sobe 1.
2. **Given** qualquer contagem, **Then** a espera nunca passa de 24 h mais a variação.
3. **Given** um fluxo com 4 falhas seguidas, **When** a coleta falha de novo, **Then** o fluxo fica `em_quarentena`, sai da fila, e a entrada em quarentena é contada e logada.
4. **Given** um fluxo com 3 falhas seguidas, **When** a coleta termina com sucesso, **Then** a contagem volta a 0.
5. **Given** os desfechos `timeout` e `paginacao_recusada` e o 529, **Then** cada um conta como falha transitória.
6. **Given** os desfechos `aguardando_retry`, `sem_cota` e `limite_mensal`, **Then** nenhum soma falha nem zera a contagem.

---

### User Story 2 - O erro que não se resolve sozinho bloqueia, e o defeito nosso alerta (Priority: P1)

Como operador Open Finance, quero que o consentimento sem validade e o recurso indisponível bloqueiem o fluxo na hora, que o recurso temporariamente indisponível volte em 24 h sem contar falha, e que o 422 de parâmetro alerte o time ([RN52](../../docs/01-requisitos/regras-de-negocio.md#rn52) a [RN54](../../docs/01-requisitos/regras-de-negocio.md#rn54)).

**Why this priority**: repetir um 401 ou um recurso que não existe mais só gasta cota e TPM.

**Independent Test**: o banco falso responde 401 no envelope do Open Finance, 403 com cada código e 422 de parâmetro; o estado e o vencimento de cada fluxo são conferidos.

**Acceptance Scenarios**:

1. **Given** o banco responde 401 no envelope do Open Finance, **Then** o fluxo fica `bloqueado` com o motivo `nao_autorizado` e não é repetido sozinho.
2. **Given** o proxy recusa o token duas vezes (401 sem o envelope do Open Finance), **Then** o fluxo não é bloqueado: conta uma falha transitória, e a recusa é alertada.
3. **Given** o banco responde 403 com `STATUS_RESOURCE_TEMPORARILY_UNAVAILABLE` ou `STATUS_RESOURCE_PENDING_AUTHORISATION`, **Then** o fluxo volta em 24 h, sem contar falha.
4. **Given** o banco responde 403 com `STATUS_RESOURCE_UNAVAILABLE`, **Then** o fluxo fica `bloqueado` com o motivo `recurso_indisponivel`.
5. **Given** o banco responde 422 com `PARAMETRO_INVALIDO` ou `PARAMETRO_NAO_INFORMADO`, **Then** o fluxo soma uma falha, e sai um alerta para o time.
6. **Given** os ingestores não aceitaram a paginação a tempo (`falha_no_envio`), **Then** o fluxo volta em 5 min, sem contar falha e sem avançar a data coberta.
7. **Given** um fluxo `desligado` pela configuração enquanto era coletado, **When** a coleta termina com bloqueio, **Then** ele fica `bloqueado`; com a quinta falha, continua `desligado`, com a contagem gravada.

---

### User Story 3 - O operador reativa fluxos com motivo e auditoria (Priority: P1)

Como operador, quero reativar um ou vários fluxos em quarentena ou bloqueados, com meu usuário e o motivo, e que um bloqueado só volte com o consentimento `AUTHORISED` na transmissora ([UC08](../../docs/01-requisitos/casos-de-uso/README.md#uc08), [RN55](../../docs/01-requisitos/regras-de-negocio.md#rn55), [RN84](../../docs/01-requisitos/regras-de-negocio.md#rn84)).

**Why this priority**: sem a reativação, a quarentena e o bloqueio prendem o fluxo para sempre.

**Independent Test**: 40 fluxos em quarentena do Banco Instável e um fluxo bloqueado de Mariana; o comando `fluxos reativar` devolve o resultado por fluxo e grava a auditoria.

**Acceptance Scenarios**:

1. **Given** 40 fluxos em quarentena do Banco Instável, **When** Otávio reativa sem motivo, **Then** a reativação inteira é recusada e nada muda.
2. **Given** os mesmos 40 fluxos, **When** Otávio reativa com o motivo "janela fora do ar encerrada", **Then** os 40 voltam à fila com 0 falhas e vencimento agora, e a auditoria tem, por fluxo, usuário, data, motivo, antes e depois.
3. **Given** um fluxo bloqueado de Mariana, **When** o `GET /consents/{consentId}` pelo proxy devolve `AUTHORISED`, **Then** a reativação é aceita; com `REJECTED`, ela é recusada para esse fluxo.
4. **Given** o consentimento revogado na base de consentimentos, **Then** a reativação é recusada sem chamar a transmissora.
5. **Given** um fluxo ativo, **When** alguém tenta reativar, **Then** aquele fluxo é recusado, sem mudar nada.
6. **Given** um fluxo em quarentena cujo fluxo ou versão está desligado na configuração atual, **When** é reativado, **Then** ele volta como `desligado`, não como `ativo`.
7. **Given** a transmissora sem resposta na conferência, **Then** aquele fluxo é recusado, para tentar depois, e os outros seguem.

---

### User Story 4 - A configuração de fluxos tem versão e histórico (Priority: P2)

Como engenheiro, quero ligar, desligar e mudar a periodicidade dos fluxos e desligar versões para a coleta sem deploy, com versão e histórico, para saber quem mudou o quê e não sobrescrever a mudança de outra pessoa ([UC12](../../docs/01-requisitos/casos-de-uso/README.md#uc12), [RN12](../../docs/01-requisitos/regras-de-negocio.md#rn12), [RN84](../../docs/01-requisitos/regras-de-negocio.md#rn84), [RNF12](../../docs/01-requisitos/requisitos.md#rnf12)).

**Why this priority**: a configuração já vale sem reiniciar (spec 004), mas não guarda quem mudou. Sem isso não há auditoria nem a base da API de configuração da spec 008.

**Independent Test**: o comando `fluxos configurar` grava uma versão nova; em até 30 s as instâncias usam a nova configuração, e o histórico tem antes e depois.

**Acceptance Scenarios**:

1. **Given** o MongoDB sem configuração de fluxos, **When** o Coletor sobe, **Then** grava a seção `Coletor:Fluxos` da configuração do serviço como a versão 1, com o usuário `sistema`.
2. **Given** a versão 3 gravada, **When** Rafael desliga a versão v2 das faturas com a versão 3 e um motivo, **Then** grava a versão 4 com o histórico, e em até 30 s nenhuma instância coleta a v2.
3. **Given** a versão 4 gravada, **When** alguém manda uma mudança com a versão 3, **Then** ela é recusada, e nada muda.
4. **Given** uma periodicidade que estoura a cota mensal, um fluxo fora da tabela da RN12 ou uma versão fora do catálogo, **Then** a mudança é recusada.
5. **Given** uma mudança sem usuário ou sem motivo, **Then** ela é recusada.
6. **Given** a mudança de periodicidade das faturas, **Then** o histórico tem usuário, data, motivo, antes e depois.

---

### Edge Cases

- **Lease perdido:** a gravação do desfecho de quem perdeu o lease é recusada pela cerca, inclusive a mudança de estado ([UC04](../../docs/01-requisitos/casos-de-uso/README.md#uc04)).
- **Variação do backoff:** a variação é sorteada por coleta, entre -20% e +20% da espera, e a espera nunca fica negativa.
- **Bloqueio por consentimento revogado (spec 004):** continua igual; o motivo é `consentimento_revogado`, e a reativação só volta com o consentimento `AUTHORISED` na base e na transmissora.
- **403 sem um dos três códigos:** conta como falha transitória.
- **Outro status não listado** (404, 400 e semelhantes): conta como falha transitória e, na quinta, leva à quarentena.
- **Reativação concorrente:** duas reativações do mesmo fluxo ao mesmo tempo resultam numa só mudança e numa só auditoria; a outra é recusada porque o fluxo já não está em quarentena nem bloqueado.
- **Configuração no MongoDB fora do ar:** cada instância continua com a última configuração lida e tenta de novo; uma mudança não é aceita sem gravar.
- **A cota da conferência do consentimento:** o `GET /consents/{consentId}` pede a ficha de TPM; o endpoint de consentimentos não tem limite mensal no catálogo.

## Requirements *(mandatory)*

### Functional Requirements

**Desfechos e falhas**

- **FR-001**: A gravação do resultado de uma coleta MUST aplicar a tabela de desfechos do [UC07](../../docs/01-requisitos/casos-de-uso/README.md#uc07) e gravar, numa só operação com a cerca do lease, o último desfecho, o código de erro (`ultimoCodigoDeErro`), a contagem de falhas seguidas (`falhasSeguidas`), o próximo vencimento e, quando for o caso, o novo estado e o motivo do bloqueio.
- **FR-002**: Uma falha transitória (`falha_transitoria`, `timeout`, `paginacao_recusada` e `parametro_invalido`) MUST somar 1 à contagem e reagendar pelo passo da contagem anterior: 5 min, 30 min, 2 h, 6 h e 24 h, com teto de 24 h e variação sorteada de ±20% ([RN50](../../docs/01-requisitos/regras-de-negocio.md#rn50)).
- **FR-003**: Na quinta falha seguida, o fluxo `ativo` MUST passar a `em_quarentena`. Um fluxo `desligado` MUST continuar `desligado`, com a contagem gravada ([RN51](../../docs/01-requisitos/regras-de-negocio.md#rn51)).
- **FR-004**: O `sucesso` MUST zerar a contagem. `aguardando_retry`, `sem_cota`, `limite_mensal`, `falha_no_envio` e `recurso_indisponivel_temporario` MUST NOT mudar a contagem.
- **FR-005**: Um 401 do banco, reconhecido pelo envelope de erro do Open Finance (`errors[]`), MUST bloquear o fluxo com o motivo `nao_autorizado`, sem nova tentativa. Um 401 sem esse envelope é do proxy: o Coletor renova o token uma vez, como na spec 005, e, com a segunda recusa, termina com `falha_transitoria` e alerta ([RN52](../../docs/01-requisitos/regras-de-negocio.md#rn52), [UC05](../../docs/01-requisitos/casos-de-uso/README.md#uc05)).
- **FR-006**: Um 403 com `STATUS_RESOURCE_TEMPORARILY_UNAVAILABLE` ou `STATUS_RESOURCE_PENDING_AUTHORISATION` MUST terminar com `recurso_indisponivel_temporario` e voltar em 24 h, sem contar falha. Um 403 com `STATUS_RESOURCE_UNAVAILABLE` MUST terminar com `recurso_indisponivel` e bloquear o fluxo ([RN53](../../docs/01-requisitos/regras-de-negocio.md#rn53)).
- **FR-007**: Um 422 com `PARAMETRO_INVALIDO` ou `PARAMETRO_NAO_INFORMADO` MUST terminar com `parametro_invalido`, somar uma falha e alertar o time, com o endpoint e o código ([RN54](../../docs/01-requisitos/regras-de-negocio.md#rn54)).
- **FR-008**: `falha_no_envio` MUST voltar em 5 min, sem contar falha e sem avançar a data coberta.
- **FR-009**: `bloqueado` MUST vencer `desligado` e `em_quarentena`. Um fluxo bloqueado ou em quarentena MUST NOT ser pego pelo claim.

**Reativação**

- **FR-010**: A reativação MUST receber um ou vários fluxos, o usuário e o motivo. Sem usuário ou sem motivo, MUST recusar tudo, sem mudar nada ([RN55](../../docs/01-requisitos/regras-de-negocio.md#rn55)).
- **FR-011**: Cada fluxo MUST ser reativado só se estiver `em_quarentena` ou `bloqueado`, por uma gravação condicional a esse estado. A reativação MUST zerar a contagem, limpar o motivo do bloqueio e pôr o vencimento para agora. O estado novo MUST ser `ativo`, ou `desligado` quando o fluxo ou a versão estiver desligado na configuração atual.
- **FR-012**: Antes de reativar um fluxo bloqueado, o Coletor MUST conferir o consentimento: revogado na base de consentimentos → recusa sem chamar a transmissora; senão, `GET /consents/{consentId}` pelo proxy, com a ficha de TPM, e só `AUTHORISED` reativa. Sem resposta, MUST recusar aquele fluxo.
- **FR-013**: Cada reativação aceita MUST gravar na `auditoria` o fluxo, a ação, o usuário, o motivo, o antes, o depois, a data e o `correlationId` do pedido ([RN84](../../docs/01-requisitos/regras-de-negocio.md#rn84)).
- **FR-014**: A reativação MUST devolver, por fluxo, `reativado` ou o motivo da recusa.
- **FR-015**: A ferramenta de operação MUST ter o comando `fluxos reativar`, com filtro por transmissora, família e estado, o usuário e o motivo, e o comando `fluxos listar` para ver os fluxos em quarentena ou bloqueados. A API do back-office (spec 008) MUST poder usar a mesma reativação.

**Configuração de fluxos**

- **FR-016**: A configuração de fluxos (fluxos ligados, periodicidade e versões desligadas para a coleta) MUST viver no MongoDB, na seção `fluxos` da coleção `configuracao`, com um número de versão. A seção `Coletor:Fluxos` da configuração do serviço MUST ser só o valor inicial, gravado como versão 1 quando a seção não existe ([RN12](../../docs/01-requisitos/regras-de-negocio.md#rn12)).
- **FR-017**: Uma mudança MUST trazer a versão lida, o usuário e o motivo, e MUST ser recusada se a versão não for a atual, se faltar usuário ou motivo, ou se a configuração não passar na validação da spec 004 e da RN17 ([RN17](../../docs/01-requisitos/regras-de-negocio.md#rn17), [RN92](../../docs/01-requisitos/regras-de-negocio.md#rn92)).
- **FR-018**: Cada mudança aceita MUST gravar, numa só operação lógica, a versão nova e um registro no `historico` com a seção, o usuário, o motivo, o antes, o depois, a data e o `correlationId` ([RN84](../../docs/01-requisitos/regras-de-negocio.md#rn84)).
- **FR-019**: Cada instância MUST ler a seção do MongoDB a cada 30 s no máximo e aplicar a versão nova, com o reconciliador da spec 004 ([RNF12](../../docs/01-requisitos/requisitos.md#rnf12)).
- **FR-020**: A ferramenta de operação MUST ter os comandos `fluxos configuracao`, que mostra a versão atual, e `fluxos configurar`, que grava uma mudança a partir de um arquivo JSON, com a versão, o usuário e o motivo.

**Observabilidade**

- **FR-021**: O Coletor MUST contar e logar, sem dado de cliente: a entrada em quarentena, o bloqueio por motivo, o 422 de parâmetro (alerta), a recusa repetida do token do proxy (alerta), cada reativação aceita ou recusada e cada mudança de configuração.

### Key Entities

- **Fluxo:** ganha `falhasSeguidas`, `ultimoCodigoDeErro` e `motivoDoBloqueio` (`consentimento_revogado`, `nao_autorizado` ou `recurso_indisponivel`).
- **Política de desfecho:** para cada desfecho, se soma falha, o próximo vencimento e o estado novo.
- **Reativação:** os fluxos, o usuário, o motivo, o `correlationId` e o resultado por fluxo.
- **Auditoria:** fluxo, ação, usuário, motivo, antes, depois, data e `correlationId`.
- **Seção de configuração `fluxos`:** o valor, a versão e a data; o histórico guarda cada mudança.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Um fluxo contra um banco que falha sempre faz no máximo 5 tentativas antes da quarentena, e as esperas ficam dentro de ±20% de 5 min, 30 min, 2 h e 6 h.
- **SC-002**: 100% dos 401 do banco e dos 403 `STATUS_RESOURCE_UNAVAILABLE` bloqueiam o fluxo na primeira resposta, sem nova chamada.
- **SC-003**: 100% das reativações aceitas têm uma auditoria com usuário, motivo, antes e depois; 0 reativações sem motivo são aceitas.
- **SC-004**: Uma mudança de configuração vale em todas as instâncias em até 30 s, e 100% das mudanças aceitas têm histórico.
- **SC-005**: Uma mudança com versão antiga nunca sobrescreve a atual.

## Assumptions

- A distinção entre o 401 do proxy e o do banco usa o envelope de erro do Open Finance, que o Simulator respeita: as recusas do proxy vêm em `application/problem+json`, e as do banco no envelope oficial. A confirmação com o fornecedor real é a [Q18](../../docs/07-gerenciamento/perguntas.md#q18).
- O `GET /consents/{consentId}` usa a versão do catálogo da API de consentimentos, pelo proxy, como qualquer chamada de dados.
- O alerta desta spec é uma métrica com regra de alerta documentada em `docs/08-operacao/README.md` e um log de erro. A coleção `alertas` e os destinos de alerta são das specs 007 e 008.
- A API do back-office para reativar e configurar é da spec 008 ([UC17](../../docs/01-requisitos/casos-de-uso/README.md#uc17)); aqui, a ferramenta de operação usa os mesmos serviços, com acesso direto ao MongoDB do ambiente.
- O alerta de fluxo sem coleta por falta de cota no mês fica fora por decisão do usuário em 25/11/2026.
