# Casos de Uso

Relacionados: [regras de negócio](../regras-de-negocio.md) · [requisitos](../requisitos.md) · [personas](../../00-visao-geral/personas.md) · [glossário](../glossario.md) · [cenários Gherkin](../gherkin/)

## Atores
| Ator | Descrição |
|---|---|
| **Sistema chamador** | Sistema da instituição que chama outra participante como receptora, com a biblioteca de captura como handler (Igor). |
| **API que responde** | API da instituição que responde a outra participante como transmissora, com a biblioteca de captura como middleware (Igor). |
| **Transmissora** | Instituição chamada pela coleta ativa. Em teste, uma instituição do Simulator. |
| **Sistema de consentimentos** | Avisa por evento a criação e a revogação dos consentimentos. |
| **Sistema de tokens** | Guarda os tokens e entrega o token de acesso na hora da coleta. |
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
- **Ator:** Sistema chamador
- **Objetivo:** registrar uma chamada que a instituição fez a outra participante, sem afetar a chamada.
- **Pré-condição:** a biblioteca de captura está instalada no sistema chamador como handler do `HttpClient` ([ADR-003](../../05-adr/ADR-003-captura-por-biblioteca.md)). O `clientOrgId` e o `clientSSId` da instituição estão na configuração do sistema.
- **Fluxo principal:**
  1. O sistema chama a transmissora e põe na chamada o **contexto da captura**: o `serverOrgId` da transmissora, o documento do cliente, o `consentId` e, na família Contas, a conta, quando os conhece ([RN03a](../regras-de-negocio.md#rn03a)).
  2. A biblioteca copia os dados da chamada e enfileira, sem esperar ([RN05](../regras-de-negocio.md#rn05)).
  3. Em segundo plano, retira credenciais ([RN73](../regras-de-negocio.md#rn73)), identifica o endpoint no catálogo ([RN04](../regras-de-negocio.md#rn04)), pseudonimiza o cliente e a conta ([RN71](../regras-de-negocio.md#rn71), [RN76](../regras-de-negocio.md#rn76)) e monta os eventos.
  4. Põe `chamada.capturada` na fila do Validador PCM e, se a chamada passar no filtro do MQD, `resposta.capturada` na fila do Validador MQD ([RN62](../regras-de-negocio.md#rn62), [RN74](../regras-de-negocio.md#rn74)).
  5. Envia os lotes a cada ingestor ([UC09](#uc09)).
- **Fluxo alternativo — sem `serverOrgId` no contexto:** a biblioteca procura o host da URL no mapa de host para `organisationId` da configuração. Sem achar, o registro vai para o descarte com o motivo `contexto_incompleto`, contado e alertado ([RN03a](../regras-de-negocio.md#rn03a), [RN66](../regras-de-negocio.md#rn66)).
- **Fluxo alternativo — URL fora do catálogo:** o evento sai com `unknownEndpoint = true` ([RN04](../regras-de-negocio.md#rn04)).
- **Fluxo alternativo — sem resposta:** timeout sai com `outcome` = `timeout` e status 408; erro de rede, com `connection-failure` e sem status; chamada que não saiu, com `cancelled-before-send` e sem status ([RN06a](../regras-de-negocio.md#rn06a)).
- **Exceções:** fila cheia → o registro é descartado e contado ([RN05](../regras-de-negocio.md#rn05)); um ingestor fora do ar não segura o outro.
- **Pós-condição:** `chamada.capturada` foi aceita pelo ingestor do Validador PCM ou foi contada como descarte; se a chamada passou no filtro, o mesmo vale para `resposta.capturada` no Validador MQD.
- **Fora deste caso de uso:** a contagem das respostas 2XX dos produtos para a cota ([RN35](../regras-de-negocio.md#rn35)) entra com a coleta ativa, na spec 005, junto com quem a usa.
- **Regras:** [RN01](../regras-de-negocio.md#rn01) a [RN09](../regras-de-negocio.md#rn09), [RN03a](../regras-de-negocio.md#rn03a), [RN71](../regras-de-negocio.md#rn71) a [RN76](../regras-de-negocio.md#rn76) e [RN93](../regras-de-negocio.md#rn93).
- **Exemplo:** o app da Instituição A busca o saldo de Mariana no Banco Estável e põe no contexto o `organisationId` do Banco Estável e o CPF de Mariana. Em menos de um minuto, a medição está no ingestor do Validador PCM, sem corpo, e a resposta, com o corpo e o pseudônimo de Mariana, está no do Validador MQD.

### <a id="uc02"></a>UC02 — Capturar uma chamada como transmissora
- **Status:** Aprovado
- **Ator:** API que responde
- **Objetivo:** registrar uma chamada que outra participante fez à instituição.
- **Pré-condição:** a biblioteca de captura está instalada na API como middleware ASP.NET Core. O `organisationId` da instituição está na configuração da API.
- **Fluxo principal:**
  1. O Banco Alfa chama a Instituição A.
  2. O middleware marca a chegada.
  3. A API atende e põe no contexto da captura o `clientOrgId` de quem chamou, tirado do token que ela validou, e, quando os conhece, o documento, o `consentId`, o `resourceId` e a conta ([RN03a](../regras-de-negocio.md#rn03a)).
  4. Ao fim do envio da resposta, o middleware copia os dados com `role` = `SERVER`. O `fapiInteractionId` é o da resposta: o recebido ou, se não veio, o gerado pela instituição ([RN03](../regras-de-negocio.md#rn03)).
  5. A biblioteca segue como no [UC01](#uc01), a partir do passo 3.
- **Exceções:** fila cheia → descarta e conta, sem afetar a resposta. Sem `clientOrgId` no contexto → descarte com o motivo `contexto_incompleto`.
- **Limitação conhecida:** o middleware mede a chegada e o último byte na API, não na borda (gateway ou proxy). O fornecedor de Open Finance reporta a medida da borda, então o Validador PCM verá uma diferença sistemática no `processTimespan` do lado `SERVER` ([R17](../../07-gerenciamento/riscos.md)).
- **Regras:** [RN01](../regras-de-negocio.md#rn01) a [RN09](../regras-de-negocio.md#rn09), [RN03a](../regras-de-negocio.md#rn03a) e [RN71](../regras-de-negocio.md#rn71) a [RN76](../regras-de-negocio.md#rn76).

## Coleta ativa

### <a id="uc03"></a>UC03 — Sincronizar consentimentos e recursos
- **Status:** Rascunho
- **Ator:** Sistema de consentimentos
- **Objetivo:** manter a lista do que deve ser coletado.
- **Fluxo principal:** 1. O sistema de consentimentos publica um evento de consentimento `AUTHORISED`, com permissões e recursos. 2. O Coletor cria um fluxo por recurso e família coletada ([RN12](../regras-de-negocio.md#rn12)), já vencido. 3. Um consentimento revogado ou vencido bloqueia os fluxos dele ([RN18](../regras-de-negocio.md#rn18)).
- **Fluxo alternativo — recurso indisponível:** o fluxo nasce, mas fica fora da fila até o recurso ficar `AVAILABLE` ([RN11](../regras-de-negocio.md#rn11)).
- **Fluxo alternativo — evento perdido:** a conferência periódica compara a lista com o sistema de consentimentos e corrige a diferença ([RN18](../regras-de-negocio.md#rn18)).
- **Regras:** [RN11](../regras-de-negocio.md#rn11), [RN12](../regras-de-negocio.md#rn12), [RN18](../regras-de-negocio.md#rn18), [RN19](../regras-de-negocio.md#rn19).

### <a id="uc04"></a>UC04 — Agendar e fazer claim
- **Status:** Rascunho
- **Ator:** Relógio
- **Objetivo:** distribuir os fluxos vencidos entre as instâncias, sem duplicar.
- **Fluxo principal:** 1. A cada ciclo, para cada transmissora, a instância faz claim de até N fluxos vencidos e ativos, sem lease válido. 2. Grava o lease. 3. Renova o lease enquanto trabalha. 4. Libera o lease ao gravar o resultado.
- **Fluxo alternativo — nada vencido:** espera um intervalo curto e tenta de novo.
- **Fluxo alternativo — instância cai:** o lease vence e outro worker pega o fluxo ([RN21](../regras-de-negocio.md#rn21)).
- **Regras:** [RN20](../regras-de-negocio.md#rn20) a [RN23](../regras-de-negocio.md#rn23).

### <a id="uc05"></a>UC05 — Coletar um fluxo
- **Status:** Rascunho
- **Ator:** Relógio (pelo worker)
- **Objetivo:** buscar o trecho que falta de um fluxo, dentro dos limites oficiais.
- **Fluxo principal:** 1. Calcula a janela pela data coberta ([RN13](../regras-de-negocio.md#rn13)). 2. Pede o token do consentimento ao sistema de tokens ([RN19](../regras-de-negocio.md#rn19)). 3. Reserva a cota, dentro dos tetos de 20% e 70% ([RN34](../regras-de-negocio.md#rn34)). 4. Pede a ficha de TPM ([RN30](../regras-de-negocio.md#rn30)). 5. Chama a transmissora com o par de datas e `page-size=1000`. 6. Pagina ([UC06](#uc06)) e grava os registros na base de transações ([RN47](../regras-de-negocio.md#rn47)). 7. Ao fim, com todas as páginas aceitas pelos dois ingestores, avança a data coberta e agenda o próximo vencimento ([RN16](../regras-de-negocio.md#rn16), [RN17](../regras-de-negocio.md#rn17)).
- **Fluxo alternativo — sem cota:** a coleta chegou a 20% ou a instituição chegou a 70% → não chama e agenda para o mês seguinte ([RN34](../regras-de-negocio.md#rn34), [RN37](../regras-de-negocio.md#rn37)).
- **Fluxo alternativo — foto:** pagamentos de empréstimo, sem datas nem paginação ([RN14](../regras-de-negocio.md#rn14)).
- **Exceções:** ver [UC07](#uc07).
- **Regras:** [RN10](../regras-de-negocio.md#rn10) a [RN19](../regras-de-negocio.md#rn19), [RN30](../regras-de-negocio.md#rn30) a [RN39](../regras-de-negocio.md#rn39).
- **Exemplo:** o fluxo de transações da conta de Mariana, coberto até ontem, vai por `/transactions-current` de ontem até hoje.

### <a id="uc06"></a>UC06 — Paginar
- **Status:** Rascunho
- **Ator:** Relógio (pelo worker)
- **Objetivo:** buscar todas as páginas de uma consulta, sem gastar cota a mais.
- **Fluxo principal:** 1. Envia a página pela biblioteca ([RN45](../regras-de-negocio.md#rn45)). 2. Se houver `links.next`, pede ficha de TPM e o chama como veio ([RN41](../regras-de-negocio.md#rn41)). 3. Sem `next`, emite `paginacao.concluida` ([RN46](../regras-de-negocio.md#rn46)).
- **Fluxo alternativo — página com falha:** repete a mesma URL até 3 vezes ([RN44](../regras-de-negocio.md#rn44)).
- **Fluxo alternativo — 429:** espera o `Retry-After` e repete ([RN36](../regras-de-negocio.md#rn36)).
- **Exceções:** chave recusada com 422 → encerra com `paginacao_recusada` ([RN43](../regras-de-negocio.md#rn43)); passou do teto de duração → encerra ([RN42](../regras-de-negocio.md#rn42)).
- **Regras:** [RN40](../regras-de-negocio.md#rn40) a [RN46](../regras-de-negocio.md#rn46).

### <a id="uc07"></a>UC07 — Tratar falhas
- **Status:** Rascunho
- **Ator:** Relógio (pelo worker)
- **Objetivo:** reagir a cada desfecho como manda a regra, sem insistir onde não adianta.
- **Fluxo principal:** aplica a tabela de desfechos: sucesso, 429, 423, 529, 5xx, timeout, rede, 401, 403 por estado do recurso e 422 de parâmetro.
- **Pós-condição:** o fluxo fica agendado, bloqueado ou em quarentena.
- **Regras:** [RN36](../regras-de-negocio.md#rn36) a [RN39](../regras-de-negocio.md#rn39), [RN50](../regras-de-negocio.md#rn50) a [RN54](../regras-de-negocio.md#rn54).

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
- **Status:** Rascunho
- **Ator:** Analista de engenharia
- **Objetivo:** analisar as transações, faturas e pagamentos coletados, sem ver o documento do cliente.
- **Fluxo principal:** 1. Rafael consulta a base com o acesso do time de engenharia de Open Finance. 2. Filtra por transmissora, família, período ou pseudônimo.
- **Exceções:** usuário fora do time → acesso negado.
- **Regras:** [RN47](../regras-de-negocio.md#rn47), [RN70](../regras-de-negocio.md#rn70), [ADR-004](../../05-adr/ADR-004-base-de-transacoes-para-engenharia.md).
- **Observação:** a retenção depende do jurídico ([Q12](../../07-gerenciamento/perguntas.md#q12)).

## Operação

### <a id="uc08"></a>UC08 — Reativar fluxo
- **Status:** Rascunho
- **Ator:** Operador
- **Objetivo:** devolver à fila um fluxo em quarentena ou bloqueado depois de entender a causa.
- **Fluxo principal:** 1. Filtra a lista por transmissora e família. 2. Seleciona um ou vários. 3. Informa o motivo. 4. O Coletor reativa, zera as falhas e grava a auditoria.
- **Fluxo alternativo — bloqueado:** antes de reativar, confere o consentimento na transmissora ([RN55](../regras-de-negocio.md#rn55)).
- **Exceções:** sem motivo → recusado; consentimento não `AUTHORISED` → recusado.
- **Regras:** [RN55](../regras-de-negocio.md#rn55), [RN84](../regras-de-negocio.md#rn84).
- **Exemplo:** depois de uma janela fora do ar do Banco Instável, Otávio reativa os 40 fluxos que entraram em quarentena.

### <a id="uc10"></a>UC10 — Acompanhar a saúde
- **Status:** Rascunho
- **Ator:** Operador
- **Objetivo:** saber se a coleta e a entrega estão em dia.
- **Fluxo principal:** abre o menu Coletor no back-office e vê o semáforo com o motivo, a tabela por transmissora, as instâncias, o buffer da coleta, os descartes da biblioteca e os gráficos de 24 h.
- **Fluxo alternativo — alertas:** a lista de alertas abertos, com o nível da plataforma ([RN89](../regras-de-negocio.md#rn89)).
- **Regras:** [RN80](../regras-de-negocio.md#rn80) a [RN83](../regras-de-negocio.md#rn83), [RN89](../regras-de-negocio.md#rn89).

### <a id="uc11"></a>UC11 — Atualizar o catálogo
- **Status:** Rascunho
- **Ator:** Engenheiro
- **Objetivo:** adotar uma versão nova das specs oficiais.
- **Fluxo principal:** 1. Muda o commit fixado e abre um PR. 2. O CI confere os hashes e compara o catálogo com a tabela oficial ([RN91](../regras-de-negocio.md#rn91)). 3. O deploy publica.
- **Regras:** [RN90](../regras-de-negocio.md#rn90), [RN91](../regras-de-negocio.md#rn91).

### <a id="uc12"></a>UC12 — Configurar fluxos
- **Status:** Rascunho
- **Ator:** Engenheiro
- **Objetivo:** ligar, desligar ou mudar a periodicidade de um fluxo, ou desligar uma versão para a coleta.
- **Fluxo principal:** muda a configuração, que vale em até 30 s e fica no histórico.
- **Exceções:** periodicidade que estoura a cota mensal → recusado ([RN17](../regras-de-negocio.md#rn17)).
- **Regras:** [RN12](../regras-de-negocio.md#rn12), [RN17](../regras-de-negocio.md#rn17), [RN84](../regras-de-negocio.md#rn84), [RN92](../regras-de-negocio.md#rn92).

### <a id="uc13"></a>UC13 — Trocar a chave do pseudônimo
- **Status:** Aprovado
- **Ator:** Engenheiro, com o time de segurança
- **Objetivo:** girar a chave do HMAC sem perder a ligação dos dados.
- **Fluxo principal:**
  1. O time de segurança gera a chave nova e a guarda no cofre, com versão nova, e marca a anterior como `so-busca`.
  2. O componente de pseudônimo lê as versões (`ativa` e `so-busca`) na subida e a cada 5 minutos (configurável). A biblioteca passa a usar a versão `ativa` nova nos eventos montados depois dessa leitura ([RN72](../regras-de-negocio.md#rn72), [RN77](../regras-de-negocio.md#rn77)).
  3. Os Validadores ficam sabendo pelo campo de versão. Durante a troca, instâncias diferentes podem usar versões diferentes por até 5 minutos, e cada evento diz qual usou.
- **Origem da chave:** do cofre, quando o time de infra o definir ([Q15](../../07-gerenciamento/perguntas.md#q15)). Até lá, da configuração do sistema, como segredo. No ambiente local, a chave é falsa e fixa.
- **Fluxo alternativo — versão antiga:** a versão anterior passa a `so-busca` e continua aceita pelo BFF até o fim da retenção ([RN77](../regras-de-negocio.md#rn77)).
- **Observação:** ligar pseudônimos de versões diferentes é tarefa do Validador, se ele precisar. No ambiente local, a chave é falsa e fixa.
- **Regras:** [RN71](../regras-de-negocio.md#rn71), [RN72](../regras-de-negocio.md#rn72), [RN76](../regras-de-negocio.md#rn76), [RN77](../regras-de-negocio.md#rn77).

### <a id="uc16"></a>UC16 — Consultar consentimentos do cliente
- **Status:** Rascunho
- **Ator:** BFF do back-office, para os perfis `atendimento` e `engenharia`
- **Objetivo:** mostrar o que o Coletor sabe dos consentimentos de um cliente: consentimentos, recursos e fluxos.
- **Fluxo principal:** 1. O BFF calcula o `documentHash` ou o `accountHash` com cada versão válida da chave ([ADR-009](../../05-adr/ADR-009-componente-de-pseudonimo.md)). 2. Chama `POST /api/v1/consentimentos/consultas` com um critério. 3. O Coletor responde por consentimento, com o `rejection` oficial, os recursos e os fluxos.
- **Fluxo alternativo — por `consentId`:** o mesmo pedido, só com `consentId`.
- **Exceções:** dois critérios ou nenhum → 422; pseudônimo na URL → não existe rota que aceite.
- **Regras:** [RN18](../regras-de-negocio.md#rn18), [RN76](../regras-de-negocio.md#rn76), [RN86](../regras-de-negocio.md#rn86), [RN88](../regras-de-negocio.md#rn88), [RNF14](../requisitos.md#rnf14).
- **Exemplo:** o atendimento busca Mariana pelo CPF. O BFF manda o `documentHash`, e o Coletor mostra o consentimento com o Banco Estável, a conta e o fluxo de transações, coberto até ontem.

### <a id="uc17"></a>UC17 — Configurar pelo back-office
- **Status:** Rascunho
- **Ator:** BFF do back-office, para os perfis `configuracao` e `engenharia`
- **Objetivo:** mudar uma seção da configuração, uma transmissora ou os destinos de alerta, sem sobrescrever a mudança de outra pessoa.
- **Fluxo principal:** 1. O BFF lê a seção e guarda o `ETag`. 2. A proposta é aprovada no back-office. 3. O BFF manda o `PUT` com `If-Match`, `X-Motivo`, `X-Aprovador` e `X-Proposta-Id`. 4. O Coletor valida, grava o histórico e aplica em até 30 s.
- **Exceções:** versão mudou → 412; sem `If-Match` → 428; valor inválido, como o teto da coleta acima da parada pelo total → 422; referência de certificado que não existe no cofre → 422.
- **Regras:** [RN34](../regras-de-negocio.md#rn34), [RN74a](../regras-de-negocio.md#rn74a), [RN84](../regras-de-negocio.md#rn84), [RN86](../regras-de-negocio.md#rn86), [RN87](../regras-de-negocio.md#rn87), [RN89](../regras-de-negocio.md#rn89).
- **Exemplo:** Helena baixa o teto da coleta de 20% para 15%. Enquanto a proposta espera aprovação, outra pessoa muda a mesma seção, e o `PUT` aprovado volta 412.
