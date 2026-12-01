# Casos de Uso

Relacionados: [regras de negócio](../regras-de-negocio.md) · [requisitos](../requisitos.md) · [personas](../../00-visao-geral/personas.md) · [glossário](../glossario.md) · [cenários Gherkin](../gherkin/)

## Atores
| Ator | Descrição |
|---|---|
| **Sistema chamador** | Sistema da instituição que chama outra participante como receptora, com a biblioteca de captura como handler (Igor). |
| **API que responde** | API da instituição que responde a outra participante como transmissora, com a biblioteca de captura como middleware (Igor). |
| **Transmissora** | Instituição chamada pela coleta ativa. Em teste, uma instituição do Simulator. |
| **Sistema de consentimentos** | Avisa por evento a criação e a revogação dos consentimentos. |
| **Proxy do fornecedor** | O proxy do fornecedor de Open Finance, por onde passam as chamadas dos sistemas e da coleta ativa. Emite o token do proxy e põe o token do consentimento antes de chamar a transmissora ([ADR-010](../../05-adr/ADR-010-gateway-de-medicao.md), [RN19](../regras-de-negocio.md#rn19)). Em teste, o Simulator. |
| **Operador** | Acompanha a saúde e reativa fluxos (Otávio). |
| **Engenheiro** | Mantém o catálogo, a configuração e as chaves (Helena). |
| **Ingestor** | A entrada do Validador MQD ou do Validador PCM, que recebe os lotes da biblioteca ([ADR-001](../../05-adr/ADR-001-um-ingestor-por-modulo.md)). |
| **Validador** | Validador MQD ou Validador PCM, que leem o contrato de envio. |
| **Analista de engenharia** | Time de engenharia de Open Finance, que consulta a base de transações (Rafael). |
| **BFF do back-office** | Porta única das telas do back-office, no portal interno, com os perfis `atendimento`, `configuracao` e `engenharia`. Chama a [API de operação](../api-de-operacao.md). |
| **Relógio** | Processos por tempo: vencimentos, leases, sinal de vida e fotos. |

## Diagrama

```mermaid
flowchart LR
  SC([Sistema chamador])
  GW([API que responde])
  GC([Sistema de consentimentos])
  OP([Operador])
  EN([Engenheiro])
  RL([Relógio])
  IN([Ingestor])
  CO([Validador])
  AE([Analista de engenharia])
  BF([BFF do back-office])

  subgraph Captura["Captura de tráfego"]
    UC01[UC01 Capturar como receptora]
    UC02[UC02 Capturar como transmissora]
  end
  subgraph Coleta["Coleta ativa"]
    UC03[UC03 Sincronizar consentimentos]
    UC04[UC04 Agendar e fazer claim]
    UC05[UC05 Coletar um fluxo]
    UC06[UC06 Paginar]
    UC07[UC07 Tratar falhas]
  end
  subgraph Entrega["Envio"]
    UC09[UC09 Enviar eventos]
    UC15[UC15 Consultar a base de transações]
    UC14[UC14 Versionar o contrato]
  end
  subgraph Operacao["Operação"]
    UC08[UC08 Reativar fluxo]
    UC10[UC10 Acompanhar a saúde]
    UC11[UC11 Atualizar o catálogo]
    UC12[UC12 Configurar fluxos]
    UC13[UC13 Trocar a chave do pseudônimo]
    UC16[UC16 Consultar consentimentos do cliente]
    UC17[UC17 Configurar pelo back-office]
  end

  SC --> UC01
  GW --> UC02
  GC --> UC03
  RL --> UC04
  UC04 --> UC05 --> UC06
  UC05 --> UC07
  OP --> UC08 & UC10
  EN --> UC11 & UC12 & UC13 & UC14
  UC09 --> IN
  CO --> UC14
  AE --> UC15
  BF --> UC16 & UC17 & UC08 & UC10
```

<!-- svg: 01-requisitos--casos-de-uso--README--1.svg --><sub>🔍 [Abrir o diagrama em tela cheia (SVG, com zoom)](../../diagramas/01-requisitos--casos-de-uso--README--1.svg)</sub>

## Status dos casos de uso
| Status | Significado |
|---|---|
| **Rascunho** | Escrito, ainda não revisado pela equipe. |
| **Em revisão** | Sendo validado; pode ter pontos em aberto. |
| **Aprovado** | Revisado ponto a ponto, sem perguntas em aberto. Pronto para virar spec. |
| **Adiado** | Fora desta versão. |
| **Removido** | Decidido que não faz parte do Coletor. |

Todos começam como **Rascunho**.

## Captura de tráfego

### <a id="uc01"></a>UC01 — Capturar uma chamada como receptora
- **Status:** Aprovado
- **Ator:** Sistema da instituição que chama o Open Finance
- **Objetivo:** registrar cada chamada que a instituição faz a outra participante, num ponto único, sem mudar a chamada.
- **Pré-condição:** o sistema chama o **gateway de medição** do Coletor no lugar do proxy do fornecedor, no mesmo formato: `{endereço do gateway}/{consentId}/{rota do Open Finance}`, com o token em `Authorization` ([ADR-010](../../05-adr/ADR-010-gateway-de-medicao.md)). O `organisationId` e o `clientSSId` da instituição estão na configuração do Coletor.
- **Fluxo principal:**
  1. O sistema chama o gateway.
  2. O gateway repassa a chamada ao proxy do fornecedor e devolve a resposta ao sistema, sem mudá-la. No caminho, só copia os dados e enfileira ([RN05](../regras-de-negocio.md#rn05)).
  3. Em segundo plano, retira credenciais ([RN73](../regras-de-negocio.md#rn73)), identifica o endpoint pela rota ([RN04](../regras-de-negocio.md#rn04)), descobre o banco e o cliente pelo consentimento ([RN03a](../regras-de-negocio.md#rn03a)), pseudonimiza a conta quando a conhece ([RN76](../regras-de-negocio.md#rn76)) e monta os eventos.
  4. Põe `chamada.capturada` na fila do Validador PCM e, se a chamada passar no filtro do MQD, `resposta.capturada` na fila do Validador MQD ([RN62](../regras-de-negocio.md#rn62), [RN74](../regras-de-negocio.md#rn74)).
  5. Envia os lotes a cada ingestor ([UC09](#uc09)).
- **Fluxo alternativo — consentimento desconhecido:** sem o banco, o registro vai para o descarte com o motivo `contexto_incompleto`, contado e alertado; a chamada segue normalmente ([RN03a](../regras-de-negocio.md#rn03a)).
- **Fluxo alternativo — URL fora do catálogo:** o evento sai com `unknownEndpoint = true` ([RN04](../regras-de-negocio.md#rn04)).
- **Fluxo alternativo — sem resposta do proxy:** timeout sai com `outcome` = `timeout` e status 408; erro de rede, com `connection-failure` e sem status ([RN06a](../regras-de-negocio.md#rn06a)). O gateway devolve ao sistema o mesmo erro que recebeu.
- **Exceções:** fila cheia → a medição é descartada e contada, e a chamada segue ([RN05](../regras-de-negocio.md#rn05)); uma falha da medição nunca muda a resposta; um ingestor fora do ar não segura o outro.
- **Pós-condição:** a resposta chegou ao sistema como o proxy a devolveu; `chamada.capturada` foi aceita pelo ingestor do Validador PCM ou foi contada como descarte, e o mesmo vale para `resposta.capturada` no Validador MQD, quando a chamada passou no filtro.
- **Fora deste caso de uso:** a contagem das respostas 2XX dos produtos para a cota ([RN35](../regras-de-negocio.md#rn35)) entra com a coleta ativa, na spec 005.
- **Regras:** [RN01](../regras-de-negocio.md#rn01) a [RN09](../regras-de-negocio.md#rn09), [RN03a](../regras-de-negocio.md#rn03a), [RN71](../regras-de-negocio.md#rn71) a [RN76](../regras-de-negocio.md#rn76) e [RN93](../regras-de-negocio.md#rn93).
- **Exemplo:** o app da Instituição A busca o saldo de Mariana no Banco Estável chamando o gateway com o consentimento de Mariana. O Coletor repassa ao proxy, devolve o saldo ao app e, em menos de um minuto, a medição está no ingestor do Validador PCM, sem corpo, e a resposta, com o corpo e o pseudônimo de Mariana, está no do Validador MQD.

### <a id="uc02"></a>UC02 — Capturar uma chamada como transmissora
- **Status:** Adiado
- **Motivo:** as chamadas que outras participantes fazem às APIs da instituição não passam pelo gateway de medição. O fornecedor de Open Finance já as reporta à PCM. Como medir esse lado fica pendente ([Q19](../../07-gerenciamento/perguntas.md#q19), [ADR-010](../../05-adr/ADR-010-gateway-de-medicao.md)).
- **Regras:** [RN01](../regras-de-negocio.md#rn01).

## Coleta ativa

### <a id="uc03"></a>UC03 — Sincronizar consentimentos e recursos
- **Status:** Aprovado
- **Ator:** Sistema de consentimentos
- **Objetivo:** manter no Coletor uma cópia mínima dos consentimentos da instituição e, a partir dela, a lista do que deve ser coletado. A mesma base atende o gateway de medição ([RN03a](../regras-de-negocio.md#rn03a)).
- **Pré-condição:** o sistema de consentimentos segue o [contrato de consentimentos](../contrato-de-consentimentos.md), proposto pelo Coletor e pendente de confirmação pelo time dono ([Q20](../../07-gerenciamento/perguntas.md#q20), [ADR-011](../../05-adr/ADR-011-contrato-de-consentimentos.md)). No ambiente local, o Simulator faz o papel do sistema de consentimentos.
- **Fluxo principal:**
  1. O sistema de consentimentos publica um evento com o consentimento: `consentId`, estado, transmissora (`serverOrgId` e `endpointUriPrefix`), documento do cliente, permissões e expiração.
  2. O Coletor pseudonimiza o documento ([RN71](../regras-de-negocio.md#rn71)), grava a cópia mínima e descarta o documento em claro.
  3. Para um consentimento `AUTHORISED`, o Coletor descobre os recursos pela **API de Recursos** da transmissora, como qualquer receptora, e guarda o status de cada um ([RN11](../regras-de-negocio.md#rn11)). Dados Cadastrais não passam por Recursos.
  4. O Coletor cria um fluxo por recurso e por fluxo ligado na configuração, nas famílias que o consentimento permite ([RN12](../regras-de-negocio.md#rn12)). O fluxo nasce vencido.
  5. Um evento de revogação, ou a expiração do consentimento, bloqueia os fluxos dele ([RN18](../regras-de-negocio.md#rn18)).
- **Fluxo alternativo — recurso indisponível:** o fluxo nasce, mas fica fora da fila até a API de Recursos mostrar o recurso `AVAILABLE` ([RN11](../regras-de-negocio.md#rn11)).
- **Fluxo alternativo — evento perdido:** a cada hora, uma só instância busca os consentimentos que mudaram desde a última conferência, página por página, e corrige a diferença: cria o que falta, atualiza o estado e bloqueia o que veio `REJECTED`. Uma vez por dia, ela lê a lista inteira. Um consentimento que o Coletor tem como ativo e que sumiu da lista inteira não é bloqueado: é contado e alertado ([RN18a](../regras-de-negocio.md#rn18a)).
- **Fluxo alternativo — evento repetido ou fora de ordem:** o Coletor guarda só a versão mais nova de cada consentimento, pelo `atualizadoEm`, e não cria fluxo em dobro ([RN18a](../regras-de-negocio.md#rn18a)).
- **Exceções:**
  - Sistema de consentimentos fora do ar na conferência → o Coletor conta, alerta e tenta na hora seguinte. Nada é bloqueado por falta de resposta.
  - Evento fora do contrato → descartado, contado com o motivo e alertado ([RN66](../regras-de-negocio.md#rn66)).
- **Pós-condição:** o gateway e o agendador leem a mesma base de consentimentos. Nenhum documento nem conta em claro foi gravado.
- **Fora deste caso de uso:** a chamada à API de Recursos é uma chamada à transmissora e passa pela cota e pelo TPM da coleta ativa ([UC05](#uc05), spec 005). O token do consentimento também entra com a coleta ([RN19](../regras-de-negocio.md#rn19)).
- **Regras:** [RN11](../regras-de-negocio.md#rn11), [RN12](../regras-de-negocio.md#rn12), [RN18](../regras-de-negocio.md#rn18), [RN18a](../regras-de-negocio.md#rn18a), [RN71](../regras-de-negocio.md#rn71) e [RN76](../regras-de-negocio.md#rn76).
- **Exemplo:** Mariana autoriza o compartilhamento das contas do Banco Estável com a Instituição A. O sistema de consentimentos publica o evento, e o Coletor grava o consentimento com o pseudônimo de Mariana. A API de Recursos mostra a conta `AVAILABLE`, e o fluxo `transacoes` dela nasce vencido. Dias depois, ela revoga. O evento se perde, e na conferência seguinte o Coletor vê o consentimento `REJECTED` e bloqueia o fluxo.

### <a id="uc04"></a>UC04 — Agendar e fazer claim
- **Status:** Aprovado
- **Ator:** Relógio
- **Objetivo:** distribuir os fluxos vencidos entre as instâncias, sem duplicar e sem que uma transmissora segure as outras.
- **Pré-condição:** os fluxos existem ([UC03](#uc03)).
- **Fluxo principal:**
  1. Cada instância tem um laço por transmissora ([RN22](../regras-de-negocio.md#rn22)).
  2. A cada ciclo, o laço faz claim de até N fluxos daquela transmissora (padrão 50, configurável). Entram só os fluxos vencidos, ativos, de consentimento `AUTHORISED`, de recurso `AVAILABLE` e sem lease válido ([RN11](../regras-de-negocio.md#rn11), [RN23](../regras-de-negocio.md#rn23)).
  3. O claim grava o lease de 2 minutos com a identificação da instância e um número de lease que só cresce ([RN20](../regras-de-negocio.md#rn20)).
  4. Enquanto trabalha, a instância renova o lease a cada 30 s.
  5. Ao gravar o resultado, a instância libera o lease e marca o próximo vencimento. A gravação só vale se o lease ainda for dela, com o mesmo número ([RN21](../regras-de-negocio.md#rn21)).
- **Fluxo alternativo — nada vencido:** o laço espera um intervalo curto (padrão 5 s) e tenta de novo.
- **Fluxo alternativo — instância cai:** o lease vence em até 2 minutos e outra instância pega o fluxo. A gravação atrasada da instância antiga é recusada e contada ([RN21](../regras-de-negocio.md#rn21)).
- **Fluxo alternativo — transmissora lenta:** o laço dela anda devagar, e os laços das outras transmissoras seguem no ritmo normal ([RN22](../regras-de-negocio.md#rn22)).
- **Pós-condição:** cada fluxo vencido foi coletado por uma só instância por vez.
- **Fora deste caso de uso:** o que a instância faz com o fluxo depois do claim (janela, cota, TPM, paginação e desfecho) é o [UC05](#uc05), na spec 005, e a política de falha é da spec 006.
- **Regras:** [RN20](../regras-de-negocio.md#rn20) a [RN23](../regras-de-negocio.md#rn23).
- **Exemplo:** duas instâncias acordam ao mesmo tempo com 100 fluxos vencidos do Banco Estável. Cada uma faz claim de até 50, e nenhum fluxo fica com as duas. Uma delas cai no meio do trabalho, e 2 minutos depois a outra pega os fluxos que ficaram.

### <a id="uc05"></a>UC05 — Coletar um fluxo
- **Status:** Aprovado
- **Ator:** Relógio (pelo worker)
- **Objetivo:** buscar o trecho que falta de um fluxo, dentro dos limites oficiais, pelo proxy do fornecedor.
- **Pré-condição:** o agendador da spec 004 pegou o fluxo por claim, com lease ([UC04](#uc04)).
- **Fluxo principal:**
  1. Calcula a janela pela data coberta ([RN13](../regras-de-negocio.md#rn13)).
  2. Pega o token do proxy: um só para todos os consentimentos, reutilizado até perto de vencer e renovado pelo refresh, só em memória ([RN19](../regras-de-negocio.md#rn19)).
  3. Reserva a cota, dentro dos tetos de 20% e 70%. O consumo total soma o da coleta e o dos produtos, contado pelo gateway ([RN34](../regras-de-negocio.md#rn34), [RN35](../regras-de-negocio.md#rn35)).
  4. Pede a ficha de TPM ([RN30](../regras-de-negocio.md#rn30)).
  5. Chama o proxy no formato `{consentId}/{rota do Open Finance}`, com o par de datas e `page-size=1000`. A chamada é capturada com a origem `coleta` ([RN10](../regras-de-negocio.md#rn10)).
  6. Pagina ([UC06](#uc06)) e grava os registros na base de transações, quando ela está ligada ([RN47](../regras-de-negocio.md#rn47)).
  7. Ao fim, com todas as páginas aceitas pelos dois ingestores, avança a data coberta e agenda o próximo vencimento ([RN16](../regras-de-negocio.md#rn16), [RN17](../regras-de-negocio.md#rn17)).
- **Fluxo alternativo — fluxo `recursos`:** chama a API de Recursos do consentimento pelo proxy, com cota e TPM, pagina e aplica o resultado aos fluxos do consentimento ([RN11](../regras-de-negocio.md#rn11), [UC03](#uc03)). Não tem janela nem data coberta.
- **Fluxo alternativo — sem cota:** a coleta chegou a 20% ou a instituição chegou a 70% → não chama e agenda para o mês seguinte ([RN34](../regras-de-negocio.md#rn34), [RN37](../regras-de-negocio.md#rn37)).
- **Fluxo alternativo — foto:** pagamentos de Empréstimo, Financiamento, Adiantamento a Depositantes e Direitos Creditórios Descontados, sem datas nem paginação, e eventos de Câmbio, sem datas e com paginação ([RN14](../regras-de-negocio.md#rn14)).
- **Fluxo alternativo — token do proxy recusado:** o proxy responde 401 → o Coletor pede um token novo uma vez e repete; se for recusado de novo, encerra a coleta com falha e alerta.
- **Exceções:** ver [UC07](#uc07): cada desfecho tem a reação da tabela de desfechos, com o backoff, a quarentena e o bloqueio.
- **Fora deste caso de uso:** a política de falha, o backoff e a quarentena são da spec 006 ([UC07](#uc07)).
- **Regras:** [RN10](../regras-de-negocio.md#rn10) a [RN19](../regras-de-negocio.md#rn19), [RN30](../regras-de-negocio.md#rn30) a [RN39](../regras-de-negocio.md#rn39).
- **Exemplo:** o fluxo de transações da conta de Mariana, coberto até ontem, vai por `/transactions-current` de ontem até hoje. O Coletor chama `{proxy}/urn:bancoestavel:MARIANA01/open-banking/accounts/v2/accounts/{accountId}/transactions-current?fromBookingDate=...&toBookingDate=...&page-size=1000` com o token do proxy, e o proxy chama o Banco Estável com o token do consentimento.

### <a id="uc06"></a>UC06 — Paginar
- **Status:** Aprovado
- **Ator:** Relógio (pelo worker)
- **Objetivo:** buscar todas as páginas de uma consulta, sem gastar cota a mais.
- **Fluxo principal:** 1. Envia a página pela biblioteca ([RN45](../regras-de-negocio.md#rn45)). 2. Se houver `links.next`, pede ficha de TPM e o chama como veio ([RN41](../regras-de-negocio.md#rn41)). 3. Sem `next`, emite `paginacao.concluida` ([RN46](../regras-de-negocio.md#rn46)).
- **Fluxo alternativo — página com falha:** repete a mesma URL até 3 vezes ([RN44](../regras-de-negocio.md#rn44)).
- **Fluxo alternativo — 429:** espera o `Retry-After` e repete ([RN36](../regras-de-negocio.md#rn36)).
- **Exceções:** chave recusada com 422 → encerra com `paginacao_recusada` ([RN43](../regras-de-negocio.md#rn43)); passou do teto de duração → encerra ([RN42](../regras-de-negocio.md#rn42)).
- **Regras:** [RN40](../regras-de-negocio.md#rn40) a [RN46](../regras-de-negocio.md#rn46).

### <a id="uc07"></a>UC07 — Tratar falhas
- **Status:** Aprovado
- **Ator:** Relógio (pelo worker)
- **Objetivo:** reagir a cada desfecho da coleta como manda a regra, sem insistir onde não adianta e sem esconder problema.
- **Pré-condição:** a coleta de um fluxo terminou com um desfecho ([UC05](#uc05)).
- **Fluxo principal:** o Coletor aplica a tabela de desfechos e grava, junto com o resultado da coleta, a contagem de falhas seguidas e o próximo vencimento:

  | Desfecho | Reação | Conta falha? |
  |---|---|---|
  | `sucesso` | agenda pela periodicidade e zera a contagem | não, zera |
  | `aguardando_retry` (429) | `Retry-After`, sem ele 60 s ([RN36](../regras-de-negocio.md#rn36)) | não |
  | `sem_cota` e `limite_mensal` (423) | início do mês seguinte ([RN37](../regras-de-negocio.md#rn37)) | não |
  | `falha_transitoria` (5xx, 529, rede), `timeout` e `paginacao_recusada` | backoff de 5 min, 30 min, 2 h, 6 h e 24 h, com teto de 24 h e variação de ±20% ([RN50](../regras-de-negocio.md#rn50)) | sim |
  | `parametro_invalido` (422 de parâmetro) | backoff e alerta para o time ([RN54](../regras-de-negocio.md#rn54)) | sim |
  | `recurso_indisponivel_temporario` (403 `STATUS_RESOURCE_TEMPORARILY_UNAVAILABLE` ou `STATUS_RESOURCE_PENDING_AUTHORISATION`) | o maior passo do backoff, 24 h ([RN53](../regras-de-negocio.md#rn53)) | não |
  | `recurso_indisponivel` (403 `STATUS_RESOURCE_UNAVAILABLE`) | bloqueia o fluxo ([RN53](../regras-de-negocio.md#rn53)) | não |
  | `nao_autorizado` (401 do banco, depois de renovar o token do proxy uma vez) | bloqueia o fluxo, que não é repetido sozinho ([RN52](../regras-de-negocio.md#rn52)) | não |
  | `falha_no_envio` (os ingestores não aceitaram a tempo) | volta em 5 min, sem avançar a data coberta | não: o problema é do envio, que tem alerta próprio |

- **Fluxo alternativo — quinta falha seguida:** o fluxo vai para **quarentena**, sai da fila e só volta por reativação ([RN51](../regras-de-negocio.md#rn51), [UC08](#uc08)). A entrada em quarentena é contada e alertada.
- **Fluxo alternativo — lease perdido:** a gravação de quem perdeu o lease é recusada pela cerca, e o desfecho não é aplicado ([UC04](#uc04)).
- **Pós-condição:** o fluxo fica agendado, bloqueado ou em quarentena, com o último desfecho, a contagem de falhas e o próximo vencimento.
- **Regras:** [RN36](../regras-de-negocio.md#rn36) a [RN39](../regras-de-negocio.md#rn39), [RN50](../regras-de-negocio.md#rn50) a [RN54](../regras-de-negocio.md#rn54).
- **Exemplo:** o Banco Instável responde 500 cinco vezes seguidas para a conta de Carla. O fluxo volta em cerca de 5 min, 30 min, 2 h e 6 h. Na quinta falha, entra em quarentena, e o alerta avisa o time.

## Entrega

### <a id="uc09"></a>UC09 — Enviar eventos
- **Status:** Aprovado
- **Ator:** biblioteca de captura. Destinos: o ingestor do Validador MQD e o do Validador PCM.
- **Objetivo:** levar os eventos do buffer a cada ingestor, pelo menos uma vez.
- **Fluxo principal:**
  1. Para cada destino, a biblioteca monta um lote. O lote fecha com 5.000 eventos, 5 MB ou 1 s, o que vier primeiro. Os três valores são configuráveis. O tempo de 1 s deixa folga para a meta de 99% dos eventos em até 60 s ([RNF03](../requisitos.md#rnf03)).
  2. Envia o lote ao ingestor daquele destino, como diz o [contrato de envio](../contrato-de-envio.md#como-a-biblioteca-chama-cada-ingestor).
  3. Com o aceite, retira do buffer os eventos aceitos e registra o aceite por destino.
- **Fluxo alternativo — aceite parcial:** os recusados por validação vão para o descarte, com o motivo ([RN63](../regras-de-negocio.md#rn63)).
- **Fluxo alternativo — ingestor cheio (429 ou 503 com `Retry-After`):** a biblioteca espera o `Retry-After` e reduz o ritmo para aquele destino. Se o buffer durável passar do limite, a coleta ativa desacelera. O limite é configurável, e o valor inicial sai do teste de carga. A captura do tráfego nunca pausa ([RN64](../regras-de-negocio.md#rn64), [RN05](../regras-de-negocio.md#rn05)).
- **Exceções:**
  - **Ingestor fora do ar, 5xx, falha de rede ou resposta não esperada (como 403, 404 ou 405):** a biblioteca loga o erro e repete com espera exponencial a partir de 1 s, teto de 60 s e variação aleatória, por no máximo 15 minutos (configurável). Os eventos continuam no buffer, e o outro destino segue. Só o envio ao ingestor é repetido; a transmissora não é chamada de novo ([RN63](../regras-de-negocio.md#rn63)).
  - **Prazo de envio esgotado:** a biblioteca desiste. Os eventos saem do buffer e vão para o descarte com o motivo `envio_falhou`, com alerta crítico. Na coleta ativa, a coleta daquele fluxo fica como não finalizada, e a janela é coletada de novo no próximo ciclo ([RN16](../regras-de-negocio.md#rn16), [RN64a](../regras-de-negocio.md#rn64a)).
  - **400, lote inválido:** o lote inteiro vai para o descarte com o motivo `lote_invalido`, com alerta e sem nova tentativa, como a recusa por validação ([RN63](../regras-de-negocio.md#rn63)). Se o 400 trouxer a lista dos recusados por posição, vale o aceite parcial: só os recusados vão para o descarte ([D19](../contrato-de-envio.md#divergencias)).
  - **401, credencial ausente ou inválida:** os eventos ficam no buffer, e o envio para aquele destino pausa. Sai um alerta crítico, e a biblioteca testa a credencial de novo a cada 5 minutos (configurável), dentro do mesmo prazo de envio.
  - **413, lote acima do limite:** a biblioteca divide o lote ao meio e reenvia as duas partes. Um evento que sozinho ainda recebe 413 vai para o descarte com o motivo `evento_grande_demais`.
- **Observação:** a data coberta da coleta ativa só avança com o aceite dos dois ingestores ([RN16](../regras-de-negocio.md#rn16)). Aqui fica só o registro do aceite por destino, e o aviso de desistência para a coleta marcar como não finalizada; o uso dos dois entra com a coleta ativa.
- **Regras:** [RN05](../regras-de-negocio.md#rn05), [RN16](../regras-de-negocio.md#rn16), [RN60](../regras-de-negocio.md#rn60) a [RN66](../regras-de-negocio.md#rn66) e [RN64a](../regras-de-negocio.md#rn64a).

### <a id="uc14"></a>UC14 — Versionar o contrato de envio
- **Status:** Aprovado
- **Ator:** Engenheiro, com os times dos Validadores
- **Objetivo:** mudar o contrato sem quebrar o Validador MQD nem o Validador PCM.
- **Fluxo principal:**
  1. A mudança entra no [contrato de envio](../contrato-de-envio.md), com a versão nova e o JSON Schema de cada evento.
  2. A versão nova é combinada com os times dos dois Validadores antes de ser publicada.
  3. PATCH é correção de texto ou de exemplo, sem mudança no JSON Schema.
  4. Campo novo e opcional é MINOR e sai direto, porque o ingestor ignora o campo que não conhece.
  5. Remover um campo ou mudar o sentido dele é MAJOR. Os ingestores aceitam as duas versões durante a transição, enquanto os sistemas atualizam a biblioteca. A transição é combinada caso a caso, dura no mínimo 30 dias e tem a data de fim escrita no contrato.
- **Versão 0.x:** o contrato vira 1.0.0 quando os dois ingestores estiverem em produção. Até lá, campo novo e opcional sobe o MINOR, como depois. Uma mudança que quebra também sobe o MINOR em 0.x: ela é combinada com os dois times, mas não tem a transição de 30 dias, porque ainda não há ingestor em produção.
- **Regras:** [PR05](../../00-visao-geral/premissas.md#pr05) e o [versionamento do contrato](../contrato-de-envio.md#versionamento).

### <a id="uc15"></a>UC15 — Consultar a base de transações
- **Status:** Aprovado
- **Ator:** Analista de engenharia
- **Objetivo:** analisar as transações, faturas e pagamentos coletados, sem ver o documento do cliente.
- **Fluxo principal:** 1. Rafael consulta a base com o acesso do time de engenharia de Open Finance. 2. Filtra por transmissora, família, período ou pseudônimo.
- **Exceções:** usuário fora do time → acesso negado.
- **Regras:** [RN47](../regras-de-negocio.md#rn47), [RN70](../regras-de-negocio.md#rn70), [ADR-004](../../05-adr/ADR-004-base-de-transacoes-para-engenharia.md).
- **Observação:** a retenção depende do jurídico ([Q12](../../07-gerenciamento/perguntas.md#q12)). Até lá, a gravação fica desligada por configuração em produção. No local e nos testes, ela liga com TTL de 90 dias ([RN47](../regras-de-negocio.md#rn47)).

## Operação

### <a id="uc08"></a>UC08 — Reativar fluxo
- **Status:** Aprovado
- **Ator:** Operador
- **Objetivo:** devolver à fila um fluxo em quarentena ou bloqueado depois de entender a causa.
- **Fluxo principal:**
  1. Filtra os fluxos por transmissora, família e estado (`quarentena` ou `bloqueado`).
  2. Seleciona um ou vários.
  3. Informa o usuário e o motivo.
  4. O Coletor reativa cada fluxo: zera as falhas, põe o vencimento para agora e grava a auditoria com usuário, data, motivo, antes e depois ([RN84](../regras-de-negocio.md#rn84)).
  5. Devolve, por fluxo, se foi reativado ou o motivo da recusa.
- **Fluxo alternativo — bloqueado:** antes de reativar, o Coletor confere o consentimento na transmissora por `GET /consents/{consentId}` pelo proxy, com cota e TPM. Só reativa com `AUTHORISED` ([RN55](../regras-de-negocio.md#rn55)).
- **Exceções:**
  - sem usuário ou sem motivo → recusa tudo;
  - consentimento diferente de `AUTHORISED` → recusa aquele fluxo;
  - consentimento revogado na base de consentimentos → recusa aquele fluxo, sem chamar a transmissora;
  - fluxo que não está em quarentena nem bloqueado → recusa aquele fluxo, sem mudar nada;
  - conferência sem resposta da transmissora → recusa aquele fluxo, para tentar de novo depois.
- **Por onde:** na spec 006, pelo comando `fluxos reativar` da ferramenta de operação. A API do back-office ([UC17](#uc17), spec 008) usa a mesma reativação.
- **Regras:** [RN55](../regras-de-negocio.md#rn55), [RN84](../regras-de-negocio.md#rn84).
- **Exemplo:** depois de uma janela fora do ar do Banco Instável, Otávio reativa os 40 fluxos que entraram em quarentena, com o motivo "janela fora do ar encerrada".

### <a id="uc10"></a>UC10 — Acompanhar a saúde
- **Status:** Aprovado
- **Ator:** Operador
- **Objetivo:** saber em um minuto se a coleta e a entrega estão em dia, e ser avisado quando não estão.
- **Pré-condição:** as instâncias do Coletor estão de pé, com o MongoDB e o Redis.
- **Fluxo principal:**
  1. Cada instância grava o seu sinal de vida a cada 30 s, com os papéis que roda (`coleta`, `gateway`, `operacao`) e a hora do último ciclo ([RN80](../regras-de-negocio.md#rn80)).
  2. Enquanto trabalham, as instâncias somam, por minuto e num ponto comum a todas, o que a saúde precisa: coletas terminadas e as que contam falha, respostas 429, 423 e 529 por transmissora, chamadas e descartes do gateway, aceites e recusas por ingestor e gravações da base de transações.
  3. A cada minuto, uma só instância grava a **foto** do minuto: por transmissora, os vencidos, o vencido mais antigo e as coletas do minuto; e o buffer durável da coleta, com o tamanho, a idade do evento mais antigo e os descartes ([RN83](../regras-de-negocio.md#rn83)).
  4. Na mesma rodada, ela confere as condições de alerta: abre o alerta que começou e resolve o que passou ([RN89](../regras-de-negocio.md#rn89)).
  5. O operador pede a saúde e recebe, calculado na hora:
     - o **semáforo** e o motivo, que nomeia o pior caso ([RN82](../regras-de-negocio.md#rn82));
     - a tabela por transmissora: vencidos, atraso (a idade do vencido mais antigo), coletas da última hora, 429, 423 e 529, taxa de erro, quarentena e bloqueados, com a cor de cada linha ([RN81](../regras-de-negocio.md#rn81));
     - a captura: chamadas, respostas do proxy por status, URLs fora do catálogo, consentimentos desconhecidos e descartes por motivo;
     - o envio: aceites e recusas por ingestor e o buffer durável da coleta;
     - a base de transações: registros gravados e falhas na última hora;
     - as instâncias ativas e paradas, com a hora do último ciclo.
  6. Para os gráficos de 24 h, o operador pede as fotos de um intervalo de até 24 h, de todas as transmissoras somadas ou de uma só.
- **Fluxo alternativo — alertas:** o operador pede os alertas abertos, filtrados por nível. Cada alerta tem tipo, nível (`vermelho`, `amarelo` ou `informativo`), estado, quando abriu, quando resolveu e a transmissora, quando houver, sem dado de cliente ([RN89](../regras-de-negocio.md#rn89)). Os tipos e os limites estão no [guia de operação](../../08-operacao/README.md#alertas).
- **Fluxo alternativo — instância desligada:** no desligamento normal, a instância grava a hora em que parou e passa a contar como parada na hora ([RN80](../regras-de-negocio.md#rn80)).
- **Regras do cálculo:**
  - **Instância ativa:** sinal de vida há até 2 minutos e sem hora de parada. O semáforo olha as instâncias com o papel `coleta`; a tabela mostra todas.
  - **Atraso:** de cada transmissora, a idade do fluxo vencido mais antigo que está na fila; do Coletor, o maior entre as transmissoras.
  - **Taxa de erro:** na última hora, as coletas que contam falha na [tabela de desfechos](#uc07) divididas pelas coletas terminadas. Sem coleta na hora, a taxa é zero.
  - **Descarte:** qualquer descarte na última hora, do gateway ou do buffer da coleta.
  - **Semáforo:** vermelho sem instância de coleta ativa, com atraso acima de 60 minutos ou com descarte; amarelo com atraso acima de 15 minutos ou taxa de erro acima de 5%; verde nos demais casos. A linha de cada transmissora segue os mesmos limites, sem as condições do Coletor inteiro. Os limites ficam na configuração ([RN82](../regras-de-negocio.md#rn82)).
  - **Motivo:** nomeia o pior caso e quantos outros estão na mesma cor, como "Banco Lento com 2 h de atraso (e mais 1 transmissora)". O nome vem da transmissora cadastrada; sem cadastro, sai o `organisationId`.
- **Exceções:**
  - Redis fora do ar → as contagens por minuto se perdem enquanto ele não volta; a saúde mostra zero nessas colunas, e a coleta segue. A foto e o semáforo continuam com o que vem do MongoDB.
  - Duas instâncias acordam no mesmo minuto → só a que pegar a trava do minuto grava a foto e confere os alertas.
  - A instância da foto cai no meio → aquele minuto fica sem foto, e o gráfico mostra o buraco; a trava vence e outra instância grava o minuto seguinte.
  - Intervalo das fotos acima de 24 h ou com o fim antes do início → recusado.
- **Pós-condição:** nada muda na coleta nem nos fluxos: a saúde só lê e conta. As fotos ficam 30 dias; os sinais de vida, 24 h; os alertas resolvidos, 90 dias.
- **Fora deste caso de uso:** as telas do menu **Coletor** ficam no back-office, em outro repositório. A API HTTP (`GET /api/v1/saude`, `/saude/series` e `/alertas`), a mudança dos limites pela seção `semaforo` e a seção `destinos-de-alerta` são da spec 008 ([UC17](#uc17)). Mandar o alerta ao canal de cada nível é da plataforma de alertas, que lê os alertas do Coletor.
- **Por onde:** na spec 007, pelo comando `saude` da ferramenta de operação, como os comandos `fluxos` da spec 006. A API do back-office ([UC17](#uc17), spec 008) usa o mesmo cálculo.
- **Regras:** [RN80](../regras-de-negocio.md#rn80) a [RN83](../regras-de-negocio.md#rn83), [RN89](../regras-de-negocio.md#rn89).
- **Exemplo:** às 9h, o Banco Lento tem um fluxo vencido desde as 7h e o Banco Instável, desde as 7h50. Otávio pede a saúde: o semáforo está vermelho, com o motivo "Banco Lento com 2 h de atraso (e mais 1 transmissora)". A linha do Banco Estável está verde. Desde as 8h, o alerta "Atraso da coleta" do Banco Lento está aberto, no nível `amarelo`. Às 9h40 a fila do Banco Lento zera, e na rodada seguinte o alerta passa a resolvido.

### <a id="uc11"></a>UC11 — Atualizar o catálogo
- **Status:** Rascunho
- **Ator:** Engenheiro
- **Objetivo:** adotar uma versão nova das specs oficiais.
- **Fluxo principal:** 1. Muda o commit fixado e abre um PR. 2. O CI confere os hashes e compara o catálogo com a tabela oficial ([RN91](../regras-de-negocio.md#rn91)). 3. O deploy publica.
- **Regras:** [RN90](../regras-de-negocio.md#rn90), [RN91](../regras-de-negocio.md#rn91).

### <a id="uc12"></a>UC12 — Configurar fluxos
- **Status:** Aprovado
- **Ator:** Engenheiro
- **Objetivo:** ligar, desligar ou mudar a periodicidade de um fluxo, ou desligar uma versão de endpoint para a coleta, sem deploy.
- **Fluxo principal:**
  1. Lê a configuração de fluxos atual, com a versão.
  2. Manda a nova configuração com a versão lida, o usuário e o motivo.
  3. O Coletor valida, grava uma versão nova com o histórico (usuário, data, motivo, antes e depois) e aplica em até 30 s em todas as instâncias ([RN84](../regras-de-negocio.md#rn84), [RNF12](../requisitos.md#rnf12)).
  4. Os fluxos se ajustam como na spec 004: desligar tira da fila, ligar cria os fluxos dos recursos já conhecidos.
- **Onde fica:** a configuração de fluxos passa a viver no MongoDB, com versão e histórico. A seção `Coletor:Fluxos` da configuração do serviço vira só o valor inicial, usado quando o MongoDB ainda não tem nenhuma versão ([RN12](../regras-de-negocio.md#rn12)).
- **Exceções:**
  - periodicidade que estoura a cota mensal → recusada ([RN17](../regras-de-negocio.md#rn17));
  - versão diferente da atual → recusada, para não sobrescrever a mudança de outra pessoa;
  - fluxo fora da tabela da [RN12](../regras-de-negocio.md#rn12) ou versão fora do catálogo → recusada;
  - sem usuário ou sem motivo → recusada.
- **Por onde:** na spec 006, pelos comandos `fluxos configuracao` e `fluxos configurar` da ferramenta de operação. A API do back-office ([UC17](#uc17), spec 008) usa a mesma gravação, com `ETag` e `If-Match`.
- **Regras:** [RN12](../regras-de-negocio.md#rn12), [RN17](../regras-de-negocio.md#rn17), [RN84](../regras-de-negocio.md#rn84), [RN92](../regras-de-negocio.md#rn92).
- **Exemplo:** Rafael desliga a versão v2 das faturas de cartão para a coleta. Em até 30 s, nenhuma instância chama mais essa versão, e o histórico guarda quem desligou e por quê. A captura do gateway continua medindo a v2 ([RN92](../regras-de-negocio.md#rn92)).

### <a id="uc13"></a>UC13 — Trocar a chave do pseudônimo
- **Status:** Aprovado
- **Ator:** Engenheiro, com o time de segurança
- **Objetivo:** girar a chave do HMAC sem perder a ligação dos dados.
- **Fluxo principal:**
  1. O time de segurança gera a chave nova e a guarda no cofre, com versão nova, e marca a anterior como `so-busca`.
  2. O componente de pseudônimo lê as versões (`ativa` e `so-busca`) na subida e a cada 5 minutos (configurável). O Coletor passa a usar a versão `ativa` nova nos pseudônimos calculados depois dessa leitura ([RN72](../regras-de-negocio.md#rn72), [RN77](../regras-de-negocio.md#rn77)).
  3. Os Validadores ficam sabendo pelo campo de versão. Durante a troca, instâncias diferentes podem usar versões diferentes por até 5 minutos, e cada evento diz qual usou.
- **Origem da chave:** do cofre, quando o time de infra o definir ([Q15](../../07-gerenciamento/perguntas.md#q15)). Até lá, da configuração do Coletor, como segredo. No ambiente local, a chave é falsa e fixa. O que fazer se ela estiver indisponível fica pendente ([Q17](../../07-gerenciamento/perguntas.md#q17)).
- **Fluxo alternativo — versão antiga:** a versão anterior passa a `so-busca` e continua aceita pelo BFF até o fim da retenção ([RN77](../regras-de-negocio.md#rn77)).
- **Observação:** ligar pseudônimos de versões diferentes é tarefa do Validador, se ele precisar. No ambiente local, a chave é falsa e fixa.
- **Regras:** [RN71](../regras-de-negocio.md#rn71), [RN72](../regras-de-negocio.md#rn72), [RN76](../regras-de-negocio.md#rn76), [RN77](../regras-de-negocio.md#rn77).

### <a id="uc16"></a>UC16 — Consultar consentimentos do cliente
- **Status:** Aprovado
- **Ator:** BFF do back-office, para os perfis `atendimento` e `engenharia`
- **Objetivo:** mostrar o que o Coletor sabe dos consentimentos de um cliente (consentimentos, recursos e fluxos), sem documento nem conta em claro.
- **Pré-condição:** o BFF tem o token de serviço da API de operação ([RN85](../regras-de-negocio.md#rn85)).
- **Fluxo principal:**
  1. O BFF calcula o `documentHash` do cliente com cada versão válida da chave, `ativa` e `so-busca` ([ADR-009](../../05-adr/ADR-009-componente-de-pseudonimo.md), [RN77](../regras-de-negocio.md#rn77)).
  2. Chama `POST /api/v1/consentimentos/consultas` com `documentHashes[]` (até 10, cada um com `hash` e `hmacKeyVersion`), `X-Usuario` e `X-Perfil`.
  3. O Coletor procura na base de consentimentos cada par de pseudônimo e versão.
  4. Responde, por consentimento:
     - `consentId`, a transmissora (`organisationId` e o nome cadastrado), `status`, `permissions` e `atualizadoEm`;
     - `rejection` no formato oficial: `rejectedBy` e `reason.code`;
     - os recursos: `resourceId`, `type` e `status`;
     - os fluxos de cada recurso: `fluxoId`, estado, data coberta, última coleta, último desfecho e atraso.
  5. A lista vem paginada por cursor, com `limite` de até 500.
- **Fluxo alternativo — pela conta:** o mesmo pedido com `accountHashes[]`, para a família Contas ([RN76](../regras-de-negocio.md#rn76)). O Coletor acha o consentimento que tem aquela conta.
- **Fluxo alternativo — por `consentId`:** o mesmo pedido, só com `consentId`.
- **Exceções:**
  - dois critérios ou nenhum → 422;
  - nada encontrado → 200 com a lista vazia;
  - pseudônimo na URL → nenhuma rota aceita ([RN88](../regras-de-negocio.md#rn88));
  - sem token de serviço → 401.
- **Privacidade:** o corpo da consulta não vai para log nem para trace, e a resposta não traz documento nem conta em claro ([RN88](../regras-de-negocio.md#rn88)). O Coletor conhece só os consentimentos que vêm do sistema de consentimentos ([RN18](../regras-de-negocio.md#rn18)).
- **Desempenho:** até 1 s no p95 ([RNF14](../requisitos.md#rnf14)).
- **Regras:** [RN18](../regras-de-negocio.md#rn18), [RN76](../regras-de-negocio.md#rn76), [RN77](../regras-de-negocio.md#rn77), [RN85](../regras-de-negocio.md#rn85), [RN86](../regras-de-negocio.md#rn86), [RN88](../regras-de-negocio.md#rn88), [RNF14](../requisitos.md#rnf14).
- **Exemplo:** o atendimento busca Mariana pelo CPF. O BFF manda o `documentHash` nas versões 1 e 2 da chave. O Coletor mostra o consentimento com o Banco Estável, com a conta e o fluxo de transações, coberto até ontem. O consentimento com o Banco Instável aparece como `REJECTED`, com `rejectedBy` `USER` e `reason.code` `CUSTOMER_MANUALLY_REVOKED`.

### <a id="uc17"></a>UC17 — Operar e configurar pelo back-office
- **Status:** Aprovado
- **Ator:** BFF do back-office, para os perfis `configuracao` e `engenharia`
- **Objetivo:** fazer pela tela o que a ferramenta de operação já faz (ver a saúde, reativar fluxos, mudar a configuração) e cadastrar as transmissoras, sem sobrescrever a mudança de outra pessoa.
- **Pré-condição:** o BFF tem o token de serviço, e a API roda nas instâncias com o papel `operacao` ([RN85](../regras-de-negocio.md#rn85)).
- **Fluxo principal — mudar uma seção da configuração:**
  1. O BFF lê `GET /api/v1/configuracao/{secao}` e guarda o `ETag`, que é a versão da seção.
  2. A proposta é aprovada no back-office.
  3. O BFF manda o `PUT` com `If-Match`, `X-Usuario`, `X-Perfil` e `X-Motivo` e, quando houver, `X-Aprovador` e `X-Proposta-Id` ([RN86](../regras-de-negocio.md#rn86)).
  4. O Coletor valida, grava a versão nova e o histórico e devolve o `ETag` novo. O histórico guarda usuário, perfil, data, motivo, aprovador, proposta, antes e depois ([RN84](../regras-de-negocio.md#rn84), [RN87](../regras-de-negocio.md#rn87)).
  5. Todas as instâncias aplicam em até 30 s, sem reiniciar ([RNF12](../requisitos.md#rnf12)).
- **Seções:** todas ficam no MongoDB com versão e histórico, como a de fluxos da spec 006. O valor da configuração do serviço é só o inicial, usado quando a seção ainda não tem versão.
  - `fluxos`: os fluxos ligados, as periodicidades e as versões desligadas, como no [UC12](#uc12).
  - `cota`: o teto da coleta (padrão 20%) e a parada pelo total (padrão 70%) ([RN34](../regras-de-negocio.md#rn34)).
  - `filtro-mqd`: o filtro do gateway, relido em até 30 s ([RN74a](../regras-de-negocio.md#rn74a)).
  - `semaforo`: os limites de vermelho e amarelo ([RN82](../regras-de-negocio.md#rn82)).
  - `coleta`: o lease, o teto por rodada, a fração do TPM e o timeout. O backoff e as 5 falhas até a quarentena continuam fixos ([UC07](#uc07)).
  - `destinos-de-alerta`: por nível, só referências a canais conhecidos, nunca endereço nem credencial ([RN89](../regras-de-negocio.md#rn89)).
- **Fluxo alternativo — histórico:** o BFF lista as mudanças de uma seção, da mais nova para a mais antiga, por cursor.
- **Fluxo alternativo — transmissoras:**
  - O BFF lista, cadastra (`POST`) e muda (`PATCH` com `If-Match`) uma transmissora, que tem só `organisationId`, `nome` e `ativa`. O nome é o que aparece na saúde.
  - Com `ativa` falso, os fluxos dela deixam de entrar na coleta em até 30 s; com `ativa` verdadeiro, eles voltam.
  - Não há `DELETE`, e o histórico fica.
  - O endereço, o certificado e o QCA do banco não entram: a coleta vai pelo proxy do fornecedor, e o QCA é calculado ([ADR-010](../../05-adr/ADR-010-gateway-de-medicao.md)).
- **Fluxo alternativo — fluxos e resumo:**
  - O BFF lista os fluxos em qualquer estado, ou só os de um estado (`ativo`, `desligado`, `em_quarentena` ou `bloqueado`), com filtro por transmissora e família e o `motivo` de cada um (spec 009, [RN94](../regras-de-negocio.md#rn94)).
  - O BFF lê o resumo dos fluxos por transmissora e por família: total, cada estado, vencidos, o atraso do vencido mais antigo e a última coleta, com os totais ([RN94](../regras-de-negocio.md#rn94)).
  - Reativa até 500 por `fluxoId`, com motivo. O Coletor usa a mesma reativação do [UC08](#uc08) e não usa `If-Match` ([RN87](../regras-de-negocio.md#rn87)).
  - A resposta vem por fluxo: `reativado`, `nao_reativavel`, `consentimento_revogado`, `consentimento_nao_autorizado`, `sem_resposta` ou `nao_encontrado`.
  - O BFF lê a auditoria de um fluxo por cursor.
- **Fluxo alternativo — saúde e alertas:** o BFF lê a saúde, as séries de até 24 h e os alertas por estado e nível, com o mesmo cálculo do [UC10](#uc10).
- **Exceções:**
  - versão mudou → 412; sem `If-Match` → 428 ([RN87](../regras-de-negocio.md#rn87));
  - escrita sem `X-Usuario` ou sem `X-Motivo` → 422 ([RN86](../regras-de-negocio.md#rn86));
  - valor inválido → 422, com o campo em `errors`. Por exemplo:
    - o teto da coleta acima da parada pelo total;
    - o amarelo acima do vermelho;
    - a fração do TPM acima de 1 ou o timeout acima de 15 s;
    - um filtro que deixa passar corpo ao Validador PCM;
    - um canal desconhecido;
    - um fluxo ou uma versão fora do catálogo;
    - uma periodicidade que estoura a cota ([RN17](../regras-de-negocio.md#rn17));
  - seção ou transmissora que não existe → 404; cadastro repetido → 409;
  - sem token de serviço → 401; o processo sem MongoDB → 503.
- **Contrato:** OpenAPI 3.1 em `openapi/coletor-operacao.yaml`, com Swagger UI em `/swagger`, atrás da mesma autenticação. Os erros saem em `application/problem+json`. Sem `X-Correlation-Id`, o Coletor gera um e o devolve.
- **Regras:** [RN17](../regras-de-negocio.md#rn17), [RN34](../regras-de-negocio.md#rn34), [RN55](../regras-de-negocio.md#rn55), [RN74a](../regras-de-negocio.md#rn74a), [RN82](../regras-de-negocio.md#rn82), [RN84](../regras-de-negocio.md#rn84) a [RN87](../regras-de-negocio.md#rn87), [RN89](../regras-de-negocio.md#rn89), [RN94](../regras-de-negocio.md#rn94), [RNF12](../requisitos.md#rnf12).
- **Exemplo:**
  1. Helena propõe baixar o teto da coleta de 20% para 15%, e Otávio aprova.
  2. Enquanto a proposta esperava, Rafael mudou a mesma seção, e o `PUT` aprovado volta 412.
  3. Helena relê e propõe de novo, e Otávio aprova. O histórico guarda o antes 20, o depois 15, o motivo, `otavio` e a proposta `p-42`.
  4. Em até 30 s, nenhuma instância coleta acima de 15% da cota.
