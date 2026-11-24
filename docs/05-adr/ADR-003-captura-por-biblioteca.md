# ADR-003: Captura por biblioteca nos dois lados da chamada

**Status:** Substituído em parte pelo [ADR-010](ADR-010-gateway-de-medicao.md), em 24/11/2026: a captura do lado `CLIENT` passa a ser feita pelo Coletor como gateway de medição, e não por uma biblioteca nos sistemas. O lado `SERVER` ficou pendente ([Q19](../07-gerenciamento/perguntas.md#q19)).
**Data:** 2026-11-22

## Contexto
O Coletor precisa ver toda chamada Open Finance da instituição, nas duas pontas ([RN01](../01-requisitos/regras-de-negocio.md#rn01)).

Na POC, a captura era o `TelemetryHandler`, um `DelegatingHandler` dentro do processo que chamava, e ele só via as chamadas de saída. Havia três opções para produção:
- uma biblioteca nos sistemas;
- uma exportação pelo gateway ou pelo proxy;
- o Coletor como proxy no caminho da chamada.

O sistema de reporte do fornecedor de Open Finance também tem dados das chamadas. Mas ele é o que o Validador PCM audita, e por isso não pode ser a fonte da medição.

## Decisão
A captura é feita por uma **biblioteca de captura** .NET. Ela é a mesma nas duas pontas:
- **`CLIENT`:** um handler de `HttpClient` nos sistemas que chamam outras participantes, como o `TelemetryHandler` da POC. A coleta ativa usa o mesmo handler.
- **`SERVER`:** um middleware ASP.NET Core nas APIs que respondem a outras participantes.

Antes de enviar, a biblioteca faz tudo no próprio processo:
- mede a chamada como a PCM define ([RN06](../01-requisitos/regras-de-negocio.md#rn06));
- retira as credenciais ([RN73](../01-requisitos/regras-de-negocio.md#rn73));
- identifica o endpoint pelo catálogo embutido ([ADR-008](ADR-008-catalogo-das-specs.md));
- calcula o pseudônimo, porque só ela lê a chave ([ADR-006](ADR-006-pseudonimo-hmac.md));
- monta os eventos e aplica o filtro do MQD.

O trabalho pesado acontece **fora da chamada**. O caminho da chamada só copia os dados e enfileira. A medição, o pseudônimo e o envio rodam em segundo plano. O Coletor nunca fica no caminho da chamada ([PR04](../00-visao-geral/premissas.md#pr04)).

A biblioteca envia direto aos ingestores do Validador MQD e do Validador PCM ([ADR-001](ADR-001-um-ingestor-por-modulo.md)).

A medição fica fora do Simulator: no ambiente de teste, a biblioteca mede o sistema que chama o Simulator, e o Simulator não mede nada.

## Alternativas consideradas
- **Exportação pelo gateway ou pelo proxy:** não exige código nos sistemas, mas costuma não trazer o corpo nem os instantes que a PCM pede. Também dependeria do fornecedor que o Validador PCM audita.
- **O Coletor como proxy:** vê tudo, mas vira ponto único de falha e soma latência.
- **Biblioteca leve e uma API de captura no Coletor:** era a proposta anterior. Tirava o catálogo e o pseudônimo dos sistemas, mas punha um serviço a mais entre a captura e os Validadores.

## Consequências
- Todo sistema que chama ou responde APIs Open Finance precisa instalar a biblioteca. Sistemas que não são .NET ficam sem captura até ganharem uma versão para a sua linguagem ([R09](../07-gerenciamento/riscos.md)).
- A biblioteca carrega o catálogo e precisa de uma versão nova quando as specs mudam. Um sistema com a biblioteca antiga marca endpoints novos como desconhecidos, e isso aparece na métrica ([RN04](../01-requisitos/regras-de-negocio.md#rn04)).
- A biblioteca tem metas próprias de latência e de memória, e testes de custo ([RNF01](../01-requisitos/requisitos.md#rnf01)).
- Os dois lados medem do mesmo jeito. Isso permite ao Validador PCM cruzar as pontas e comparar a medição com o que o fornecedor reporta.
