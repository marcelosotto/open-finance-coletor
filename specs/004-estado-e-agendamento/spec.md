# Feature Specification: Estado e agendamento

**Feature Branch**: `004-estado-e-agendamento`

**Created**: 2026-11-25

**Status**: Draft

**Input**: User description: "Estado e agendamento: fluxos por recurso, eventos de consentimento com conferência periódica, claim e lease. Usar docs/ e agendamento-e-lease.feature. Nome curto: estado-e-agendamento"

**Origem em `docs/`**:
- **Casos de uso e requisitos:** [UC03](../../docs/01-requisitos/casos-de-uso/README.md#uc03), [UC04](../../docs/01-requisitos/casos-de-uso/README.md#uc04), [RF04](../../docs/01-requisitos/requisitos.md#rf04), [RF05](../../docs/01-requisitos/requisitos.md#rf05).
- **Regras:** [RN03a](../../docs/01-requisitos/regras-de-negocio.md#rn03a), [RN11](../../docs/01-requisitos/regras-de-negocio.md#rn11), [RN12](../../docs/01-requisitos/regras-de-negocio.md#rn12), [RN18](../../docs/01-requisitos/regras-de-negocio.md#rn18), [RN18a](../../docs/01-requisitos/regras-de-negocio.md#rn18a), [RN20](../../docs/01-requisitos/regras-de-negocio.md#rn20) a [RN23](../../docs/01-requisitos/regras-de-negocio.md#rn23), [RN66](../../docs/01-requisitos/regras-de-negocio.md#rn66), [RN71](../../docs/01-requisitos/regras-de-negocio.md#rn71), [RN72](../../docs/01-requisitos/regras-de-negocio.md#rn72), [RN76](../../docs/01-requisitos/regras-de-negocio.md#rn76), [RN77](../../docs/01-requisitos/regras-de-negocio.md#rn77).
- **Requisitos não funcionais:** [RNF05](../../docs/01-requisitos/requisitos.md#rnf05), [RNF06](../../docs/01-requisitos/requisitos.md#rnf06), [RNF08](../../docs/01-requisitos/requisitos.md#rnf08), [RNF11](../../docs/01-requisitos/requisitos.md#rnf11), [RNF12](../../docs/01-requisitos/requisitos.md#rnf12).
- **ADRs e contrato:** [ADR-002](../../docs/05-adr/ADR-002-stack-e-execucao-local.md), [ADR-010](../../docs/05-adr/ADR-010-gateway-de-medicao.md), [ADR-011](../../docs/05-adr/ADR-011-contrato-de-consentimentos.md) e o [contrato de consentimentos](../../docs/01-requisitos/contrato-de-consentimentos.md).
- **Modelo de dados:** coleções `consentimentos` e `fluxos` do [modelo de dados](../../docs/04-dados/modelo-de-dados.md).
- **Cenários Gherkin:** [agendamento-e-lease.feature](../../docs/01-requisitos/gherkin/agendamento-e-lease.feature).
- **Dependências:** a [spec 001](../001-fundacao-e-catalogo/spec.md) (MongoDB e ambiente local) e a [spec 003](../003-gateway-de-medicao/spec.md), cuja interface de registro de consentimentos passa a ter a implementação real.

## Clarifications

### Session 2026-11-25

- Q: Como a conferência deve ler a lista de consentimentos, e o que o Coletor faz com um consentimento ativo que some dela? → A: De hora em hora, só o que mudou (`atualizadoDesde`, com 10 min de folga). A lista inteira, uma vez por dia, na subida com a base vazia e depois da troca da chave. Só `REJECTED` revoga; um ausente da lista inteira é contado e alertado, sem bloqueio.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - O Coletor mantém a base de consentimentos da instituição (Priority: P1) 🎯 MVP

Como engenheira de plataforma, quero que o Coletor tenha uma cópia mínima e atual dos consentimentos da instituição, recebida por evento e conferida de hora em hora, para que o gateway e a coleta ativa saibam o banco, o cliente e o estado de cada consentimento sem perder nenhum ([UC03](../../docs/01-requisitos/casos-de-uso/README.md#uc03), [RN18](../../docs/01-requisitos/regras-de-negocio.md#rn18), [RN18a](../../docs/01-requisitos/regras-de-negocio.md#rn18a)).

**Why this priority**: sem a base, o gateway não sabe o banco nem o cliente das chamadas e nenhum fluxo pode ser criado.

**Independent Test**: publicar eventos de consentimento no tópico local, apagar alguns antes de chegarem e rodar a conferência contra a lista do Simulator, conferindo a base no fim.

**Acceptance Scenarios**:

1. **Given** o evento de autorização do consentimento de Mariana, **When** o Coletor o recebe, **Then** a base traz o consentimento com o `serverOrgId`, o `endpointUriPrefix`, as permissões, a expiração e o `documentHash` de Mariana com a versão da chave, e nenhum documento em claro.
2. **Given** o evento de criação do consentimento de João perdido, **When** roda a conferência, **Then** o consentimento de João aparece na base.
3. **Given** o consentimento de Mariana ativo na base e ausente da lista inteira, **When** roda a conferência diária, **Then** os fluxos dele continuam na fila, e a ausência é contada e alertada com o `consentId`.
4. **Given** a lista que falhou na segunda página, **When** roda a conferência, **Then** a falha é contada e alertada, e a conferência seguinte pede o mesmo `atualizadoDesde`.5. **Given** a revogação de Mariana já gravada, **When** chega atrasado o evento de autorização com `atualizadoEm` anterior, **Then** nada muda.
6. **Given** o mesmo evento entregue duas vezes, **When** o Coletor o processa, **Then** a base e os fluxos ficam como depois da primeira entrega.
7. **Given** um evento fora do contrato, **When** ele chega, **Then** é descartado com o motivo `evento_invalido`, contado e alertado, e o consumo segue.
8. **Given** duas instâncias no ar, **When** chega a hora da conferência, **Then** só uma delas chama a lista.
9. **Given** a última conferência que deu certo começou às 09:00 e só o consentimento de João mudou depois, **When** roda a conferência das 10:00, **Then** a lista é pedida com `atualizadoDesde` 08:50 e só o consentimento de João é regravado.

---

### User Story 2 - O gateway passa a usar a base real (Priority: P1)

Como time do Validador PCM, quero que o gateway da spec 003 descubra o banco e o cliente pela base de consentimentos real, no lugar do arquivo de teste ([RN03a](../../docs/01-requisitos/regras-de-negocio.md#rn03a), [ADR-010](../../docs/05-adr/ADR-010-gateway-de-medicao.md)).

**Why this priority**: o arquivo de teste não acompanha consentimentos novos, e a medição dos produtos depende disso.

**Independent Test**: criar um consentimento por evento e chamar o gateway com ele; depois revogar e chamar de novo.

**Acceptance Scenarios**:

1. **Given** um consentimento criado por evento, **When** o app chama o gateway com ele, **Then** o `chamada.capturada` sai com o `serverOrgId` e o `documentHash` da base.
2. **Given** um consentimento revogado, **When** o app chama o gateway com ele, **Then** a chamada é repassada e medida normalmente: a revogação só para a coleta ativa.
3. **Given** um consentimento que não está na base, **When** o app chama o gateway, **Then** o comportamento é o da spec 003: a chamada segue e o descarte `contexto_incompleto` é contado.
4. **Given** a troca da versão ativa da chave do pseudônimo, **When** passa a conferência seguinte, que roda logo depois da troca, **Then** a base traz os pseudônimos na versão nova.

---

### User Story 3 - Um fluxo por recurso, nascido da configuração (Priority: P1)

Como engenheira de plataforma, quero que cada recurso `AVAILABLE` de um consentimento `AUTHORISED` tenha um fluxo por fluxo ligado na configuração, e que só esses entrem na fila ([RN11](../../docs/01-requisitos/regras-de-negocio.md#rn11), [RN12](../../docs/01-requisitos/regras-de-negocio.md#rn12)).

**Why this priority**: os fluxos são a fila de trabalho da coleta ativa.

**Independent Test**: aplicar resultados conhecidos da API de Recursos a consentimentos conhecidos e conferir os fluxos criados, ligados e fora da fila.

**Acceptance Scenarios**:

1. **Given** um consentimento `AUTHORISED` com permissão de leitura de recursos, **When** ele chega, **Then** nasce o fluxo `recursos` desse consentimento, já vencido, para a coleta consultar a API de Recursos.
2. **Given** a API de Recursos com a conta de Mariana `AVAILABLE` e o fluxo `transacoes` de Contas ligado, **When** o resultado é aplicado, **Then** nasce um fluxo `transacoes` para a conta, já vencido.
3. **Given** as combinações consentimento `AUTHORISED` e recurso `AVAILABLE`, `AUTHORISED` e `TEMPORARILY_UNAVAILABLE`, e `REJECTED` e `AVAILABLE`, **Then** só a primeira põe o fluxo na fila.
4. **Given** um consentimento só com permissões cadastrais, **Then** nenhum fluxo de recurso é criado.
5. **Given** um fluxo novo ligado na configuração, **When** passam 30 s, **Then** a criação dos fluxos dele começou, sem reiniciar, e eles existem para todos os recursos que já estavam na base em até 10 minutos com 600.000 consentimentos.
6. **Given** um fluxo desligado na configuração, **When** passam 30 s, **Then** os fluxos dele saem da fila, sem serem apagados.
7. **Given** um recurso que some da API de Recursos, **When** o resultado é aplicado, **Then** o fluxo dele sai da fila.
8. **Given** um consentimento cuja expiração passou, **When** roda a conferência seguinte, **Then** os fluxos dele ficam bloqueados com o motivo `consentimento_vencido`.

---

### User Story 4 - Cada fluxo vencido com uma só instância (Priority: P1)

Como engenheira de plataforma, quero que as instâncias dividam os fluxos vencidos por claim e lease, sem duplicar e sem perder trabalho quando uma cai ([UC04](../../docs/01-requisitos/casos-de-uso/README.md#uc04), [RN20](../../docs/01-requisitos/regras-de-negocio.md#rn20), [RN21](../../docs/01-requisitos/regras-de-negocio.md#rn21)).

**Why this priority**: sem isso, duas instâncias chamam o mesmo banco duas vezes e gastam cota em dobro.

**Independent Test**: rodar duas ou mais instâncias contra o mesmo MongoDB com fluxos vencidos e uma execução falsa que registra quem pegou cada fluxo.

**Acceptance Scenarios**:

1. **Given** duas instâncias fazendo claim ao mesmo tempo e 100 fluxos vencidos, **Then** cada fluxo fica com uma só instância.
2. **Given** um fluxo sendo trabalhado há 3 minutos, **Then** o lease dele continua válido.
3. **Given** a instância caída com o fluxo em lease, **When** passam 2 minutos, **Then** outra instância pode pegá-lo, e a gravação atrasada da instância antiga é recusada e contada.
4. **Given** a execução de um fluxo terminada, **When** o resultado é gravado, **Then** o lease é liberado e o fluxo ganha o próximo vencimento.
5. **Given** nenhum fluxo vencido, **When** o laço acorda, **Then** ele espera o intervalo curto e tenta de novo, sem chamar nada.

---

### User Story 5 - Uma transmissora não segura as outras (Priority: P2)

Como engenheira de plataforma, quero que cada transmissora tenha o seu laço, para que um banco lento ou no limite não atrase os outros ([RN22](../../docs/01-requisitos/regras-de-negocio.md#rn22), [RN23](../../docs/01-requisitos/regras-de-negocio.md#rn23)).

**Why this priority**: é o que mantém a coleta no ritmo quando um banco degrada; importa quando a coleta da spec 005 chamar os bancos.

**Independent Test**: uma execução falsa que demora 10 s no Banco Lento e responde na hora no Banco Estável, conferindo o ritmo do Banco Estável.

**Acceptance Scenarios**:

1. **Given** o Banco Lento demorando 10 s por fluxo, **When** o Coletor trabalha, **Then** os fluxos do Banco Estável seguem no ritmo normal.
2. **Given** fluxos `bloqueado` e `em quarentena`, **Then** eles não entram no claim.
3. **Given** um consentimento com a expiração no passado, **Then** os fluxos dele não entram no claim, mesmo antes da conferência seguinte.

---

### Edge Cases

- **Base vazia na subida:** a lista inteira é lida logo, sem esperar a hora cheia. Se a base tem dados e a última conferência que deu certo começou há mais de 1 hora, a conferência do que mudou roda logo.
- **Consentimento que some da fonte:** não é bloqueado, porque só o `REJECTED` revoga. A ausência é alertada, e uma pessoa confere. Se ele estiver de fato revogado, a transmissora recusa a coleta, e a política de falha da spec 006 trata o caso.
- **Troca da versão ativa da chave:** a base não guarda o documento em claro, então os pseudônimos novos só saem quando o consentimento volta da fonte. A lista inteira é lida logo depois da troca. Até ela terminar, a base segue com a versão anterior, que continua `so-busca` ([RN77](../../docs/01-requisitos/regras-de-negocio.md#rn77)).
- **Tópico de eventos fora do ar:** o consumo tenta de novo, conta e alerta. A conferência cobre o que se perdeu.
- **Revogação de um consentimento com fluxo em lease:** o fluxo fica bloqueado; a gravação do resultado da instância que trabalhava nele não o desbloqueia.
- **Consentimento `AUTHORISED` de novo depois de `REJECTED`:** pela regra oficial, a rejeição é final. Uma versão mais nova em `AUTHORISED` com o mesmo `consentId` é tratada como evento fora do contrato e descartada.
- **Transmissora nova:** o laço dela começa no ciclo seguinte ao primeiro fluxo dela, sem reiniciar.
- **Execução da coleta:** o que acontece entre o claim e a gravação do resultado (janela, cota, TPM, paginação, token e a chamada à API de Recursos) é da spec 005. Esta spec entrega o ponto onde a execução se encaixa, e os testes usam uma execução falsa.

## Requirements *(mandatory)*

### Functional Requirements

**Base de consentimentos**

- **FR-001**: O Coletor MUST consumir os eventos de consentimento do tópico configurado, no formato do [contrato de consentimentos](../../docs/01-requisitos/contrato-de-consentimentos.md), com entrega pelo menos uma vez. O evento só é dado como lido depois de gravado na base.
- **FR-002**: Cada consentimento MUST ser gravado com `consentId`, `serverOrgId`, `endpointUriPrefix`, estado, permissões, expiração, `atualizadoEm`, `rejection`, `documentHash` com a versão da chave e, quando vierem, as contas com `accountHash` ([RN71](../../docs/01-requisitos/regras-de-negocio.md#rn71), [RN76](../../docs/01-requisitos/regras-de-negocio.md#rn76)). O documento e a conta em claro MUST NOT ser gravados nem logados.
- **FR-003**: Vale só a versão mais nova de cada consentimento, pelo `atualizadoEm`. Uma versão igual ou mais antiga MUST NOT mudar nada ([RN18a](../../docs/01-requisitos/regras-de-negocio.md#rn18a)).
- **FR-004**: Um evento fora do contrato MUST ser descartado com o motivo `evento_invalido`, contado e alertado, sem parar o consumo ([RN66](../../docs/01-requisitos/regras-de-negocio.md#rn66)).
- **FR-005**: A conferência MUST rodar numa só instância por vez, seguindo o `links.next` como veio, de dois jeitos:
  - **de hora em hora** (configurável): só o que mudou, com `atualizadoDesde` igual ao início da última conferência que deu certo menos 10 minutos (configurável). Também roda logo na subida quando a última conferência que deu certo tiver mais de 1 hora;
  - **lista inteira**: uma vez por dia (horário configurável, padrão 03:00), logo na subida com a base vazia e depois da troca da chave (FR-007).
- **FR-006**: A conferência MUST criar o que falta e atualizar o que mudou, pela regra da FR-003. Só o estado que veio da fonte revoga: um consentimento ativo na base e ausente da lista inteira MUST NOT ser bloqueado, e a ausência MUST ser contada e alertada com o `consentId`. Uma lista que falhou no meio MUST ser contada e alertada e MUST NOT avançar o início da última conferência que deu certo.
- **FR-007**: A troca da versão ativa da chave MUST disparar a leitura da lista inteira logo em seguida, que regrava os pseudônimos na versão nova.
- **FR-008**: A leitura do evento e da lista MUST ficar atrás de uma interface, para o formato real poder mudar sem mexer no resto ([ADR-011](../../docs/05-adr/ADR-011-contrato-de-consentimentos.md)).
- **FR-009**: O registro de consentimentos do gateway (spec 003) MUST passar a ler esta base, com o cache que já tem. O arquivo de teste deixa de ser a fonte do Coletor no ambiente local.

**Fluxos**

- **FR-010**: Um consentimento `AUTHORISED` com permissão de leitura de recursos MUST ganhar o fluxo `recursos`, já vencido, cuja execução (spec 005) consulta a API de Recursos. A periodicidade padrão dele é diária ([RN11](../../docs/01-requisitos/regras-de-negocio.md#rn11)).
- **FR-011**: O Coletor MUST oferecer o passo que aplica o resultado da API de Recursos: para cada recurso de uma família permitida pelo consentimento, um fluxo por fluxo ligado na configuração, já vencido, com o status do recurso. Um recurso que sumiu do resultado MUST sair da fila. Dados Cadastrais MUST NOT gerar fluxo de recurso.
- **FR-012**: Os fluxos ligados e a periodicidade de cada um MUST vir da configuração, com o padrão da [tabela de fluxos](../../docs/01-requisitos/regras-de-negocio.md#fluxos-da-coleta-ativa), e começar a valer em até 30 s, sem reiniciar. Desligar um fluxo MUST tirá-lo da fila em até 30 s, sem apagar. Ligar um fluxo MUST criar, em lotes, os fluxos para os recursos já conhecidos, em até 10 minutos para 600.000 consentimentos. O fluxo `recursos` não é configurável: existe sempre (FR-010) ([RN12](../../docs/01-requisitos/regras-de-negocio.md#rn12), [RNF12](../../docs/01-requisitos/requisitos.md#rnf12)).
- **FR-013**: Uma revogação, ou a expiração do consentimento, MUST bloquear todos os fluxos dele, com o motivo (`consentimento_revogado` ou `consentimento_vencido`). A revogação bloqueia ao chegar. A expiração tira o fluxo do claim na hora, pelo `expiraEm`, e a conferência seguinte grava o bloqueio. A gravação de um resultado depois do bloqueio MUST NOT desbloquear o fluxo ([RN18](../../docs/01-requisitos/regras-de-negocio.md#rn18)).
- **FR-014**: Criar o mesmo fluxo duas vezes MUST NOT gerar dois fluxos: o fluxo é único por recurso e fluxo.

**Agendamento, claim e lease**

- **FR-015**: Cada instância MUST ter um laço por transmissora com fluxos, inclusive as que aparecem com ela no ar ([RN22](../../docs/01-requisitos/regras-de-negocio.md#rn22)).
- **FR-016**: O claim MUST pegar até N fluxos da transmissora (padrão 50, configurável), só vencidos, ativos, de consentimento `AUTHORISED` e não vencido, de recurso `AVAILABLE` e sem lease válido. A escolha e a gravação do lease MUST ser atômicas, para dois claims simultâneos nunca pegarem o mesmo fluxo ([RN20](../../docs/01-requisitos/regras-de-negocio.md#rn20), [RN23](../../docs/01-requisitos/regras-de-negocio.md#rn23)).
- **FR-017**: O lease MUST durar 2 minutos (configurável), levar a identificação da instância e um número que só cresce, e ser renovado a cada 30 s enquanto a instância trabalha.
- **FR-018**: A gravação do resultado MUST valer só se o lease ainda for da instância, com o mesmo número. Uma gravação recusada MUST ser contada, e o resultado dela descartado ([RN21](../../docs/01-requisitos/regras-de-negocio.md#rn21)).
- **FR-019**: Ao gravar o resultado, o Coletor MUST liberar o lease e marcar o próximo vencimento pela periodicidade do fluxo.
- **FR-020**: Sem fluxo vencido, o laço MUST esperar um intervalo curto (padrão 5 s, configurável) antes do claim seguinte.
- **FR-021**: A execução de um fluxo MUST ficar atrás de uma interface. Esta spec entrega o agendador, o claim, o lease e a gravação do resultado; a execução real é da spec 005. Sem execução registrada, o laço de claim não roda.

**Operação**

- **FR-022**: A base de consentimentos, a conferência e o agendador MUST gerar métricas: eventos lidos e descartados por motivo, duração e falhas da conferência, consentimentos por estado, fluxos vencidos por transmissora, claims, leases renovados, leases vencidos e gravações recusadas ([RNF05](../../docs/01-requisitos/requisitos.md#rnf05)).
- **FR-023**: O consumo de eventos e a conferência MUST rodar com o papel `coleta`. O gateway só lê a base.
- **FR-024**: No ambiente local, o `docker compose` MUST subir o tópico de consentimentos no Redpanda, uma ferramenta que publica eventos de teste e o Simulator como fonte da lista ([RNF11](../../docs/01-requisitos/requisitos.md#rnf11)).

**Cenários Gherkin**

- **FR-025**: Os cenários de `agendamento-e-lease.feature` das regras RN11, RN12, RN18, RN18a e RN20 a RN23 MUST rodar no CI. Os das regras RN10, RN13 a RN17 e RN19 MUST ser marcados `@spec-005`.

### Key Entities

- **Consentimento**: `consentId`, transmissora (`serverOrgId` e `endpointUriPrefix`), estado, permissões, expiração, `atualizadoEm`, `rejection`, `documentHash` com a versão da chave, contas com `accountHash` e quando foi conferido.
- **Recurso**: um item da API de Recursos de um consentimento: família, identificador e status.
- **Fluxo**: um recurso × um fluxo da configuração (ou o fluxo `recursos` do consentimento). Tem estado (`ativo`, `desligado`, `bloqueado`, `em_quarentena`), motivo, próximo vencimento, periodicidade e lease (instância, número e validade).
- **Lease**: a posse temporária de um fluxo por uma instância, com o número que separa a posse atual das antigas.
- **Configuração de fluxos**: fluxos ligados por família e periodicidade de cada um.
- **Conferência**: o tipo (do que mudou ou lista inteira), o início, o fim, o resultado e o `atualizadoDesde` usado. O início da última que deu certo define o `atualizadoDesde` da seguinte.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Com 3 instâncias e 10.000 fluxos vencidos, 0 fluxos são trabalhados por duas instâncias ao mesmo tempo.
- **SC-002**: Um fluxo cuja instância caiu volta a ser trabalhado em até 2 minutos e 10 segundos, e 100% das gravações atrasadas são recusadas.
- **SC-003**: Uma revogação recebida por evento tira os fluxos do consentimento da fila em até 10 segundos; uma revogação cujo evento se perdeu, em até 1 hora e 10 minutos.
- **SC-004**: Uma leitura da lista inteira com 600.000 consentimentos termina em até 30 minutos. Uma conferência de hora em hora com até 10.000 consentimentos mudados termina em até 1 minuto.
- **SC-005**: Com o Banco Lento levando 10 s por fluxo, os fluxos vencidos do Banco Estável são pegos em até 10 segundos depois do vencimento.
- **SC-006**: Um teste que percorre a base, os logs e os traces depois de eventos e conferências com documentos e contas conhecidos encontra 0 valores em claro.
- **SC-007**: Uma mudança na configuração de fluxos começa a valer em até 30 s em 100% das vezes, sem reiniciar. Um fluxo desligado sai da fila em até 30 s, e um fluxo ligado existe para todos os recursos conhecidos em até 10 minutos com 600.000 consentimentos.

## Assumptions

- O sistema de consentimentos segue o contrato proposto pelo Coletor até a [Q20](../../docs/07-gerenciamento/perguntas.md#q20) ser respondida. No ambiente local, o Simulator atende a lista em `/admin/proxy/consentimentos`, numa mudança feita no repositório dele, e uma ferramenta do Coletor publica os eventos.
- A chamada à API de Recursos, o token do consentimento, a cota, o TPM e a janela são da spec 005. Até lá, nenhum fluxo é executado em produção.
- A política de falha, a quarentena e a reativação são da spec 006. Esta spec só respeita os estados `bloqueado` e `em_quarentena` no claim.
- A saúde por transmissora e o sinal de vida das instâncias são da spec da saúde ([RN80](../../docs/01-requisitos/regras-de-negocio.md#rn80), [RN81](../../docs/01-requisitos/regras-de-negocio.md#rn81)).
- A configuração de fluxos vem da configuração do Coletor, relida em até 30 s, como o filtro do MQD da spec 003. A mudança pela API de operação, com histórico e `ETag`, é da spec 008.
- A conferência da periodicidade contra a cota ([RN17](../../docs/01-requisitos/regras-de-negocio.md#rn17)) depende da cota e entra na spec 005.
- Os índices e as coleções seguem o [modelo de dados](../../docs/04-dados/modelo-de-dados.md), com gravação confirmada pela maioria.
