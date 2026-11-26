# Feature Specification: API do back-office

**Feature Branch**: `008-api-do-back-office`

**Created**: 2026-11-26

**Status**: Draft

**Input**: User description: "API do back-office: OpenAPI 3.1 com Swagger UI, autenticação por token de serviço, cabeçalhos de auditoria, ETag e If-Match, problem+json, paginação por cursor, consulta de consentimentos por pseudônimo, configuração por seção no MongoDB com versão, histórico e releitura em 30 s (fluxos, cota, filtro-mqd, semaforo, coleta, destinos-de-alerta), transmissoras com nome e ativa, fluxos parados com reativação e auditoria, saúde, séries e alertas, no papel operacao. Usar docs/ (UC16, UC17 aprovados), openapi/coletor-operacao.yaml e api-de-operacao.feature. Nome curto: api-do-back-office"

**Origem em `docs/`**:
- **Casos de uso:** [UC16](../../docs/01-requisitos/casos-de-uso/README.md#uc16) e [UC17](../../docs/01-requisitos/casos-de-uso/README.md#uc17), aprovados em 26/11/2026; a reativação do [UC08](../../docs/01-requisitos/casos-de-uso/README.md#uc08), a saúde do [UC10](../../docs/01-requisitos/casos-de-uso/README.md#uc10) e a configuração de fluxos do [UC12](../../docs/01-requisitos/casos-de-uso/README.md#uc12).
- **Regras:** [RN17](../../docs/01-requisitos/regras-de-negocio.md#rn17), [RN34](../../docs/01-requisitos/regras-de-negocio.md#rn34), [RN55](../../docs/01-requisitos/regras-de-negocio.md#rn55), [RN74a](../../docs/01-requisitos/regras-de-negocio.md#rn74a), [RN76](../../docs/01-requisitos/regras-de-negocio.md#rn76), [RN77](../../docs/01-requisitos/regras-de-negocio.md#rn77), [RN82](../../docs/01-requisitos/regras-de-negocio.md#rn82), [RN84](../../docs/01-requisitos/regras-de-negocio.md#rn84) a [RN89](../../docs/01-requisitos/regras-de-negocio.md#rn89), [RNF12](../../docs/01-requisitos/requisitos.md#rnf12) e [RNF14](../../docs/01-requisitos/requisitos.md#rnf14).
- **Contrato:** [API de operação](../../docs/01-requisitos/api-de-operacao.md) e [OpenAPI 3.1](../../openapi/coletor-operacao.yaml), versão 0.2.0.
- **Cenários Gherkin:** [api-de-operacao.feature](../../docs/01-requisitos/gherkin/api-de-operacao.feature).
- **Decisões:** [ADR-009](../../docs/05-adr/ADR-009-componente-de-pseudonimo.md) (pseudônimo) e [ADR-010](../../docs/05-adr/ADR-010-gateway-de-medicao.md) (gateway e proxy).
- **Dependências:**
  - a [spec 004](../004-estado-e-agendamento/spec.md): a base de consentimentos, os fluxos e o claim;
  - a [spec 005](../005-coleta-e-limites/spec.md): a cota com os tetos e o gateway com o filtro do MQD;
  - a [spec 006](../006-falhas-e-reativacao/spec.md): a reativação, a auditoria e a seção `fluxos` com versão e histórico;
  - a [spec 007](../007-saude-e-operacao/spec.md): o cálculo da saúde, as séries e os alertas.

## Clarifications

### Session 2026-11-26

Resolvidas pela documentação e pela aprovação do UC16 e do UC17, sem pergunta nova ao usuário:

- Q: As rotas da biblioteca (`/biblioteca/configuracao` e `/biblioteca/uso-dos-produtos`) entram? → A: não; o gateway substituiu a biblioteca, relê o filtro do MQD da seção `filtro-mqd` e conta a cota sozinho (ADR-010, RN74a).
- Q: Quais campos tem a transmissora? → A: `organisationId`, `nome` e `ativa`. Sem endereço, certificado nem QCA, porque a coleta vai pelo proxy e o QCA é calculado.
- Q: A seção `familias` do rascunho? → A: vira a seção `fluxos` da spec 006, com o mesmo formato.
- Q: O backoff e as falhas até a quarentena ficam na seção `coleta`? → A: não; continuam fixos, como decidido na spec 006.
- Q: O que é o `ETag`? → A: a versão da seção ou da transmissora, um número inteiro, entre aspas no cabeçalho.
- Q: Quais valores a reativação devolve? → A: os da spec 006 (`reativado`, `nao_reativavel`, `consentimento_revogado`, `consentimento_nao_autorizado`, `sem_resposta`) mais `nao_encontrado`.
- Q: Onde fica o motivo da reativação? → A: em `X-Motivo`, como em toda escrita (RN86).
- Q: Quais canais de alerta são "conhecidos"? → A: a lista de canais da configuração do serviço; o Coletor só guarda as referências.
- Q: Qual token no local? → A: um token de teste fixo na configuração do serviço, comparado em tempo constante; fora do local, a forma é do time de infra (Q15).

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Só o BFF entra, e todo pedido segue as regras comuns (Priority: P1) 🎯 MVP

Como BFF do back-office, quero chamar uma API protegida por token de serviço, com erros e cabeçalhos previsíveis, para montar as telas com segurança ([RN85](../../docs/01-requisitos/regras-de-negocio.md#rn85), [RN86](../../docs/01-requisitos/regras-de-negocio.md#rn86)).

**Why this priority**: sem autenticação e sem as regras comuns, nenhuma outra rota pode ser aberta.

**Independent Test**: sem token, a saúde responde 401 em problem+json; `/saude/pronto` responde sem token; sem `X-Correlation-Id`, a resposta traz um novo; o contrato aparece em `/swagger` com o token.

**Acceptance Scenarios**:

1. **Given** um pedido sem token ou com token errado, **When** ele chama qualquer rota de `/api/v1` ou `/swagger`, **Then** a resposta é 401 em `application/problem+json`.
2. **Given** a orquestração sem token, **When** ela chama `/saude/vivo` ou `/saude/pronto`, **Then** a resposta é 200 com o MongoDB e o Redis de pé.
3. **Given** um pedido sem `X-Correlation-Id`, **Then** a resposta traz um `X-Correlation-Id` gerado; **Given** um pedido com ele, **Then** a resposta devolve o mesmo.
4. **Given** uma escrita sem `X-Usuario` ou sem `X-Motivo`, **Then** a resposta é 422 com o cabeçalho que falta em `errors`.

---

### User Story 2 - O atendimento acha os consentimentos de um cliente pelo pseudônimo (Priority: P1)

Como atendimento, quero ver os consentimentos, recursos e fluxos de um cliente, buscando pelo pseudônimo do documento ou da conta ou pelo `consentId`, sem que o pseudônimo apareça em URL nem em log ([UC16](../../docs/01-requisitos/casos-de-uso/README.md#uc16), [RN88](../../docs/01-requisitos/regras-de-negocio.md#rn88)).

**Why this priority**: é o pedido C-04 do back-office e a principal consulta do atendimento.

**Independent Test**: com Mariana nas versões 1 e 2 da chave, a consulta por `documentHashes` traz o consentimento com o Banco Estável, a conta e o fluxo de transações; nenhum log tem o pseudônimo.

**Acceptance Scenarios**:

1. **Given** o `documentHash` de Mariana nas versões 1 e 2, **When** o BFF consulta com os dois, **Then** a resposta traz o consentimento com o Banco Estável, com a transmissora pelo nome cadastrado, os recursos e os fluxos.
2. **Given** a conta de Mariana com `accountHash`, **When** o BFF consulta por `accountHashes`, **Then** a resposta traz o consentimento, o recurso e o fluxo de transações.
3. **Given** o consentimento revogado pela cliente, **When** o BFF consulta pelo `consentId`, **Then** a resposta tem `status` `REJECTED` e `rejection` com `rejectedBy` `USER` e `reason.code` `CUSTOMER_MANUALLY_REVOKED`.
4. **When** o BFF manda dois critérios, ou nenhum, **Then** a resposta é 422; **When** nada é encontrado, **Then** a resposta é 200 com `itens` vazio.
5. **Given** mais consentimentos que o `limite`, **Then** a resposta traz `proximoCursor`, e o pedido com ele traz o resto, sem repetir.

---

### User Story 3 - A engenharia muda uma seção da configuração sem sobrescrever ninguém (Priority: P1)

Como engenharia, quero ler uma seção com a versão, mandar a mudança aprovada com a versão lida e ver o histórico com quem pediu e quem aprovou, para mudar o Coletor sem deploy e sem perder a mudança de outra pessoa ([UC17](../../docs/01-requisitos/casos-de-uso/README.md#uc17), [RN84](../../docs/01-requisitos/regras-de-negocio.md#rn84), [RN87](../../docs/01-requisitos/regras-de-negocio.md#rn87)).

**Why this priority**: é o pedido C-07 e o que torna o Coletor operável pela tela.

**Independent Test**: a seção `cota` na versão 7 aceita o `PUT` com `If-Match` `"7"`, recusa `"6"` com 412 e recusa a falta do cabeçalho com 428; o histórico guarda o antes, o depois e os cabeçalhos; a coleta usa o teto novo em até 30 s.

**Acceptance Scenarios**:

1. **Given** a seção `cota` na versão 7, **When** o BFF manda o `PUT` com `If-Match` `"7"`, **Then** a resposta é 200 com o `ETag` `"8"`; com `"6"`, 412; sem o cabeçalho, 428.
2. **When** o BFF manda o teto da coleta 80 e a parada pelo total 70, **Then** a resposta é 422 com o campo em `errors`.
3. **Given** que Helena propôs e Otávio aprovou o teto em 15%, **When** o BFF aplica com `X-Aprovador` `otavio` e `X-Proposta-Id` `p-42`, **Then** o histórico tem o antes 20, o depois 15, o motivo, `otavio` e `p-42`, e a lista do histórico mostra essa mudança primeiro.
4. **Given** o teto da coleta baixado para 15%, **When** passam 30 s, **Then** todas as instâncias param a coleta ao chegar em 15% da cota.
5. **Given** a seção `filtro-mqd` mudada, **When** passam 30 s, **Then** o gateway usa o filtro novo, sem reiniciar.
6. **Given** uma seção que nunca foi gravada, **When** o BFF a lê, **Then** ela vem com o valor inicial da configuração do serviço, na versão 1.
7. **When** o BFF pede uma seção que não existe, **Then** a resposta é 404.

---

### User Story 4 - A engenharia vê e reativa os fluxos parados pela tela (Priority: P2)

Como engenharia, quero listar os fluxos em quarentena ou bloqueados, reativar os escolhidos com motivo e ver a auditoria de cada um, como a ferramenta já faz ([UC08](../../docs/01-requisitos/casos-de-uso/README.md#uc08), [RN55](../../docs/01-requisitos/regras-de-negocio.md#rn55)).

**Why this priority**: o pedido C-06; a reativação já existe pela ferramenta, então a tela é ganho de conforto.

**Independent Test**: com `f-1` em quarentena e `f-2` ativo, a reativação de `f-1`, `f-2` e `f-3` responde `reativado`, `nao_reativavel` e `nao_encontrado`; a auditoria de `f-1` mostra a reativação com o perfil e o aprovador.

**Acceptance Scenarios**:

1. **Given** fluxos em quarentena de duas transmissoras, **When** o BFF lista com `estado=em_quarentena` e uma transmissora, **Then** vêm só os daquela transmissora, paginados.
2. **When** o BFF reativa `f-1`, `f-2` e `f-3`, **Then** volta um resultado por fluxo, sem `If-Match`.
3. **When** o BFF manda mais de 500 `fluxoIds`, ou nenhum, **Then** a resposta é 422.
4. **When** o BFF lê a auditoria de `f-1`, **Then** vem a reativação com usuário, perfil, motivo, aprovador, proposta, antes e depois, da mais nova para a mais antiga.

---

### User Story 5 - A configuração cadastra as transmissoras e pode desligar uma (Priority: P2)

Como configuração, quero cadastrar o nome de cada transmissora e desligar uma da coleta, para a saúde mostrar o nome e para parar uma transmissora com problema ([UC17](../../docs/01-requisitos/casos-de-uso/README.md#uc17)).

**Why this priority**: o pedido C-08; sem ele a saúde mostra o `organisationId`.

**Independent Test**: o cadastro do Banco Estável responde 201 com `ETag`, o repetido 409; com o Banco Lento desligado, nenhum fluxo dele entra no claim em até 30 s; a saúde mostra o nome cadastrado.

**Acceptance Scenarios**:

1. **When** o BFF cadastra o Banco Estável, **Then** a resposta é 201 com `ETag` `"1"`; **When** cadastra de novo o mesmo `organisationId`, **Then** 409.
2. **Given** o Banco Lento com fluxos vencidos, **When** o BFF muda `ativa` para falso com `If-Match`, **Then** em até 30 s nenhum fluxo dele entra no claim; **When** volta a verdadeiro, **Then** os fluxos voltam a ser coletados.
3. **When** o BFF muda uma transmissora com versão velha, **Then** 412; sem `If-Match`, 428; uma que não existe, 404.
4. **Given** o Banco Estável cadastrado, **Then** a saúde e a consulta de consentimentos mostram o nome dele.

---

### User Story 6 - A tela de saúde e alertas lê o que a spec 007 calcula (Priority: P2)

Como configuração ou engenharia, quero ler a saúde, as séries de até 24 h e os alertas pela API, para as telas do menu Coletor ([UC10](../../docs/01-requisitos/casos-de-uso/README.md#uc10), [RN89](../../docs/01-requisitos/regras-de-negocio.md#rn89)).

**Why this priority**: os pedidos C-05 e C-10; o cálculo já existe.

**Independent Test**: a saúde devolve o semáforo e a tabela iguais aos do comando `saude`; a série de 25 h é recusada; os alertas vêm com o nível.

**Acceptance Scenarios**:

1. **When** o BFF lê a saúde, **Then** recebe o semáforo, o motivo, a tabela por transmissora, a captura, o envio, a base de transações e as instâncias, iguais aos do comando `saude`.
2. **When** o BFF pede a série de 24 h, **Then** recebe uma linha por minuto; com mais de 24 h ou o fim antes do início, 422.
3. **When** o BFF lista os alertas com `nivel=vermelho`, **Then** vêm só os vermelhos, paginados, cada um com tipo, nível, estado, horas e transmissora.
4. **When** o BFF manda em `destinos-de-alerta` um canal fora da lista de canais conhecidos, **Then** 422.

---

### Edge Cases

- **Duas mudanças na mesma versão ao mesmo tempo:** só uma grava; a outra recebe 412.
- **`If-Match` mal formado** (sem aspas, não numérico, `*`): 412, como versão diferente.
- **Seção gravada com valor inválido por fora da API** (direto no banco): a instância mantém o último valor válido, loga e não para.
- **MongoDB fora do ar:** `/saude/pronto` responde 503, e as rotas respondem 503 em problem+json; as instâncias mantêm os últimos valores das seções.
- **Corpo que não é JSON ou com campo desconhecido:** 422 com o campo em `errors`.
- **Cursor adulterado ou de outra rota:** 422.
- **Transmissora desligada com coleta em andamento:** a coleta em curso termina; a seguinte não começa.
- **Reativação sem o proxy configurado:** os bloqueados voltam `sem_resposta`, e os em quarentena reativam.
- **Swagger sem token:** 401, como as rotas.

## Requirements *(mandatory)*

### Functional Requirements

**Regras comuns**

- **FR-001**: A API MUST rodar nas instâncias com o papel `operacao`, no prefixo `/api/v1`, com o contrato OpenAPI 3.1 de `openapi/coletor-operacao.yaml` e a Swagger UI em `/swagger` ([RN85](../../docs/01-requisitos/regras-de-negocio.md#rn85)).
- **FR-002**: Toda rota de `/api/v1` e `/swagger` MUST exigir o token de serviço e responder 401 em problem+json sem ele. `/saude/vivo` e `/saude/pronto` MUST ficar sem autenticação.
- **FR-003**: Todo erro MUST sair em `application/problem+json` (RFC 9457), com `correlationId` e, no 422, `errors[]` por campo.
- **FR-004**: Todo pedido MUST ter `X-Correlation-Id` na resposta: o recebido ou um gerado. `X-Usuario` e `X-Perfil` MUST ser lidos de todo pedido; toda escrita MUST exigir `X-Usuario` e `X-Motivo` (422 sem eles) e aceitar `X-Aprovador` e `X-Proposta-Id` ([RN86](../../docs/01-requisitos/regras-de-negocio.md#rn86)).
- **FR-005**: As listas MUST paginar por cursor opaco, com `limite` de 1 a 500 (padrão 100) e resposta `{ itens, proximoCursor }`. Cursor inválido MUST responder 422.
- **FR-006**: Os tempos MUST sair em UTC, ISO 8601 com milissegundos.

**Consulta de consentimentos**

- **FR-007**: `POST /consentimentos/consultas` MUST aceitar exatamente um critério: `documentHashes[]` ou `accountHashes[]` (até 10, cada um com `hash` de 64 hexadecimais e `hmacKeyVersion`) ou `consentId`. Dois critérios ou nenhum MUST responder 422.
- **FR-008**: A resposta MUST trazer, por consentimento, `consentId`, a transmissora com `organisationId` e `nome` (cadastrado, ou o `organisationId`), `status`, `permissions`, `atualizadoEm`, `rejection` no formato oficial (`rejectedBy` e `reason.code`, ou `null`), os recursos com `resourceId`, `type` e `status`, e os fluxos com `fluxoId`, `familia`, `fluxo`, `estado`, `dataCoberta`, `ultimaColetaEm`, `ultimoDesfecho`, `ultimoCodigoDeErro`, `falhasSeguidas`, `proximoVencimento` e `atrasoMinutos` ([UC16](../../docs/01-requisitos/casos-de-uso/README.md#uc16)).
- **FR-009**: O corpo da consulta MUST NOT ir para log, trace nem métrica, e nenhuma resposta MUST trazer documento ou conta em claro ([RN88](../../docs/01-requisitos/regras-de-negocio.md#rn88)).

**Configuração**

- **FR-010**: As seções `fluxos`, `cota`, `filtro-mqd`, `semaforo`, `coleta` e `destinos-de-alerta` MUST ficar no MongoDB com versão e histórico, como a seção `fluxos` da spec 006. Sem versão gravada, a seção MUST ser semeada com o valor da configuração do serviço, na versão 1.
- **FR-011**: `GET /configuracao/{secao}` MUST devolver o valor e o `ETag` com a versão. `PUT` MUST exigir `If-Match`: 428 sem ele, 412 com versão diferente da atual; com sucesso, 200 com o valor e o `ETag` novos ([RN87](../../docs/01-requisitos/regras-de-negocio.md#rn87)). Seção desconhecida MUST responder 404.
- **FR-012**: A validação MUST responder 422 com o campo em `errors`:
  - `cota`: de 0 a 100, com o teto da coleta até a parada pelo total ([RN34](../../docs/01-requisitos/regras-de-negocio.md#rn34));
  - `filtro-mqd`: métodos conhecidos, status de 100 a 599 com o início até o fim;
  - `semaforo`: limites maiores que zero, com o amarelo abaixo do vermelho ([RN82](../../docs/01-requisitos/regras-de-negocio.md#rn82));
  - `coleta`: valores maiores que zero, fração do TPM até 1, timeout até 15 s;
  - `destinos-de-alerta`: só canais da lista de canais conhecidos ([RN89](../../docs/01-requisitos/regras-de-negocio.md#rn89));
  - `fluxos`: as regras da spec 006, com a periodicidade que cabe na cota ([RN17](../../docs/01-requisitos/regras-de-negocio.md#rn17)).
- **FR-013**: Cada mudança MUST gravar no histórico a seção, a versão, o usuário, o perfil, o motivo, o aprovador, a proposta, o `correlationId`, o antes, o depois e a hora ([RN84](../../docs/01-requisitos/regras-de-negocio.md#rn84)). `GET /configuracao/historico` MUST listar as mudanças, com `secao` opcional, da mais nova para a mais antiga.
- **FR-014**: Toda instância MUST reler as seções a cada 30 s e aplicar sem reiniciar: a coleta usa a `cota` e a `coleta`, o gateway usa o `filtro-mqd`, a saúde usa o `semaforo` ([RNF12](../../docs/01-requisitos/requisitos.md#rnf12), [RN74a](../../docs/01-requisitos/regras-de-negocio.md#rn74a)). Um valor inválido lido do banco MUST ser ignorado, com log, mantendo o último válido.

**Transmissoras**

- **FR-015**: `GET /transmissoras` e `GET /transmissoras/{organisationId}` MUST devolver `organisationId`, `nome` e `ativa`, com `ETag`. `POST` MUST cadastrar (201, `ETag` `"1"`; 409 se já existe); `PATCH` (merge patch) MUST mudar `nome` e `ativa` com `If-Match` (428, 412, 404). As escritas MUST ir para o histórico.
- **FR-016**: Com `ativa` falso, os fluxos da transmissora MUST deixar de entrar no claim em até 30 s; com `ativa` verdadeiro, MUST voltar. Transmissora sem cadastro MUST contar como ativa.
- **FR-017**: O nome cadastrado MUST aparecer na saúde e na consulta de consentimentos.

**Fluxos e auditoria**

- **FR-018**: `GET /fluxos` MUST exigir `estado` (`em_quarentena` ou `bloqueado`) e aceitar `transmissora` e `familia`, com os campos do fluxo de FR-008.
- **FR-019**: `POST /fluxos/reativacoes` MUST aceitar de 1 a 500 `fluxoIds`, com o motivo em `X-Motivo`, usar a reativação da spec 006 e responder por fluxo: `reativado`, `nao_reativavel`, `consentimento_revogado`, `consentimento_nao_autorizado`, `sem_resposta` ou `nao_encontrado`. Não MUST exigir `If-Match` ([RN55](../../docs/01-requisitos/regras-de-negocio.md#rn55), [RN87](../../docs/01-requisitos/regras-de-negocio.md#rn87)).
- **FR-020**: A auditoria da reativação MUST guardar também o perfil, o aprovador e a proposta. `GET /auditoria?fluxoId=` MUST listar os registros do fluxo, do mais novo para o mais antigo.

**Saúde e alertas**

- **FR-021**: `GET /saude`, `GET /saude/series` e `GET /alertas` MUST usar o cálculo da spec 007, com o mesmo resultado do comando `saude`. A série MUST recusar com 422 mais de 24 h ou o fim antes do início. Os alertas MUST aceitar `estado` e `nivel` e paginar.

**Contrato**

- **FR-022**: Um teste MUST conferir que as rotas, os métodos e os status do serviço batem com `openapi/coletor-operacao.yaml`.

### Key Entities

- **Seção de configuração:** nome, versão, valor, atualizado em.
- **Registro do histórico:** seção ou chave, versão, ação, usuário, perfil, motivo, aprovador, proposta, `correlationId`, antes, depois, em.
- **Transmissora:** `organisationId`, nome, ativa, versão, atualizado em.
- **Registro de auditoria:** fluxo, ação, usuário, perfil, motivo, aprovador, proposta, `correlationId`, antes, depois, em.
- **Consulta de consentimentos:** um critério (pseudônimos com versão da chave, ou `consentId`), limite e cursor.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Nenhuma rota de `/api/v1` responde sem token; todas as rotas, métodos e status do serviço batem com o contrato.
- **SC-002**: A consulta de consentimentos responde em até 1 s no p95 com 100 mil consentimentos no local ([RNF14](../../docs/01-requisitos/requisitos.md#rnf14)).
- **SC-003**: Uma mudança de seção ou de transmissora vale em todas as instâncias em até 30 s, sem reiniciar.
- **SC-004**: De duas mudanças concorrentes na mesma versão, exatamente uma grava, e a outra recebe 412.
- **SC-005**: Toda escrita aparece no histórico ou na auditoria com o antes, o depois e os cinco cabeçalhos.
- **SC-006**: Nenhum log, trace ou métrica do teste de consulta contém o pseudônimo, o documento ou a conta.
- **SC-007**: Todos os cenários de `api-de-operacao.feature` passam.

## Assumptions

- O papel `operacao` roda junto com os outros no local; em produção, a orquestração escolhe onde.
- A reativação de bloqueados precisa do proxy configurado; sem ele, os bloqueados voltam `sem_resposta`.
- O token de serviço é um só valor configurado; a troca por mTLS interno é do time de infra ([Q15](../../docs/07-gerenciamento/perguntas.md#q15)).
- A lista de canais conhecidos vem da configuração do serviço; a entrega aos canais é da plataforma de alertas.
- O BFF decide o que cada perfil vê; o Coletor só registra o perfil.
- As mudanças de periodicidade da seção `fluxos` seguem as regras e os efeitos da spec 006.
