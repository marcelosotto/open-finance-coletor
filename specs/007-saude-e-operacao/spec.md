# Feature Specification: Saúde e operação

**Feature Branch**: `007-saude-e-operacao`

**Created**: 2026-11-25

**Status**: Draft

**Input**: User description: "Saúde e operação (UC10 aprovado): sinal de vida das instâncias, contagens por minuto, foto do minuto com trava, semáforo e motivo, tabela por transmissora, alertas abertos e resolvidos, comando `saude` na ferramenta. Só o lado do Coletor; a API HTTP do back-office é a spec 008. Nome curto: saude-e-operacao"

**Origem em `docs/`**:
- **Caso de uso:** [UC10](../../docs/01-requisitos/casos-de-uso/README.md#uc10), aprovado em 25/11/2026.
- **Regras:** [RN80](../../docs/01-requisitos/regras-de-negocio.md#rn80) a [RN83](../../docs/01-requisitos/regras-de-negocio.md#rn83) e [RN89](../../docs/01-requisitos/regras-de-negocio.md#rn89); a tabela de desfechos do [UC07](../../docs/01-requisitos/casos-de-uso/README.md#uc07) para a taxa de erro.
- **Operação:** o painel e a tabela de alertas do [guia de operação](../../docs/08-operacao/README.md).
- **Dados:** `instancias`, `fotos_de_saude`, `alertas` e `travas` do [modelo de dados](../../docs/04-dados/modelo-de-dados.md).
- **Cenários Gherkin:** [saude-do-coletor.feature](../../docs/01-requisitos/gherkin/saude-do-coletor.feature). O cenário da RN84 já está coberto pela spec 006.
- **Dependências:**
  - a [spec 002](../002-contrato-e-envio/spec.md): o buffer durável, os aceites e os descartes;
  - a [spec 003](../003-gateway-de-medicao/spec.md): as chamadas e os descartes do gateway;
  - a [spec 004](../004-estado-e-agendamento/spec.md): fluxos, fila, travas e o laço por transmissora;
  - a [spec 005](../005-coleta-e-limites/spec.md): os desfechos e as respostas da coleta;
  - a [spec 006](../006-falhas-e-reativacao/spec.md): quarentena, bloqueio e a ferramenta de operação.

## Clarifications

### Session 2026-11-25

Resolvidas pela documentação e pela aprovação do UC10, sem pergunta nova ao usuário:

- Q: O que é a taxa de erro? → A: na última hora, as coletas cujo desfecho conta falha na tabela do UC07 (`falha_transitoria`, `timeout`, `paginacao_recusada`, `parametro_invalido`) divididas pelas coletas terminadas; zero sem coleta.
- Q: "Nenhuma instância ativa" olha qual papel? → A: o papel `coleta`; a tabela de instâncias mostra todas.
- Q: Descarte em qual janela? → A: a última hora, como no Gherkin; do gateway ou do buffer da coleta.
- Q: Como medir o "Atraso de envio" sem o p99 de todas as instâncias? → A: o evento mais antigo do buffer da coleta com mais de 60 s; o p99 continua na métrica `coletor.envio.atraso` (guia de operação atualizado com o UC10).
- Q: Quem manda o alerta ao canal? → A: a plataforma de alertas, que lê os alertas do Coletor; o Coletor grava, abre e resolve.
- Q: Onde ficam os limites do semáforo? → A: na configuração do serviço; a mudança pela seção `semaforo` da API é da spec 008.
- Q: Quarentena em massa: "mais de 1% dos fluxos de uma transmissora numa hora" conta o quê? → A: as entradas em quarentena da última hora sobre o total de fluxos da transmissora.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Cada instância diz que está viva, e a parada aparece (Priority: P1) 🎯 MVP

Como operador, quero ver quais instâncias estão ativas e quais pararam, com a hora do último ciclo, para saber se há quem colete ([RN80](../../docs/01-requisitos/regras-de-negocio.md#rn80)).

**Why this priority**: sem instância de coleta ativa, nada é coletado e ninguém fica sabendo.

**Independent Test**: uma instância grava o sinal; outra com o sinal de 3 minutos atrás aparece parada; uma desligada de forma normal aparece parada na hora.

**Acceptance Scenarios**:

1. **Given** uma instância com o último sinal há 30 s, **Then** ela está ativa; **Given** o último sinal há 3 min, **Then** está parada.
2. **Given** uma instância de pé, **Then** ela grava o sinal de vida a cada 30 s, com o host, os papéis, a hora em que subiu e a hora do último ciclo.
3. **When** a instância é desligada de forma normal, **Then** ela grava a hora em que parou e conta como parada logo em seguida.

---

### User Story 2 - O operador vê o semáforo, o motivo e a tabela por transmissora (Priority: P1)

Como operador, quero pedir a saúde e ver o semáforo com o motivo, a tabela por transmissora, a captura, o envio, a base de transações e as instâncias, para saber em um minuto se tudo está em dia ([RN81](../../docs/01-requisitos/regras-de-negocio.md#rn81), [RN82](../../docs/01-requisitos/regras-de-negocio.md#rn82)).

**Why this priority**: é a pergunta do UC10.

**Independent Test**: com fluxos vencidos, coletas contadas, descartes e instâncias montados, o comando `saude` mostra a cor e o motivo esperados.

**Acceptance Scenarios**:

1. **Given** nenhuma instância de coleta ativa, **Then** o semáforo fica vermelho.
2. **Given** o Banco Lento com 2 h de atraso, **Then** vermelho; **Given** um descarte na última hora, **Then** vermelho.
3. **Given** o Banco Instável com 20 min de atraso, **Then** amarelo; **Given** taxa de erro de 7% na última hora, **Then** amarelo.
4. **Given** todas as transmissoras em dia e sem descartes, **Then** verde.
5. **Given** o Banco Lento com 2 h de atraso e o Banco Instável com 1 h 10 min, **Then** o motivo cita o Banco Lento e mais 1 transmissora.
6. **Then** a tabela mostra, por transmissora: vencidos, atraso, coletas da última hora, 429, 423 e 529, taxa de erro, quarentena, bloqueados e a cor da linha.
7. **Then** a saúde mostra o buffer durável da coleta (tamanho, idade do mais antigo e descartes por motivo), os descartes do gateway por motivo, as chamadas do gateway por resultado, os aceites e recusas por ingestor e a base de transações (gravadas e falhas na última hora).

---

### User Story 3 - Uma foto por minuto, de uma só instância, para os gráficos de 24 h (Priority: P2)

Como operador, quero a fila e o ritmo de cada minuto guardados por 30 dias, para ver os gráficos de 24 h, filtrados por transmissora ([RN83](../../docs/01-requisitos/regras-de-negocio.md#rn83)).

**Why this priority**: o semáforo mostra o agora; os gráficos mostram a tendência.

**Independent Test**: três instâncias tentam gravar o mesmo minuto e só existe uma foto; o pedido das fotos de um intervalo devolve a série.

**Acceptance Scenarios**:

1. **Given** 3 instâncias ativas, **When** vira o minuto, **Then** existe uma só foto daquele minuto.
2. **Then** a foto tem, por transmissora, os vencidos, o vencido mais antigo e as coletas do minuto, e o buffer da coleta com tamanho, idade do mais antigo e descartes.
3. **When** o operador pede as fotos de um intervalo de até 24 h, **Then** recebe uma linha por minuto, de todas as transmissoras somadas ou de uma só.
4. **When** o intervalo passa de 24 h ou o fim vem antes do início, **Then** o pedido é recusado.

---

### User Story 4 - Os alertas abrem e resolvem sozinhos (Priority: P2)

Como operador, quero que o Coletor abra um alerta quando uma condição do guia de operação começa e o resolva quando passa, com o nível da plataforma, para a plataforma de alertas avisar o canal certo ([RN89](../../docs/01-requisitos/regras-de-negocio.md#rn89)).

**Why this priority**: as specs anteriores só deixaram métricas e logs; sem alerta gravado, a plataforma não tem o que ler.

**Independent Test**: o Banco Lento passa de 60 min de atraso e o alerta "Atraso da coleta" abre no nível `amarelo`; a fila zera e ele resolve.

**Acceptance Scenarios**:

1. **Given** o vencido mais antigo do Banco Lento há mais de 60 min, **When** roda a conferência do minuto, **Then** abre um alerta `atraso_da_coleta` do Banco Lento, `amarelo`, `aberto`.
2. **Given** o mesmo alerta aberto, **When** a condição continua, **Then** não abre outro.
3. **Given** o alerta aberto, **When** a condição passa, **Then** ele fica `resolvido`, com a hora.
4. **Then** cada tipo do guia de operação abre com o nível da tabela: nenhuma instância ativa, descarte, envio desistido (vermelho); atraso de envio, ingestor recusando, atraso da coleta (amarelo); 422 de parâmetro, quarentena em massa (informativo).
5. **Then** nenhum alerta traz dado de cliente: só tipo, nível, estado, horas, transmissora e um detalhe com números.
6. **When** o operador pede os alertas abertos, filtrados por nível, **Then** recebe a lista do mais novo para o mais antigo.

---

### Edge Cases

- **Redis fora do ar:** as contagens por minuto se perdem até ele voltar; a coleta e o gateway não param por isso, e a saúde mostra zero nessas colunas.
- **Instância da foto cai no meio:** aquele minuto fica sem foto; no minuto seguinte, outra instância pega a trava.
- **Transmissora sem cadastro:** o motivo e a tabela usam o `organisationId`.
- **Transmissora sem fluxo vencido:** atraso zero.
- **Sem coleta na hora:** taxa de erro zero; uma transmissora parada aparece pelo atraso, não pela taxa.
- **Relógios diferentes entre instâncias:** o minuto da contagem e da foto é o do relógio de cada instância, truncado; uma diferença de segundos só muda em qual minuto a contagem cai.
- **Alerta aberto por uma instância e conferido por outra:** a abertura é única por tipo e transmissora enquanto o alerta estiver aberto.
- **Instância sem o papel `coleta`:** grava o sinal de vida e conta o que faz (gateway), mas não grava foto nem confere alertas.

## Requirements *(mandatory)*

### Functional Requirements

**Sinal de vida**

- **FR-001**: Cada instância MUST gravar o sinal de vida a cada 30 s, com o identificador da instância, o host, os papéis, a hora em que subiu, a hora do sinal e a hora do último ciclo de trabalho ([RN80](../../docs/01-requisitos/regras-de-negocio.md#rn80)).
- **FR-002**: No desligamento normal, a instância MUST gravar a hora em que parou.
- **FR-003**: Uma instância MUST contar como ativa só com sinal há até 2 minutos e sem hora de parada. Os sinais MUST sair sozinhos depois de 24 h sem atualização.

**Contagens**

- **FR-004**: As instâncias MUST somar, por minuto, num ponto comum a todas: por transmissora, as coletas terminadas, as que contam falha e as respostas 429, 423 e 529; as chamadas do gateway por resultado e os descartes do gateway por motivo; os aceites e as recusas por ingestor; as páginas gravadas e as falhas da base de transações. As contagens MUST expirar depois de 2 h.
- **FR-005**: Uma falha da contagem MUST NOT mudar a coleta, a chamada do gateway nem o envio: ela é logada e segue.

**Cálculo da saúde**

- **FR-006**: A saúde MUST mostrar, por transmissora: vencidos na fila, atraso (idade do vencido mais antigo), coletas da última hora, 429, 423 e 529 da última hora, taxa de erro, fluxos em quarentena, bloqueados e a cor da linha ([RN81](../../docs/01-requisitos/regras-de-negocio.md#rn81)).
- **FR-007**: A taxa de erro MUST ser as coletas que contam falha divididas pelas coletas terminadas na última hora, e zero sem coleta.
- **FR-008**: O semáforo MUST ser vermelho sem instância de coleta ativa, com atraso acima do limite vermelho (60 min) ou com descarte na última hora; amarelo com atraso acima do limite amarelo (15 min) ou taxa de erro acima de 5%; verde nos demais casos. A linha da transmissora MUST usar os limites de atraso e de taxa. Os limites MUST vir da configuração, com o amarelo abaixo do vermelho ([RN82](../../docs/01-requisitos/regras-de-negocio.md#rn82)).
- **FR-009**: O motivo MUST nomear o pior caso, com o nome da transmissora cadastrada ou o `organisationId`, e quantos outros casos estão na mesma cor, como "Banco Lento com 2 h de atraso (e mais 1 transmissora)". Verde MUST ter o motivo "Tudo em dia".
- **FR-010**: A saúde MUST mostrar também: o buffer durável da coleta (tamanho, idade do mais antigo, descartes da última hora por motivo); os descartes e as chamadas do gateway da última hora; os aceites e recusas por ingestor da última hora; a base de transações (gravadas e falhas na última hora); as instâncias ativas e paradas, com a hora do último ciclo; e a hora do cálculo.

**Foto do minuto**

- **FR-011**: A cada minuto, uma só instância com o papel `coleta` MUST gravar a foto do minuto anterior, protegida por uma trava por minuto ([RN83](../../docs/01-requisitos/regras-de-negocio.md#rn83)).
- **FR-012**: A foto MUST ter, por transmissora, os vencidos, o vencido mais antigo e as coletas do minuto, e o buffer da coleta com tamanho, idade do mais antigo e descartes do minuto. As fotos MUST sair sozinhas depois de 30 dias.
- **FR-013**: A leitura das fotos MUST aceitar um intervalo de até 24 h, com transmissora opcional, e devolver uma linha por minuto. Intervalo maior que 24 h ou invertido MUST ser recusado.

**Alertas**

- **FR-014**: Na mesma rodada da foto, a instância MUST conferir as condições do guia de operação e abrir o alerta que começou e resolver o que passou ([RN89](../../docs/01-requisitos/regras-de-negocio.md#rn89)):

  | Tipo | Quando | Nível |
  |---|---|---|
  | `nenhuma_instancia_ativa` | nenhuma instância de coleta ativa | `vermelho` |
  | `descarte` | descarte do gateway ou do buffer nos últimos 5 min | `vermelho` |
  | `envio_desistido` | descarte `envio_falhou` nos últimos 5 min | `vermelho` |
  | `atraso_de_envio` | evento mais antigo do buffer com mais de 60 s | `amarelo` |
  | `ingestor_recusando` | recusa por validação nos últimos 5 min | `amarelo` |
  | `atraso_da_coleta` | vencido mais antigo de uma transmissora acima de 60 min | `amarelo` |
  | `parametro_invalido` | 422 de parâmetro nos últimos 5 min | `informativo` |
  | `quarentena_em_massa` | entradas em quarentena de uma transmissora na última hora acima de 1% dos fluxos dela | `informativo` |

- **FR-015**: MUST existir no máximo um alerta aberto por tipo e transmissora. O alerta MUST guardar tipo, nível, estado (`aberto` ou `resolvido`), hora de abertura, hora de resolução, transmissora quando houver e um detalhe sem dado de cliente. Os resolvidos MUST sair sozinhos depois de 90 dias.
- **FR-016**: A abertura e a resolução MUST ser logadas com nome próprio e contadas por tipo e nível.

**Ferramenta**

- **FR-017**: A ferramenta de operação MUST ter o comando `saude`, que mostra o semáforo, o motivo, a tabela por transmissora, o envio, a captura, a base de transações e as instâncias; `saude series`, com o intervalo e a transmissora opcional; e `saude alertas`, com o nível opcional. A API do back-office (spec 008) MUST poder usar o mesmo cálculo.

### Key Entities

- **Instância:** identificador, host, papéis, subiu em, último sinal, último ciclo, parada em.
- **Contagem do minuto:** minuto e, por chave (transmissora, resultado, motivo, destino), a soma.
- **Foto de saúde:** minuto, por transmissora (vencidos, mais antigo, coletas), buffer (tamanho, idade, descartes).
- **Saúde:** semáforo, motivo, hora, linhas por transmissora, captura, envio, buffer, base de transações e instâncias.
- **Alerta:** tipo, nível, estado, transmissora, detalhe, aberto em, resolvido em.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Uma instância que para aparece como parada em até 2 minutos sem sinal, e na hora quando desligada de forma normal.
- **SC-002**: Os seis exemplos do semáforo do Gherkin dão a cor esperada, e o motivo cita o pior caso.
- **SC-003**: Com 3 instâncias por 10 minutos, existem exatamente 10 fotos, uma por minuto.
- **SC-004**: Um alerta abre em até 2 minutos depois de a condição começar e resolve em até 2 minutos depois de ela passar, sem alerta duplicado.
- **SC-005**: O comando `saude` responde em até 2 s com 100 mil fluxos no local.
- **SC-006**: Nenhum registro de saúde, foto ou alerta traz documento, conta, pseudônimo, token ou corpo.

## Assumptions

- As contagens por minuto vivem num ponto comum barato e efêmero; perdê-lo zera a última hora, sem efeito na coleta.
- Os nomes das transmissoras vêm da coleção `transmissoras`, cujo cadastro é da spec 008; antes dele, a saúde usa o `organisationId`.
- A entrega do alerta ao canal é da plataforma de alertas, que lê os alertas do Coletor pela API da spec 008.
- O p99 do atraso de envio continua só na métrica do OpenTelemetry.
- A captura no painel mostra as chamadas e descartes do gateway; o atraso acrescentado (p99) e as versões da biblioteca ficam nas métricas.
