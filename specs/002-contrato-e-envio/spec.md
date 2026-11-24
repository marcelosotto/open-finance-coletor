# Feature Specification: Contrato e envio

**Feature Branch**: `002-contrato-e-envio`

**Created**: 2026-11-24

**Status**: Draft

**Input**: User description: "Contrato e envio: eventos, JSON Schema, eventId, buffer por destino (memória e durável), enviador com retry e backpressure para os ingestores do Validador MQD e do Validador PCM. Usar docs/ e os .feature envio-aos-ingestores e contrato-de-envio. Nome curto: contrato-e-envio"

**Origem em `docs/`**: [UC09](../../docs/01-requisitos/casos-de-uso/README.md#uc09), [UC14](../../docs/01-requisitos/casos-de-uso/README.md#uc14), [contrato de envio 0.5.0](../../docs/01-requisitos/contrato-de-envio.md), [RN05](../../docs/01-requisitos/regras-de-negocio.md#rn05), [RN09](../../docs/01-requisitos/regras-de-negocio.md#rn09), [RN16](../../docs/01-requisitos/regras-de-negocio.md#rn16), [RN60](../../docs/01-requisitos/regras-de-negocio.md#rn60) a [RN66](../../docs/01-requisitos/regras-de-negocio.md#rn66), [RN64a](../../docs/01-requisitos/regras-de-negocio.md#rn64a), [RN73](../../docs/01-requisitos/regras-de-negocio.md#rn73), [RN74](../../docs/01-requisitos/regras-de-negocio.md#rn74), [RN76](../../docs/01-requisitos/regras-de-negocio.md#rn76), [RNF01](../../docs/01-requisitos/requisitos.md#rnf01), [RNF03](../../docs/01-requisitos/requisitos.md#rnf03), [RNF04](../../docs/01-requisitos/requisitos.md#rnf04), [RNF05](../../docs/01-requisitos/requisitos.md#rnf05), [RNF13](../../docs/01-requisitos/requisitos.md#rnf13), [PR04](../../docs/00-visao-geral/premissas.md#pr04), [PR05](../../docs/00-visao-geral/premissas.md#pr05), [ADR-001](../../docs/05-adr/ADR-001-um-ingestor-por-modulo.md), [ADR-005](../../docs/05-adr/ADR-005-buffer-de-envio.md). Cenários Gherkin: [contrato-de-envio.feature](../../docs/01-requisitos/gherkin/contrato-de-envio.feature) e [envio-aos-ingestores.feature](../../docs/01-requisitos/gherkin/envio-aos-ingestores.feature).

## Clarifications

### Session 2026-11-24

- Q: Quando o envio de uma página falha e é repetido, a página seguinte da mesma paginação espera essa repetição ser aceita, ou pode sair antes? → A: Espera. O próximo evento do mesmo `correlationId` só sai depois do aceite do anterior; os eventos de uma paginação ficam com uma única instância, e paginações diferentes seguem em paralelo.
- Q: Como o Coletor se autentica nos ingestores nesta spec? → A: Por enquanto, sem autenticação. A credencial de cada destino fica opcional na configuração, e o token de serviço e o mTLS interno entram numa spec seguinte, quando o time de infra definir o cofre e os certificados ([Q15](../../docs/07-gerenciamento/perguntas.md#q15)).
- Q: Com o ingestor fora do ar ou respondendo um erro não esperado, por quanto tempo o Coletor repete o envio a partir do buffer? → A: Por tempo, curto: no máximo 15 minutos (configurável), com espera crescente para não insistir sem parar, e o erro é logado. Dentro do prazo, só o envio é repetido; a transmissora não é chamada de novo. Passado o prazo, desiste: descarta com o motivo `envio_falhou`, gera alerta crítico, e na coleta ativa a coleta daquele fluxo fica como não finalizada e é refeita no próximo ciclo. Atualizados em `docs/`: RN62, RN63, RN64a, UC09, contrato, ADR-005, modelo de dados, riscos e alertas de operação.
- Q: Depois do aceite, o Coletor pode guardar um registro mínimo dele na coleta ativa? → A: Sim, só `eventId`, destino, `correlationId` e hora, sem dado do evento, até a coleta terminar ou ser marcada como não finalizada (RN62 ganhou essa ressalva).

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Eventos no formato do contrato (Priority: P1)

Como time do Validador MQD e do Validador PCM, quero receber eventos com envelope, campos e versão previsíveis, validados contra um JSON Schema publicado, para receber no meu ingestor sem conhecer o Coletor por dentro ([PR05](../../docs/00-visao-geral/premissas.md#pr05), [UC14](../../docs/01-requisitos/casos-de-uso/README.md#uc14)).

**Why this priority**: o contrato é a única interface entre o Coletor e os Validadores. A captura (spec 003) e a coleta ativa (spec 005) só montam eventos que já existem aqui.

**Independent Test**: montar um evento de cada tipo com dados de teste, validar contra o JSON Schema da versão 0.5.0 e conferir que um evento com campo obrigatório faltando, ou com campo proibido, é recusado.

**Acceptance Scenarios**:

1. **Given** qualquer evento montado pelo Coletor, **When** ele é validado, **Then** tem `eventId`, `eventType`, `schemaVersion`, `source`, `environment`, `producer` e `producedAt`, e passa no JSON Schema da sua versão.
2. **Given** um `chamada.capturada`, **When** é validado, **Then** traz os campos do Validador PCM, sem corpo e sem query string ([RN73](../../docs/01-requisitos/regras-de-negocio.md#rn73)).
3. **Given** um `resposta.capturada` com corpo de 478 KB, **When** é montado, **Then** o corpo vai inteiro, sem truncar, com a query string e os dois `x-fapi-interaction-id`.
4. **Given** um `paginacao.concluida`, **When** é validado, **Then** traz o `correlationId`, o `firstFapiInteractionId` e a lista das páginas com os identificadores de cada uma.
5. **Given** o mesmo fato montado duas vezes, **When** os `eventId` são comparados, **Then** são iguais; fatos diferentes têm `eventId` diferentes ([RN61](../../docs/01-requisitos/regras-de-negocio.md#rn61)).
6. **Given** um ingestor falso que valida pela versão 0.4.0, **When** recebe um evento 0.5.0 com `accountHash`, **Then** aceita o evento e ignora o campo.

---

### User Story 2 - Enviar cada evento ao ingestor certo, pelo menos uma vez (Priority: P1)

Como time de cada Validador, quero receber cada evento destinado a mim pelo menos uma vez, em lotes, sem que um ingestor lento ou fora do ar segure o outro ([UC09](../../docs/01-requisitos/casos-de-uso/README.md#uc09), [RN62](../../docs/01-requisitos/regras-de-negocio.md#rn62), [RN63](../../docs/01-requisitos/regras-de-negocio.md#rn63)).

**Why this priority**: sem o envio, nenhum evento sai do Coletor. É o comportamento central desta spec.

**Independent Test**: enfileirar eventos dos três tipos contra dois ingestores falsos, fazer um deles responder cada código do contrato e conferir o que chegou a cada um, o que ficou no buffer e o que foi para o descarte.

**Acceptance Scenarios**:

1. **Given** eventos dos três tipos no buffer, **When** são enviados, **Then** `chamada.capturada` vai só ao ingestor do Validador PCM, e `resposta.capturada` e `paginacao.concluida` vão só ao do Validador MQD.
2. **Given** o lote configurado com 5.000 eventos, 5 MB ou 1 s, **When** acontece o primeiro desses três, **Then** o lote é enviado.
3. **Given** um lote enviado, **When** o ingestor confirma o aceite, **Then** os eventos aceitos saem do buffer e o aceite fica registrado por destino.
4. **Given** um lote enviado, **When** o ingestor responde 503 sem `Retry-After`, 500, uma resposta não esperada (como 403 ou 404) ou há falha de rede, **Then** o erro é logado, o lote continua no buffer e é repetido com espera exponencial a partir de 1 s, teto de 60 s e variação aleatória, por no máximo 15 minutos. **When** o prazo de envio acaba sem aceite, **Then** os eventos saem do buffer e vão para o descarte com o motivo `envio_falhou`, com alerta crítico.
5. **Given** um lote de 500 eventos, **When** o ingestor recusa 2 por validação, **Then** os 498 aceitos saem do buffer, e os 2 recusados vão para o descarte com o motivo, sem nova tentativa e com alerta.
6. **Given** um lote de 500 eventos, **When** o ingestor do Validador PCM responde 400 com 2 recusados por posição, **Then** só os 2 vão para o descarte e os 498 contam como aceitos. **When** o ingestor responde 400 sem a lista, **Then** o lote inteiro vai para o descarte com o motivo `lote_invalido`, sem nova tentativa e com alerta.
7. **Given** o ingestor do Validador PCM responde 401, **When** o envio continua, **Then** os eventos ficam no buffer, o envio ao Validador PCM pausa com alerta crítico, a credencial é testada de novo em 5 minutos, e o envio ao Validador MQD segue.
8. **Given** um lote de 1.000 eventos, **When** o ingestor responde 413, **Then** o lote é reenviado como dois lotes de 500. Um evento que sozinho recebe 413 vai para o descarte com o motivo `evento_grande_demais`.
9. **Given** o ingestor do Validador MQD responde 429 com `Retry-After` 10, **When** o envio continua, **Then** nada é enviado ao Validador MQD antes de 10 s, e o envio ao Validador PCM não muda.
10. **Given** uma paginação de 3 páginas, **When** os eventos são enviados, **Then** as páginas 1, 2 e 3 chegam nessa ordem, e `paginacao.concluida` chega depois da página 3, mesmo que a página 2 precise ser repetida ([RN65](../../docs/01-requisitos/regras-de-negocio.md#rn65)).
11. **Given** o aceite de um lote se perdeu, **When** o lote é reenviado, **Then** os `eventId` são os mesmos do primeiro envio.

---

### User Story 3 - Buffer durável da coleta ativa (Priority: P2)

Como Coletor, quero que os eventos da coleta ativa esperem o envio num buffer durável, para que a queda de uma instância não perca evento e para que a coleta desacelere quando os ingestores não dão conta ([RNF04](../../docs/01-requisitos/requisitos.md#rnf04), [RN64](../../docs/01-requisitos/regras-de-negocio.md#rn64), [ADR-005](../../docs/05-adr/ADR-005-buffer-de-envio.md)).

**Why this priority**: a coleta ativa só chega na spec 005, mas o buffer e o registro do aceite por destino precisam existir antes, para ela avançar a data coberta com segurança ([RN16](../../docs/01-requisitos/regras-de-negocio.md#rn16)).

**Independent Test**: gravar 1.000 eventos no buffer durável, derrubar o processo antes do envio, subir de novo e conferir que os 1.000 chegam ao ingestor falso.

**Acceptance Scenarios**:

1. **Given** 1.000 eventos gravados no buffer durável, **When** a instância cai antes de enviar, **Then** os 1.000 são enviados depois que uma instância volta.
2. **Given** duas instâncias usando o mesmo buffer durável, **When** as duas enviam, **Then** cada evento é enviado por uma só, salvo o reenvio depois de uma falha, que o `eventId` torna seguro.
3. **Given** o buffer durável acima do limite configurado, **When** a coleta pergunta se pode seguir, **Then** recebe o sinal para desacelerar, e o sinal some quando o buffer volta abaixo do limite.
4. **Given** um evento aceito por um ingestor e ainda não pelo outro, **When** se consulta o aceite, **Then** o registro mostra o aceite por destino.
5. **Given** uma página da coleta ativa sem aceite por 15 minutos, **When** o envio desiste, **Then** a coleta recebe o aviso de desistência daquele `correlationId`, para marcar a coleta como não finalizada, e a transmissora não é chamada de novo nesse momento.
6. **Given** o ingestor volta 5 minutos depois de cair, **When** o envio é retomado, **Then** os eventos saem do buffer durável, sem nova coleta.

---

### User Story 4 - Buffer em memória nos sistemas da instituição (Priority: P2)

Como sistema da instituição que usa a biblioteca, quero enfileirar eventos sem nunca esperar o envio, com uma fila pequena por destino, para que o envio não pese na chamada observada ([RN05](../../docs/01-requisitos/regras-de-negocio.md#rn05), [PR04](../../docs/00-visao-geral/premissas.md#pr04), [RNF01](../../docs/01-requisitos/requisitos.md#rnf01)).

**Why this priority**: a captura da spec 003 depende dele. Aqui ele nasce e é testado sozinho.

**Independent Test**: com o ingestor falso fora do ar, enfileirar até encher a fila de um destino e conferir que enfileirar não espera, que o excedente é descartado e contado, e que o outro destino segue.

**Acceptance Scenarios**:

1. **Given** a fila de um destino cheia, **When** chega um evento novo, **Then** o evento mais novo é descartado com o motivo `fila_cheia`, e quem enfileirou não espera.
2. **Given** a fila do Validador MQD cheia, **When** chega um `chamada.capturada`, **Then** ele entra na fila do Validador PCM normalmente.

---

### User Story 5 - Perda e atraso visíveis (Priority: P2)

Como operação, quero que todo descarte seja contado por motivo e alertado, e que a desistência do envio depois do prazo gere alerta crítico, para que não exista perda silenciosa ([RN66](../../docs/01-requisitos/regras-de-negocio.md#rn66), [RN64a](../../docs/01-requisitos/regras-de-negocio.md#rn64a), [RNF05](../../docs/01-requisitos/requisitos.md#rnf05)).

**Why this priority**: é o que torna aceitável a perda sem contagem exata do buffer em memória e o descarte por validação.

**Independent Test**: provocar um descarte de cada motivo, inclusive a desistência depois de 15 minutos, e conferir a métrica e o alerta de cada um.

**Acceptance Scenarios**:

1. **Given** um evento descartado por `fila_cheia`, `buffer_cheio`, `recusado_ingestor`, `lote_invalido`, `evento_grande_demais` ou `envio_falhou`, **When** a métrica é lida, **Then** a contagem daquele motivo soma 1, e sai um alerta em até 5 minutos.
2. **Given** um `chamada.capturada` no buffer há 15 minutos e 1 segundo sem aceite, **When** o Coletor avalia o buffer, **Then** o evento não está mais no buffer, e existe um alerta crítico de envio desistido.

---

### Edge Cases

- **Corpo maior que o lote:** vai sozinho num lote. Acima do teto absoluto, o evento sai sem corpo e com `bodySkipReason` `corpo_grande_demais` ([RN74](../../docs/01-requisitos/regras-de-negocio.md#rn74)). Não é descarte.
- **Ingestor responde 202 sem a lista de recusados:** o lote inteiro conta como aceito.
- **Resposta de aceite parcial com posição fora do lote:** a resposta é tratada como falha do ingestor, o lote é repetido, e o caso gera alerta.
- **`Retry-After` em data em vez de segundos, ou maior que o teto de 60 s:** vale o pedido do ingestor, sem o teto de 60 s, mas dentro do prazo de envio de 15 minutos.
- **Ingestor fora do ar por mais de 15 minutos no tráfego dos produtos:** os eventos daquele período são descartados como `envio_falhou`, contados e alertados. Não há nova coleta, porque a chamada observada não se repete.
- **Instância cai no meio do envio, depois do aceite e antes de tirar o evento do buffer durável:** o evento é reenviado, e o ingestor deduplica pelo `eventId`.
- **Página de uma paginação em repetição:** as páginas seguintes e o `paginacao.concluida` do mesmo `correlationId` esperam o aceite dela; as outras paginações seguem.
- **Página recusada pelo ingestor por validação:** vai para o descarte, e a paginação segue com a próxima página, porque a recusa é o aceite final daquele evento.
- **Credencial trocada enquanto o destino está pausado por 401:** o próximo teste, em até 5 minutos, retoma o envio. O que passou do prazo de envio já foi descartado.
- **Configuração sem URL de um dos ingestores:** o Coletor não fica pronto e diz qual destino falta.

## Requirements *(mandatory)*

### Functional Requirements

**Eventos e contrato**

- **FR-001**: O Coletor MUST montar os três eventos do [contrato de envio](../../docs/01-requisitos/contrato-de-envio.md) 0.5.0, `chamada.capturada`, `resposta.capturada` e `paginacao.concluida`, com o envelope comum e os campos de cada um, com os nomes oficiais da PCM onde existem ([PR01](../../docs/00-visao-geral/premissas.md#pr01)).
- **FR-002**: Cada evento MUST ter um JSON Schema por versão do contrato, publicado no repositório do Coletor. O CI MUST validar contra ele todo evento produzido nos testes.
- **FR-003**: O `eventId` MUST ser determinístico: UUID v5 de `eventType` + `captureId`, ou de `eventType` + `correlationId` em `paginacao.concluida` ([RN61](../../docs/01-requisitos/regras-de-negocio.md#rn61)).
- **FR-004**: `chamada.capturada` MUST NOT levar corpo, query string, URL com host, documento em claro nem credencial ([RN73](../../docs/01-requisitos/regras-de-negocio.md#rn73)). `resposta.capturada` MUST levar o corpo inteiro, sem truncar, salvo acima do teto absoluto, quando sai com `bodySkipReason` ([RN74](../../docs/01-requisitos/regras-de-negocio.md#rn74)).
- **FR-005**: `environment` MUST vir da configuração da implantação ([RN09](../../docs/01-requisitos/regras-de-negocio.md#rn09)), e `producer` MUST trazer o sistema, a versão da biblioteca e a instância.
- **FR-006**: Os campos opcionais `documentHash`, `accountHash` e `hmacKeyVersion` MUST estar no JSON Schema. O cálculo dos pseudônimos fica para a spec 003 ([RN76](../../docs/01-requisitos/regras-de-negocio.md#rn76)).

**Destinos e lotes**

- **FR-007**: `chamada.capturada` MUST ir só ao ingestor do Validador PCM; `resposta.capturada` e `paginacao.concluida` MUST ir só ao do Validador MQD ([RN60](../../docs/01-requisitos/regras-de-negocio.md#rn60)).
- **FR-008**: Cada destino MUST ter a sua fila e o seu envio. Um destino lento, fora do ar ou pausado MUST NOT atrasar o outro.
- **FR-009**: O lote MUST fechar com 5.000 eventos, 5 MB ou 1 s, o que vier primeiro, com os três valores configuráveis, e ir como array JSON comprimido com gzip em `POST {urlDoIngestor}/ingestao/v1/{eventType}`.
- **FR-010**: A URL de cada ingestor MUST vir da configuração ([RNF13](../../docs/01-requisitos/requisitos.md#rnf13)). Nesta spec o envio é sem autenticação, e a credencial fica opcional na configuração; quando houver, MUST NOT aparecer em log, métrica ou trace. O token de serviço e o mTLS interno ficam para uma spec seguinte ([Q15](../../docs/07-gerenciamento/perguntas.md#q15)).
- **FR-011**: Dentro de uma paginação, as páginas MUST chegar ao ingestor na ordem em que chegaram ao buffer, e `paginacao.concluida` depois da última ([RN65](../../docs/01-requisitos/regras-de-negocio.md#rn65)). O próximo evento do mesmo `correlationId` MUST sair só depois do aceite do anterior, e os eventos de uma paginação MUST ficar com uma única instância. Paginações diferentes e eventos sem `correlationId` seguem em paralelo. Não há ordem global.

**Respostas do ingestor**

- **FR-012**: Um evento MUST sair do buffer só com o aceite do ingestor ou com o fim do prazo de envio (FR-017). Na coleta ativa, o aceite MUST ficar registrado por destino, só com `eventId`, destino, `correlationId` e hora, até a coleta terminar ou ser marcada como não finalizada ([RN62](../../docs/01-requisitos/regras-de-negocio.md#rn62)).
- **FR-013**: No aceite parcial, os aceitos MUST sair do buffer, e os recusados MUST ir para o descarte com o motivo `recusado_ingestor` e o motivo do ingestor, sem nova tentativa e com alerta ([RN63](../../docs/01-requisitos/regras-de-negocio.md#rn63)).
- **FR-014**: Numa resposta 400, o Coletor MUST ler o corpo. Com a lista dos recusados por posição, MUST tratar como aceite parcial, como no FR-013. Sem a lista, MUST mandar o lote inteiro para o descarte com o motivo `lote_invalido`, sem nova tentativa e com alerta. O motivo: o Validador PCM usa o 400 com a lista para o aceite parcial, e o Validador MQD usa o 202 ([D19](../../docs/01-requisitos/contrato-de-envio.md#divergencias)).
- **FR-015**: Mesmo sem autenticação nesta spec, numa resposta 401 o Coletor MUST manter os eventos no buffer, pausar o envio àquele destino com alerta crítico e testar a credencial de novo a cada 5 minutos (configurável).
- **FR-016**: Numa resposta 413, o Coletor MUST dividir o lote ao meio e reenviar. Um evento que sozinho recebe 413 MUST ir para o descarte com o motivo `evento_grande_demais`.
- **FR-017**: Em 429, 503, 5xx, falha de rede ou resposta não esperada, o Coletor MUST logar o erro e repetir o lote com espera exponencial a partir de 1 s, teto de 60 s e variação aleatória, por no máximo 15 minutos (configurável) desde a entrada do evento no buffer. Com `Retry-After`, MUST esperar pelo menos o tempo pedido, dentro do mesmo prazo. Só o envio é repetido; a transmissora não é chamada de novo ([RN63](../../docs/01-requisitos/regras-de-negocio.md#rn63)).
- **FR-017a**: Passado o prazo, o Coletor MUST desistir: tirar os eventos do buffer, descartar com o motivo `envio_falhou` e gerar alerta crítico. Na coleta ativa, MUST avisar a coleta da desistência, com o `correlationId`, para ela marcar a coleta como não finalizada e refazer a janela no próximo ciclo ([RN16](../../docs/01-requisitos/regras-de-negocio.md#rn16)). O uso desse aviso entra na spec 005.

**Buffers**

- **FR-018**: O buffer em memória MUST ter limite por destino. Com a fila cheia, MUST descartar o evento mais novo com o motivo `fila_cheia`, sem fazer esperar quem enfileira ([RN05](../../docs/01-requisitos/regras-de-negocio.md#rn05)).
- **FR-019**: O buffer durável MUST guardar o evento na base de estado do Coletor, com o `eventId` como chave, e sobreviver à queda de uma instância ([RNF04](../../docs/01-requisitos/requisitos.md#rnf04)). Com várias instâncias, cada evento MUST ser enviado por uma só de cada vez.
- **FR-020**: O buffer durável MUST ter um limite configurável. Acima dele, MUST dar o sinal de desacelerar à coleta ativa. Se, mesmo assim, não couber o evento, ele MUST ir para o descarte com o motivo `buffer_cheio` ([RN64](../../docs/01-requisitos/regras-de-negocio.md#rn64)).
- **FR-021**: O envio, os lotes, as repetições e o tratamento das respostas MUST ser os mesmos nos dois buffers ([ADR-005](../../docs/05-adr/ADR-005-buffer-de-envio.md)).

**Perda e atraso**

- **FR-022**: Todo descarte MUST virar métrica com o destino e o motivo, e alerta em até 5 minutos ([RN66](../../docs/01-requisitos/regras-de-negocio.md#rn66), [RNF05](../../docs/01-requisitos/requisitos.md#rnf05)).
- **FR-023**: Nenhum evento MUST ficar no buffer além do prazo de envio, e cada desistência MUST gerar alerta crítico de envio desistido ([RN64a](../../docs/01-requisitos/regras-de-negocio.md#rn64a)).
- **FR-024**: O Coletor MUST medir o atraso de envio, do `producedAt` ao aceite, por destino ([RNF03](../../docs/01-requisitos/requisitos.md#rnf03)).
- **FR-025**: `/saude/pronto` MUST incluir os destinos configurados: um destino pausado por 401 aparece como fora.

**Cenários Gherkin**

- **FR-026**: Os cenários de `contrato-de-envio.feature` e `envio-aos-ingestores.feature` MUST rodar no CI contra ingestores falsos, salvo os que dependem de specs seguintes e ficam marcados: a escolha de quais eventos uma chamada gera, a partir do filtro do MQD (spec 003), o `accountHash` calculado pela biblioteca (spec 003) e a data coberta (spec 005, `@spec-005`).

### Key Entities

- **Evento**: envelope comum (`eventId`, `eventType`, `schemaVersion`, `source`, `environment`, `producer`, `producedAt`) mais os campos do tipo.
- **Versão do contrato**: número SemVer e o JSON Schema de cada evento naquela versão.
- **Destino**: ingestor do Validador MQD ou do Validador PCM, com URL, credencial, fila e estado (ativo, esperando ou pausado).
- **Lote**: eventos de um tipo para um destino, com limite de quantidade, tamanho e tempo.
- **Aceite**: o registro, por evento e por destino, de que o ingestor gravou o evento.
- **Descarte**: evento que não vai chegar, com destino e motivo (`fila_cheia`, `buffer_cheio`, `recusado_ingestor`, `lote_invalido`, `evento_grande_demais`, `envio_falhou`).
- **Aviso de desistência**: o `correlationId` da coleta ativa cujo envio desistiu, para a coleta marcar como não finalizada.
- **Alerta**: sinal de descarte, de destino pausado ou de envio desistido, com severidade.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: 100% dos eventos produzidos nos testes passam no JSON Schema da sua versão, e um evento com campo proibido ou obrigatório faltando é recusado em 100% dos casos.
- **SC-002**: Com um ingestor fora do ar por 10 minutos e depois de volta, 100% dos eventos do buffer durável chegam, e o destino não recebe nenhum `eventId` que não tenha sido enfileirado.
- **SC-003**: Numa carga de 10 minutos a 1.000 eventos por segundo contra ingestores saudáveis, 99% dos eventos são aceitos em até 60 s depois de enfileirados ([RNF03](../../docs/01-requisitos/requisitos.md#rnf03)).
- **SC-004**: Com um destino fora do ar, o outro mantém a meta do SC-003.
- **SC-005**: Em todo teste com falha provocada, enviados aceitos mais descartes contados é igual a enfileirados, sem perda silenciosa.
- **SC-006**: Com a fila cheia e o ingestor fora do ar, enfileirar continua dentro da meta de [RNF01](../../docs/01-requisitos/requisitos.md#rnf01): até 1 ms no p99.
- **SC-007**: Todo descarte gera alerta em até 5 minutos, e nenhum evento fica no buffer mais de 15 minutos sem aceite.
- **SC-008**: Com um ingestor fora do ar por 30 minutos, o número de tentativas de envio a ele fica abaixo de 30 por lote, e cada evento sem aceite é descartado e contado como `envio_falhou` no minuto 15.

## Assumptions

- O envio desta spec é sem autenticação, por decisão de 24/11/2026. O tratamento do 401 fica, porque é barato e evita perder eventos quando o ingestor real passar a exigir credencial.
- Os ingestores do Validador MQD e do Validador PCM ainda não estão no ar. Os testes usam ingestores falsos que seguem o contrato. A prova contra os ingestores reais fica com os Validadores.
- A versão 0.5.0 do contrato, com o `accountHash`, ainda precisa ser avisada aos dois Validadores. A spec usa a 0.5.0; uma mudança combinada com eles sobe a versão pelas regras do [versionamento](../../docs/01-requisitos/contrato-de-envio.md#versionamento).
- O formato do corpo da resposta de aceite parcial (lista dos recusados por posição, com o motivo) é definido no plano e combinado com os dois Validadores junto com o aviso da 0.5.0.
- "Alerta" nesta spec é o sinal emitido pelo Coletor (métrica e registro com severidade). Como ele chega ao plantão e ao back-office fica para a spec 007.
- O limite do buffer durável e o da fila em memória começam com valores configuráveis, e os números finais saem do teste de carga ([R01](../../docs/07-gerenciamento/riscos.md)).
- A captura das chamadas, o filtro do MQD e o cálculo dos pseudônimos ficam para a spec 003. A coleta ativa, que usa o buffer durável e a data coberta, fica para as specs 004 e 005.
- O tratamento do corpo no log do ingestor e os prazos de retenção dependem do jurídico ([Q03](../../docs/07-gerenciamento/perguntas.md#q03), [Q09](../../docs/07-gerenciamento/perguntas.md#q09)) e não mudam nada do lado do Coletor: o produtor não guarda nada depois do aceite.
