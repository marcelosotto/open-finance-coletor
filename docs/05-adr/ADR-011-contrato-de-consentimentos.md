# ADR-011: O Coletor propõe o contrato de consentimentos

**Status:** Proposto. A decisão é do usuário, de 25/11/2026, e o contrato aguarda a confirmação do time do sistema de consentimentos ([Q20](../07-gerenciamento/perguntas.md#q20)).
**Data:** 2026-11-25

## Contexto
- A [Q06](../07-gerenciamento/perguntas.md#q06) decidiu que os consentimentos chegam por evento do sistema de consentimentos, com conferência periódica ([RN18](../01-requisitos/regras-de-negocio.md#rn18)). Nenhum documento define o canal do evento, o formato da mensagem nem a API da lista usada na conferência.
- A spec 004 precisa desses formatos para manter a base de consentimentos, que alimenta o agendador e o gateway de medição ([ADR-010](ADR-010-gateway-de-medicao.md)).
- No ambiente local, o Simulator já guarda os consentimentos de teste e publica cada um na administração, com banco, `serverOrgId`, `endpointUriPrefix`, cliente e contas.

## Decisão
- **O Coletor propõe o contrato** que espera receber, no [contrato de consentimentos](../01-requisitos/contrato-de-consentimentos.md): um objeto de consentimento único, usado num evento Kafka com chave `consentId` e numa lista HTTP paginada.
- **O objeto segue o do Simulator**, com os campos que a conferência precisa a mais: `permissoes`, `expiraEm`, `atualizadoEm` e `rejection`. Assim, o ambiente local e o contrato são o mesmo formato.
- **Os recursos não vêm do sistema de consentimentos.** O Coletor os descobre pela API de Recursos da transmissora, como qualquer receptora ([RN11](../01-requisitos/regras-de-negocio.md#rn11)).
- **A leitura fica isolada.** Quem lê o evento e quem lê a lista ficam atrás de uma interface no Coletor. Se o formato real for outro, muda só essa parte, e o estado dos fluxos, o claim e o lease ficam como estão.
- **No ambiente local:**
  - o Simulator atende a lista;
  - uma ferramenta do Coletor publica os eventos no Redpanda.

## Alternativas consideradas
- **Esperar o time do sistema de consentimentos definir o formato:** evita retrabalho, mas para a spec 004 sem prazo.
- **Só a conferência, sem evento:** mais simples, mas um consentimento revogado ficaria até uma hora sendo coletado, contra a [RN18](../01-requisitos/regras-de-negocio.md#rn18).
- **Recursos no evento:** o sistema de consentimentos teria de saber o status atual de cada recurso na transmissora, que só a API de Recursos informa.

## Consequências
- A spec 004 anda sem esperar o time do sistema de consentimentos, com o risco de retrabalho na parte que lê os formatos ([R19](../07-gerenciamento/riscos.md)).
- O sistema de consentimentos pode não ter hoje uma API de lista. Sem ela, um evento perdido só é corrigido por intervenção manual.
- O documento do cliente chega em claro ao Coletor e vira pseudônimo na chegada, como no gateway ([RN71](../01-requisitos/regras-de-negocio.md#rn71)).
