# Referências

## <a id="ordem-das-fontes"></a>Ordem das fontes
Quando duas fontes divergem, vale esta ordem. Uma divergência que afete o comportamento vira pergunta em aberto, nunca uma escolha silenciosa.

1. Regulação: Resolução Conjunta nº 1 e as instruções normativas do Banco Central
2. Manuais incorporados por essas normas (APIs, Monitoramento, Segurança)
3. Specs OpenAPI oficiais (APIs de dados em `open-finance-specs`, PCM em `pcm-specs`)
4. Orientações e tabelas do portal do Open Finance, inclusive as páginas do PCM e do MQD
5. Decisões deste projeto (premissas, regras de produto e ADRs)

A POC é só estudo e não entra nessa ordem. Página publicada no portal não prova vigência para uma instituição específica.

## Fontes usadas
Versão e data são as da página ou do arquivo no momento da consulta (22/11/2026). As páginas F01 a F13 são as mesmas do Simulator, lidas no acervo preservado de 30/10/2026.

| ID | Fonte | Versão / data | Usada para |
|---|---|---|---|
| <a id="f01"></a>F01 | [IN BCB 615/2025 — Manual de APIs 7.0](https://www.bcb.gov.br/content/estabilidadefinanceira/especialnor/IN615.pdf) | 7.0 | Limites, desempenho, disponibilidade, padrões |
| <a id="f02"></a>F02 | [Referência de endpoints: frequência, SLA, timeout, TPM, TPS e limite](https://openfinancebrasil.atlassian.net/wiki/spaces/OF/pages/17957025) | v27, 28/10/2026 | Classe, SLA, timeout de 15 s, TPM e limite por endpoint |
| <a id="f03"></a>F03 | [Limites de tráfego](https://openfinancebrasil.atlassian.net/wiki/spaces/OF/pages/17989722) | v10, 13/06/2025 | TPM por endpoint e origem, faixas do QCA, minuto cheio, 429, TPS e 529 |
| <a id="f04"></a>F04 | [Limites operacionais](https://openfinancebrasil.atlassian.net/wiki/spaces/OF/pages/17924220) | v5, 13/06/2025 | Contagem mensal, só 2XX, paginação não conta, `pagination-key` de 60 min, 423 |
| <a id="f05"></a>F05 | [Paginação](https://openfinancebrasil.atlassian.net/wiki/spaces/OF/pages/17377470) | captura de 30/10/2026 | `page`, `page-size`, `links`, `meta` |
| <a id="f06"></a>F06 | [Orientações — Consentimento](https://openfinancebrasil.atlassian.net/wiki/spaces/OF/pages/219480491) | captura de 30/10/2026 | Estados do consentimento, 401 por consentimento sem validade |
| <a id="f07"></a>F07 | [Orientações — Recursos](https://openfinancebrasil.atlassian.net/wiki/spaces/OF/pages/219512943) | captura de 30/10/2026 | Estados do recurso e 403 `STATUS_RESOURCE_*`; o 202 com o corpo vazio enquanto a lista é preparada, por até 5 minutos depois da criação do consentimento, e o 504 depois disso, com retry exponencial recomendado à receptora (lido em 03/12/2026) |
| <a id="f08"></a>F08 | [Orientações — Contas](https://openfinancebrasil.atlassian.net/wiki/spaces/OF/pages/1739096252) | captura de 30/10/2026 | `transactionId` provisório e definitivo |
| <a id="f09"></a>F09 | [Orientações — Dados Cadastrais](https://openfinancebrasil.atlassian.net/wiki/spaces/OF/pages/287965185) | captura de 30/10/2026 | Dados Cadastrais fora de Recursos |
| <a id="f12"></a>F12 | Specs OpenAPI em `open-finance-specs` (ex.: [Contas 2.4.2](https://raw.githubusercontent.com/OpenBanking-Brasil/openapi/main/swagger-apis/accounts/2.4.2.yml)) | fixadas por commit ([ADR-008](../05-adr/ADR-008-catalogo-das-specs.md)) | Contratos, parâmetros, janelas de data, `x-fapi-interaction-id` obrigatório e espelhado |
| <a id="f13"></a>F13 | [Cabeçalhos HTTP](https://openfinancebrasil.atlassian.net/wiki/spaces/OF/pages/17377351) | v3, 25/09/2025 | `x-fapi-interaction-id`, `Retry-After`. A página marca o cabeçalho como não obrigatório, e os swaggers de produto ([F12](#f12)) o marcam como obrigatório: vale o swagger, pela ordem das fontes |
| <a id="f14"></a>F14 | PCM: [Reporte](https://openfinancebrasil.atlassian.net/wiki/spaces/OF/pages/37879861/Reporte), [Processamento](https://openfinancebrasil.atlassian.net/wiki/spaces/OF/pages/37912631/Processamento), [Manual de Integração](https://openfinancebrasil.atlassian.net/wiki/spaces/OF/pages/37945515), [Documentação da API](https://openfinancebrasil.atlassian.net/wiki/spaces/OF/pages/1062109185), [Endpoints aceitos](https://openfinancebrasil.atlassian.net/wiki/spaces/OF/pages/1069350926), [spec OAS](https://raw.githubusercontent.com/OpenBanking-Brasil/pcm-specs/refs/heads/feature/correct-paths/PCM-current.openapi.yaml) | Reporte v56 (26/08/2026); Processamento v12 (03/12/2025); Manual v14 (08/10/2026); API v3.9.3 (página v14, 18/11/2026); Endpoints aceitos v16 (27/10/2026) | Duas pontas (`CLIENT` e `SERVER`), campos do reporte, `timestamp` e `processTimespan`, 408 no timeout, lote de até 5.000, pareamento pelo `fapiInteractionId`, janela de 7 dias |
| <a id="f15"></a>F15 | Perfil de segurança do Open Finance (mTLS e FAPI) | **a confirmar:** a pesquisa não localizou a página vigente | Credenciais da coleta ativa ([RN19](../01-requisitos/regras-de-negocio.md#rn19)) |
| <a id="f16"></a>F16 | [Resolução Conjunta nº 1/2020, texto consolidado](https://normativos.bcb.gov.br/Lists/Normativos/Attachments/51028/Res_Conj_0001_v10_L.pdf) e a [LGPD, Lei nº 13.709/2018](https://www.planalto.gov.br/ccivil_03/_ato2015-2018/2018/lei/l13709.htm) | Arquivo v10, com a Resolução Conjunta nº 21 de 22/10/2026 | Guarda por 5 anos dos registros de acompanhamento e controle (art. 49, IX, com o art. 40); finalidade e minimização |
| <a id="f17"></a>F17 | MQD: [mqd-client](https://github.com/OpenBanking-Brasil/mqd-client), [Especificação Técnica](https://openfinancebrasil.atlassian.net/wiki/spaces/OF/pages/362578617), [Documentação da API](https://openfinancebrasil.atlassian.net/wiki/spaces/OF/pages/362578918), [Manual de Instalação](https://openfinancebrasil.atlassian.net/wiki/spaces/OF/pages/362578967), [Endpoints validados](https://openfinancebrasil.atlassian.net/wiki/spaces/OF/pages/619413971) | App v.2.3.3 (19/11/2026); API 2.4.0; páginas v6 a v8 (06/08/2026); endpoints validados v7 (18/06/2026) | O que o MQD valida (corpo de `GET`), modo transmissora obrigatório, o que vai ao servidor central |
| <a id="f18"></a>F18 | IN BCB nº 706/2026 — Manual de Monitoramento v3.0 | 29/01/2026, em vigor desde a publicação (02/02/2026); revoga a IN 575/2024 | Prazos do PCM (95% até 8h de D+1, 99% em 7 dias), limites de não pareados, MQD obrigatório como transmissora |
| <a id="f19"></a>F19 | [Release Notes do Open Finance Brasil](https://openfinancebrasil.atlassian.net/wiki/spaces/OF/pages/1118306305) | Release 2026D, 17/11/2026, em vigor | Nova definição de `processTimespan`: no `CLIENT`, até o último byte recebido, antes de qualquer processamento; no `SERVER`, até o último byte da resposta enviado. A definição anterior (2026B) ia até o primeiro byte no `CLIENT` |

Não foram encontradas nas fontes públicas: um prazo específico para guardar logs brutos de chamadas de API, uma regra de idempotência na API do PCM e um método de correção (PUT) de reportes já aceitos.

## Divergências entre fontes oficiais
| Tema | Fonte A | Fonte B | O que vale aqui |
|---|---|---|---|
| `x-fapi-interaction-id` obrigatório | Cabeçalhos HTTP ([F13](#f13)): não | Swaggers de produto ([F12](#f12)): sim | Obrigatório, pela ordem das fontes |
| Tolerância mensal do prazo do PCM | FAQ do PCM: até 4 vezes em 30 dias | IN 706 ([F18](#f18)): até 3 dias por mês | A IN 706 |
| Frequência de envio do MQD | Manual de Instalação: 15 min | README do repositório: 2 h | Não afeta o Coletor |

## Material interno
- POC: repositório OpenToken, commit `d3fe839` ([confronto](../01-requisitos/confronto-com-a-poc.md))
- Simulator: repositório `open-finance-simulator`, que é o padrão da documentação e a fonte de dados dos testes
- Back-office: repositório `open-finance-backoffice`, commit `a18e389`, com a lista dos pedidos aos módulos (T-01 a T-11 e C-01 a C-10) e o contrato do BFF ([API de operação](../01-requisitos/api-de-operacao.md))
