# Casos de Uso

Relacionados: [regras de negócio](../regras-de-negocio.md) · [requisitos](../requisitos.md) · [personas](../../00-visao-geral/personas.md) · [glossário](../glossario.md) · [cenários Gherkin](../gherkin/)

## Atores
| Ator | Descrição |
|---|---|
| **Sistema chamador** | Sistema da instituição que chama outra participante como receptora, com o adaptador de captura (Igor). |
| **Gateway da instituição** | Por onde a instituição responde como transmissora, com o exportador de captura. |
| **Transmissora** | Instituição chamada pela coleta ativa. Em teste, uma instituição do Simulator. |
| **Gestor de consentimentos** | Sistema da instituição que guarda os consentimentos e emite os tokens ([Q06](../../07-gerenciamento/perguntas.md#q06)). |
| **Operador** | Acompanha a saúde e reativa fluxos (Otávio). |
| **Engenheiro** | Mantém o catálogo, a configuração e as chaves (Helena). |
| **Ingestão** | A API de ingestão que recebe os eventos ([ADR-001](../../05-adr/ADR-001-entrega-por-api-de-ingestao.md)). |
| **Consumidor** | MQD ou PCM, que leem o contrato de saída. |
| **Relógio** | Processos por tempo: vencimentos, leases, sinal de vida e fotos. |

## Diagrama

```mermaid
flowchart LR
  SC([Sistema chamador])
  GW([Gateway])
  GC([Gestor de consentimentos])
  OP([Operador])
  EN([Engenheiro])
  RL([Relógio])
  IN([Ingestão])
  CO([Consumidor])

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
  subgraph Entrega["Entrega"]
    UC09[UC09 Entregar eventos]
    UC14[UC14 Versionar o contrato]
  end
  subgraph Operacao["Operação"]
    UC08[UC08 Reativar fluxo]
    UC10[UC10 Acompanhar a saúde]
    UC11[UC11 Atualizar o catálogo]
    UC12[UC12 Configurar fluxos]
    UC13[UC13 Trocar a chave do pseudônimo]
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
- **Status:** Rascunho
- **Ator:** Sistema chamador
- **Objetivo:** registrar uma chamada que a instituição fez a outra participante, sem afetar a chamada.
- **Pré-condição:** o adaptador está instalado no sistema chamador ([Q02](../../07-gerenciamento/perguntas.md#q02)).
- **Fluxo principal:** 1. O sistema chama a transmissora. 2. O adaptador mede a chamada, retira credenciais ([RN73](../regras-de-negocio.md#rn73)) e põe o registro no buffer. 3. O adaptador envia lotes de registros para a API de captura. 4. O Coletor identifica o endpoint no catálogo ([RN04](../regras-de-negocio.md#rn04)), pseudonimiza o cliente ([RN71](../regras-de-negocio.md#rn71)) e grava os eventos na caixa de saída ([RN62](../regras-de-negocio.md#rn62)).
- **Fluxo alternativo — URL fora do catálogo:** o evento sai com `desconhecido = true` ([RN04](../regras-de-negocio.md#rn04)).
- **Fluxo alternativo — sem resposta:** o registro sai com o desfecho `timeout` ou `rede` ([RN06](../regras-de-negocio.md#rn06)).
- **Exceções:** buffer cheio → o registro é descartado e contado ([RN05](../regras-de-negocio.md#rn05)).
- **Pós-condição:** `chamada.capturada` e, se 2XX de endpoint conhecido, `resposta.capturada` estão na caixa de saída.
- **Regras:** [RN01](../regras-de-negocio.md#rn01) a [RN09](../regras-de-negocio.md#rn09), [RN71](../regras-de-negocio.md#rn71) a [RN75](../regras-de-negocio.md#rn75).
- **Exemplo:** o app da Instituição A busca o saldo de Mariana no Banco Estável. Em menos de um minuto, a chamada está na ingestão com o pseudônimo de Mariana e o corpo da resposta.

### <a id="uc02"></a>UC02 — Capturar uma chamada como transmissora
- **Status:** Rascunho
- **Ator:** Gateway da instituição
- **Objetivo:** registrar uma chamada que outra participante fez à instituição.
- **Fluxo principal:** 1. O Banco Alfa chama a Instituição A. 2. O gateway responde e o exportador envia o registro, com `role` = `SERVER`, para a API de captura. 3. O Coletor segue como em UC01.
- **Exceções:** o exportador do gateway fora do ar → a perda é contada no gateway e alertada.
- **Regras:** [RN01](../regras-de-negocio.md#rn01) a [RN09](../regras-de-negocio.md#rn09).
- **Observação:** o desenho do exportador depende de [Q02](../../07-gerenciamento/perguntas.md#q02).

## Coleta ativa

### <a id="uc03"></a>UC03 — Sincronizar consentimentos e recursos
- **Status:** Rascunho
- **Ator:** Gestor de consentimentos
- **Objetivo:** manter a lista do que deve ser coletado.
- **Fluxo principal:** 1. O gestor informa um consentimento `AUTHORISED`, com permissões e recursos. 2. O Coletor cria um fluxo por recurso e família coletada ([RN12](../regras-de-negocio.md#rn12)), já vencido. 3. Um consentimento revogado ou vencido bloqueia os fluxos dele ([RN18](../regras-de-negocio.md#rn18)).
- **Fluxo alternativo — recurso indisponível:** o fluxo nasce, mas fica fora da fila até o recurso ficar `AVAILABLE` ([RN11](../regras-de-negocio.md#rn11)).
- **Regras:** [RN11](../regras-de-negocio.md#rn11), [RN12](../regras-de-negocio.md#rn12), [RN18](../regras-de-negocio.md#rn18), [RN19](../regras-de-negocio.md#rn19).
- **Observação:** a forma da integração depende de [Q06](../../07-gerenciamento/perguntas.md#q06).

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
- **Fluxo principal:** 1. Calcula a janela pela data coberta ([RN13](../regras-de-negocio.md#rn13)). 2. Pede o token do consentimento ([RN19](../regras-de-negocio.md#rn19)). 3. Reserva a cota ([RN34](../regras-de-negocio.md#rn34)). 4. Pede a ficha de TPM ([RN30](../regras-de-negocio.md#rn30)). 5. Chama a transmissora com o par de datas e `page-size=1000`. 6. Pagina ([UC06](#uc06)). 7. Ao fim, com todas as páginas aceitas pela saída, avança a data coberta e agenda o próximo vencimento ([RN16](../regras-de-negocio.md#rn16), [RN17](../regras-de-negocio.md#rn17)).
- **Fluxo alternativo — sem cota:** não chama e agenda para o mês seguinte ([RN37](../regras-de-negocio.md#rn37)).
- **Fluxo alternativo — foto:** pagamentos de empréstimo, sem datas nem paginação ([RN14](../regras-de-negocio.md#rn14)).
- **Exceções:** ver [UC07](#uc07).
- **Regras:** [RN10](../regras-de-negocio.md#rn10) a [RN19](../regras-de-negocio.md#rn19), [RN30](../regras-de-negocio.md#rn30) a [RN39](../regras-de-negocio.md#rn39).
- **Exemplo:** o fluxo de transações da conta de Mariana, coberto até ontem, vai por `/transactions-current` de ontem até hoje.

### <a id="uc06"></a>UC06 — Paginar
- **Status:** Rascunho
- **Ator:** Relógio (pelo worker)
- **Objetivo:** buscar todas as páginas de uma consulta, sem gastar cota a mais.
- **Fluxo principal:** 1. Entrega a página à saída ([RN45](../regras-de-negocio.md#rn45)). 2. Se houver `links.next`, pede ficha de TPM e o chama como veio ([RN41](../regras-de-negocio.md#rn41)). 3. Sem `next`, emite `paginacao.concluida` ([RN46](../regras-de-negocio.md#rn46)).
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

### <a id="uc09"></a>UC09 — Entregar eventos
- **Status:** Rascunho
- **Ator:** Ingestão
- **Objetivo:** levar os eventos da caixa de saída à ingestão, pelo menos uma vez.
- **Fluxo principal:** 1. Monta um lote por tamanho ou tempo. 2. Envia para a API de ingestão. 3. Com o aceite, retira os eventos aceitos da caixa.
- **Fluxo alternativo — aceite parcial:** os recusados por validação vão para o descarte, com o motivo ([RN63](../regras-de-negocio.md#rn63)).
- **Fluxo alternativo — ingestão cheia:** reduz o ritmo e, se a caixa passar do limite, reduz a coleta ativa ([RN64](../regras-de-negocio.md#rn64)).
- **Exceções:** ingestão fora do ar → backoff; os eventos continuam na caixa.
- **Regras:** [RN60](../regras-de-negocio.md#rn60) a [RN66](../regras-de-negocio.md#rn66).

### <a id="uc14"></a>UC14 — Versionar o contrato de saída
- **Status:** Rascunho
- **Ator:** Engenheiro, com os consumidores
- **Objetivo:** mudar o contrato sem quebrar o MQD nem o PCM.
- **Fluxo principal:** 1. A mudança entra no [contrato de saída](../contrato-de-saida.md), com a versão nova. 2. Campo novo e opcional é MINOR e sai direto. 3. Mudança que quebra é MAJOR: o Coletor emite as duas versões durante a transição combinada.
- **Regras:** [PR05](../../00-visao-geral/premissas.md#pr05).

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
- **Fluxo principal:** abre o painel e vê o semáforo com o motivo, a tabela por transmissora, as instâncias, a caixa de saída e os gráficos de 24 h.
- **Regras:** [RN80](../regras-de-negocio.md#rn80) a [RN83](../regras-de-negocio.md#rn83).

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
- **Status:** Rascunho
- **Ator:** Engenheiro
- **Objetivo:** girar a chave do HMAC sem perder a ligação dos dados.
- **Fluxo principal:** 1. Cadastra a chave nova no cofre, com versão nova. 2. O Coletor passa a usar a versão nova nos próximos eventos ([RN72](../regras-de-negocio.md#rn72)). 3. Os consumidores ficam sabendo pelo campo de versão.
- **Observação:** ligar pseudônimos de versões diferentes é tarefa do consumidor, se ele precisar.
- **Regras:** [RN71](../regras-de-negocio.md#rn71), [RN72](../regras-de-negocio.md#rn72).
