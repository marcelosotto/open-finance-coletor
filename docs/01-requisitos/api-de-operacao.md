# API de operação

> **Versão 0.6.0, com o payload da última coleta** (a 0.5.0 trouxe todas as famílias da coleta, a 0.4.0 trouxe a agenda da coleta, a 0.3.0 veio da spec 009, e a 0.2.0, da spec 008). É a API de consulta e configuração do Coletor. O contrato está em [OpenAPI 3.1](../../openapi/coletor-operacao.yaml), com Swagger UI em `/swagger`.

Relacionados: [regras de negócio](regras-de-negocio.md#api-de-operação) · [contrato de envio](contrato-de-envio.md) · [modelo de dados](../04-dados/modelo-de-dados.md) · [operação](../08-operacao/README.md) · [ADR-009](../05-adr/ADR-009-componente-de-pseudonimo.md)

**Quem chama:**
- o **BFF do back-office**, que fica na frente das APIs de cada módulo e serve as telas no portal interno da instituição. Ele tem três perfis: `atendimento`, `configuracao` e `engenharia`;
- as ferramentas do próprio Coletor.

A API roda nas instâncias com o papel `operacao`. O gateway lê o filtro do MQD e conta a cota dos produtos sozinho, sem chamar esta API ([RN74a](regras-de-negocio.md#rn74a), [ADR-010](../05-adr/ADR-010-gateway-de-medicao.md)).

Nenhuma tela chama esta API direto. O perfil chega em `X-Perfil` só para registro: quem decide o que cada perfil vê é o BFF.

**Origem do pedido:** a lista "APIs necessárias dos módulos" do repositório do back-office, no commit `a18e389`, com os pedidos T-01 a T-11 (para todos os módulos) e C-01 a C-10 (para o Coletor). As rotas de lá eram proposta, e o Coletor decidiu o caminho final abaixo.

## <a id="regras-comuns"></a>Regras comuns
| Regra | Como fica no Coletor | Pedido |
|---|---|---|
| Contrato | OpenAPI 3.1 em `openapi/coletor-operacao.yaml`, versionado com o código. Swagger UI em `/swagger`, atrás da mesma autenticação | T-01 |
| Autenticação | Só o BFF e as ferramentas do Coletor. mTLS interno ou token de serviço, conforme o time de infra ([Q15](../07-gerenciamento/perguntas.md#q15)). No ambiente local, um token de teste fixo | T-02 |
| Cabeçalhos | `X-Correlation-Id` em todo pedido (o Coletor gera um se faltar e devolve na resposta). `X-Usuario` e `X-Perfil` em todo pedido. Nas escritas, também `X-Motivo` (obrigatório), `X-Aprovador` e `X-Proposta-Id`. Os valores vão para a auditoria e o histórico, com o antes e o depois ([RN86](regras-de-negocio.md#rn86)) | T-03 |
| Concorrência | Todo item de configuração e toda transmissora saem com `ETag`. Toda escrita nesses itens exige `If-Match`: 412 se a versão mudou, 428 sem o cabeçalho ([RN87](regras-de-negocio.md#rn87)) | T-04 |
| Erros | `application/problem+json` (RFC 9457), com `errors[]` por campo no 422 | T-05 |
| Paginação | Por cursor: `limite` (padrão 100, até 500) e `cursor` opaco. Resposta `{ "itens": [], "proximoCursor": "..." }` | T-06 |
| Tempo | UTC, ISO 8601 com milissegundos. Período `de` (incluso) e `ate` (excluso) | T-07 |
| Privacidade | `documentHash` e `accountHash` só no corpo de um `POST` de consulta, nunca na URL. O Coletor não grava em log o corpo dessas consultas. Nenhuma resposta traz documento ou conta em claro ([RN88](regras-de-negocio.md#rn88)) | T-08 |
| Desempenho | A consulta de consentimentos responde em até 1 s no p95 ([RNF14](requisitos.md#rnf14)). Consentimento não é série no tempo, então a janela de 90 dias não se aplica a ela | T-09 |
| Saúde do processo | `GET /saude/vivo` e `GET /saude/pronto`, fora do prefixo `/api/v1` e sem autenticação, para a orquestração | T-10 |
| Nomes | Nome oficial onde existe: `consentId`, `status`, `permissions`, `rejection`, `resourceId`, `type`, `organisationId`, `documentHash`, `accountHash`, `hmacKeyVersion`. Os campos próprios desta API ficam em português, como o BFF pediu (`familia`, `dataCoberta`, `estado`) | T-11 |

## Rotas
Prefixo `/api/v1`. "Perfil" é o perfil que o BFF usa para chamar a rota; o Coletor só registra.

| Método e rota | O que faz | Perfil no BFF | Pedido |
|---|---|---|---|
| `POST /consentimentos/consultas` | Consentimentos, recursos e fluxos de um cliente, por `documentHashes[]`, `accountHashes[]` ou `consentId`. Um critério por vez | atendimento, engenharia | C-04 |
| `GET /saude` | Semáforo e motivo, tabela por transmissora, captura, envio, buffer, base de transações e instâncias ([RN80](regras-de-negocio.md#rn80) a [RN82](regras-de-negocio.md#rn82)) | configuracao, engenharia | C-05 |
| `GET /saude/series?transmissora=&de=&ate=` | Fotos por minuto para os gráficos de 24 h ([RN83](regras-de-negocio.md#rn83)). Janela de até 24 h por pedido | configuracao, engenharia | C-05 |
| `GET /fluxos?estado=&transmissora=&familia=&fluxo=&atrasados=&consentId=&resourceId=&desfecho=&codigo=&comFalha=&ordem=&cursor=` | Fluxos em qualquer estado, ou só os de um estado: `ativo`, `desligado`, `em_quarentena` ou `bloqueado`. Com `ordem=proximaColeta`, pela próxima coleta ([RN94](regras-de-negocio.md#rn94)). Pelo último desfecho e código ([RN95](regras-de-negocio.md#rn95)) | engenharia | C-06, C-12 |
| `GET /fluxos/falha?id=` | A última falha guardada no fluxo, com a chamada que falhou ([RN96](regras-de-negocio.md#rn96)) | engenharia | C-12 |
| `GET /erros?transmissora=&horas=` | As coletas sem sucesso por transmissora, endpoint, desfecho e código, em ordem de impacto ([RN95](regras-de-negocio.md#rn95)) | configuracao, engenharia | C-12 |
| `GET /erros/evolucao?transmissora=&familia=&fluxo=&endpoint=&desfecho=&codigo=&horas=` | Um erro por hora, com o começo do problema ([RN95](regras-de-negocio.md#rn95)) | configuracao, engenharia | C-12 |
| `GET /fluxos/resumo` | Os números dos fluxos por transmissora e por família, com os totais ([RN94](regras-de-negocio.md#rn94)) | configuracao, engenharia | C-05, C-06 |
| `GET /fluxos/registros?id=&limite=` | O payload guardado da última coleta de um fluxo, lido da base de transações, para a busca do cliente ([RN47a](regras-de-negocio.md#rn47a)) | atendimento, engenharia | Dono do produto |
| `POST /fluxos/reativacoes` | Reativa até 500 fluxos por `fluxoId`, com `motivo`. Resposta por fluxo, com a reativação do [UC08](casos-de-uso/README.md#uc08) ([RN55](regras-de-negocio.md#rn55)) | engenharia | C-06 |
| `GET /auditoria?fluxoId=&cursor=` | Auditoria de um fluxo ([RN84](regras-de-negocio.md#rn84)) | engenharia | C-06 |
| `GET /configuracao/{secao}` e `PUT /configuracao/{secao}` | Seções `fluxos`, `cota`, `filtro-mqd`, `semaforo`, `coleta` e `destinos-de-alerta` | configuracao, engenharia | C-07, C-09 |
| `GET /configuracao/historico?secao=&cursor=` | Histórico das mudanças, com antes e depois | configuracao, engenharia | C-07 |
| `GET /transmissoras` e `GET /transmissoras/{organisationId}` | Instituições chamadas pela coleta ativa | configuracao, engenharia | C-08 |
| `POST /transmissoras` e `PATCH /transmissoras/{organisationId}` | Cria ou muda `nome` e `ativa` | configuracao | C-08 |
| `GET /alertas?estado=&nivel=&cursor=` | Alertas do Coletor, nos três níveis da plataforma ([RN89](regras-de-negocio.md#rn89)) | configuracao, engenharia | C-10 |

### <a id="consulta-de-consentimentos"></a>Consulta de consentimentos (C-04)
Pedido:
- `documentHashes[]`, com `hash` e `hmacKeyVersion` em cada item, até 10 (uma por versão válida da chave);
- ou `accountHashes[]`, no mesmo formato;
- ou `consentId`;
- mais `limite` e `cursor`.

Mais de um critério, ou nenhum, responde 422. Nada encontrado responde 200 com `itens` vazio. O `accountHash` é procurado na versão da chave do consentimento que o tem.

Resposta, por consentimento:
- `consentId`, `transmissora` (`organisationId` e `nome`), `status`, `permissions` e `atualizadoEm`;
- `rejection`, como na API de Consentimentos oficial: `rejectedBy` (`USER`, `ASPSP` ou `TPP`) e `reason.code` ([F12](../00-visao-geral/referencias.md#f12)). Sem rejeição, `null`;
- `recursos[]`: `resourceId`, `type` e `status` (`AVAILABLE`, `UNAVAILABLE`, `TEMPORARILY_UNAVAILABLE`, `PENDING_AUTHORISATION`);
- `fluxos[]`: `fluxoId`, `familia`, `fluxo`, `estado` (`ativo`, `desligado`, `bloqueado`, `em_quarentena`), `motivo`, `periodicidade`, `dataCoberta`, `ultimaColetaEm`, `ultimoDesfecho`, `ultimoCodigoDeErro`, `falhasSeguidas`, `proximoVencimento` e `atrasoMinutos`.

**Famílias e fluxos (0.5.0).** O par `familia` / `fluxo` é um dos da [tabela de fluxos](regras-de-negocio.md#fluxos-da-coleta-ativa), com o `type` de Recursos de cada família em [Famílias e permissões](regras-de-negocio.md#familias-e-permissoes):

| `familia` | `fluxo` | Nome oficial da família | `dataCoberta` |
|---|---|---|---|
| `recursos` | `recursos` | Recursos | Sempre `null` |
| `contas` | `transacoes` | Contas | Sim, depois da primeira coleta com sucesso |
| `cartao` | `transacoes` | Cartão de Crédito | Sim |
| `cartao` | `faturas` | Cartão de Crédito | Sim |
| `emprestimo` | `pagamentos` | Empréstimo | Sempre `null` (foto) |
| `financiamento` | `pagamentos` | Financiamento | Sempre `null` (foto) |
| `adiantamento_a_depositantes` | `pagamentos` | Adiantamento a Depositantes | Sempre `null` (foto) |
| `direitos_creditorios` | `pagamentos` | Direitos Creditórios Descontados | Sempre `null` (foto) |
| `cambio` | `eventos` | Câmbio | Sempre `null` (foto paginada) |
| `renda_fixa_bancaria` | `transacoes` | Renda Fixa Bancária | Sim |
| `renda_fixa_credito` | `transacoes` | Renda Fixa Crédito | Sim |
| `renda_variavel` | `transacoes` | Renda Variável | Sim |
| `tesouro_direto` | `transacoes` | Tesouro Direto | Sim |
| `fundos` | `transacoes` | Fundos | Sim |

Num fluxo com data coberta, `dataCoberta` é `null` até a primeira coleta com sucesso; depois, é o último dia que os dois ingestores aceitaram ([RN16](regras-de-negocio.md#rn16)). Numa foto, a coleta traz tudo o que o contrato devolve a cada vez, e o acompanhamento é `ultimaColetaEm`.

O Coletor conhece só os consentimentos da coleta ativa, que vêm do sistema de consentimentos ([RN18](regras-de-negocio.md#rn18)).

### Configuração (C-07 e C-09)
Cada seção fica no MongoDB, com versão e histórico, como a seção `fluxos` da spec 006. O `ETag` é a versão. O valor da configuração do serviço é só o inicial, gravado como versão 1 quando a seção ainda não existe. Toda instância relê as seções a cada 30 s e aplica sem reiniciar ([RNF12](requisitos.md#rnf12)).

| Seção | Conteúdo | Validação (422) |
|---|---|---|
| `fluxos` | `ligados[]` (`familia`, `fluxo`, `periodicidade`), `periodicidadeDeRecursos` e `versoesDesligadas[]` ([UC12](casos-de-uso/README.md#uc12)). Os pares aceitos em `ligados[]` são os da [tabela de fluxos](regras-de-negocio.md#fluxos-da-coleta-ativa). A versão 1 da seção é a tabela toda ligada; uma seção gravada antes da 0.5.0 continua como estava, e os fluxos novos entram quando alguém os liga | Como na spec 006: fluxo e versão do catálogo, periodicidade que cabe na cota ([RN17](regras-de-negocio.md#rn17)) |
| `cota` | `tetoDaColetaPct` (padrão 20) e `paradaPeloTotalPct` (padrão 70) ([RN34](regras-de-negocio.md#rn34)) | De 0 a 100, e o teto da coleta não pode passar da parada pelo total |
| `filtro-mqd` | `metodos`, `statusDe`, `statusAte`, `corpoNaoVazio` e `soEndpointDoCatalogo` ([RN74](regras-de-negocio.md#rn74), [RN74a](regras-de-negocio.md#rn74a)) | Métodos conhecidos, status de 100 a 599 com o início antes do fim. O filtro nunca deixa passar corpo ao Validador PCM |
| `semaforo` | `vermelhoAtrasoMinutos` (60), `amareloAtrasoMinutos` (15) e `amareloTaxaDeErroPct` (5) ([RN82](regras-de-negocio.md#rn82)) | Maiores que zero, e o amarelo abaixo do vermelho |
| `coleta` | `leaseSegundos` (120), `tetoPorClaim` (50), `fracaoDoTpm` (0,9) e `timeoutSegundos` (15) ([RN20](regras-de-negocio.md#rn20), [RN22](regras-de-negocio.md#rn22), [RN32](regras-de-negocio.md#rn32), [RN39](regras-de-negocio.md#rn39)) | Maiores que zero, fração do TPM até 1, timeout até 15 s. O backoff e as 5 falhas até a quarentena são fixos ([UC07](casos-de-uso/README.md#uc07)) |
| `destinos-de-alerta` | Por nível (`vermelho`, `amarelo`, `informativo`), só referências a canais, nunca endereço ou credencial ([RN89](regras-de-negocio.md#rn89)) | Referência que está na lista de canais conhecidos da configuração do serviço |

### Transmissoras (C-08)
- Campos: `organisationId`, `nome` e `ativa`. O nome é o que aparece na saúde e nas consultas; sem cadastro, sai o `organisationId`.
- O endereço, o certificado e o QCA do banco não entram: a coleta vai pelo proxy do fornecedor, que conhece o banco pelo consentimento, e o QCA é calculado ([ADR-010](../05-adr/ADR-010-gateway-de-medicao.md)).
- Não há `DELETE`: uma transmissora sai da coleta com `ativa = false`, e os fluxos dela param de entrar no claim em até 30 s. O histórico fica.
- `organisationId` repetido no cadastro responde 409.

### Fluxos (C-06)
**Lista (spec 009).** Sem `estado`, vêm os fluxos em todos os estados; com `estado`, só os daquele estado. Os valores aceitos são `ativo`, `desligado` (o fluxo saiu da configuração), `em_quarentena` e `bloqueado`; outro valor responde 422. Os filtros `transmissora` e `familia` e o cursor continuam como na 0.2.0, e o cursor vale só para o mesmo `estado`. Cada fluxo traz o `motivo` gravado com o estado (por exemplo, `consentimento_revogado` ou `fluxo_desligado`), ou `null`.

**Agenda da coleta (0.4.0).** Cada fluxo traz também a `periodicidade` gravada no documento, em ISO 8601 (`P1D`, `P6D`, `P7D`, `P1M`), como na consulta de consentimentos. Entram três filtros opcionais, que somam com os de antes:
- `atrasados=true`: só os fluxos `ativo` com `proximoVencimento` antes de agora, no relógio do Coletor. Com `false` ou sem o parâmetro, não filtra. Outro valor responde 422. Diferente do "vencido" do resumo, aqui não entram o consentimento nem o recurso;
- `consentId` e `resourceId`: igualdade exata.

Sem `ordem`, a lista continua por `fluxoId`. Com `ordem=proximaColeta`, ela vem por `proximoVencimento` crescente, com o `fluxoId` no desempate; um fluxo sem vencimento vem antes dos outros. O cursor guarda o vencimento e o `fluxoId` do último item, então as páginas não repetem nem pulam fluxo, mesmo com vencimentos iguais. Ele vale só para a mesma ordem e o mesmo `estado`. Outro valor de `ordem` responde 422, com o campo `ordem` em `errors`, como os outros parâmetros.

**Resumo (spec 009).** `GET /fluxos/resumo` responde, sem paginação, `{ atualizadoEm, totais, itens }`. Cada item é uma transmissora com fluxo ou cadastro, em ordem de `organisationId`:
- `organisationId`, `nome` (o cadastrado; sem cadastro, o `organisationId`) e `ativa` (sem cadastro, verdadeiro);
- `total`, `ativos`, `desligados`, `emQuarentena`, `bloqueados` e `vencidos`;
- `vencidoMaisAntigoEm`, `atrasoMinutos` (minutos inteiros desde o vencido mais antigo; zero sem vencido) e `ultimaColetaEm`;
- `familias[]`, com os mesmos números por família.

"Vencido" é o mesmo da saúde: fluxo ativo, consentimento e recurso valendo e vencimento passado ([RN81](regras-de-negocio.md#rn81), [RN94](regras-de-negocio.md#rn94)). O resumo é lido na hora, só do MongoDB, e responde também numa instância só com o papel `operacao`. Ele não traz as respostas 429, 423 e 529 nem a taxa de erro, que ficam na saúde.

**Registros da última coleta (0.6.0).** `GET /fluxos/registros?id={fluxoId}&limite={n}` responde `{ fluxoId, transmissora, familia, fluxo, resourceId, coletadoEm, correlationId, total, registros[] }`, com cada item em `{ pagina, registro }` e o `registro` como objeto JSON ([RN47a](regras-de-negocio.md#rn47a)):
- `id` é obrigatório: o `fluxoId` de `fluxos[]` da consulta de consentimentos. O Coletor acha o fluxo pelo id, sem quebrar o texto, porque o `resourceId` pode ter dois-pontos;
- a última coleta é o `correlationId` com o maior `coletadoEm` do recurso. Os registros dela vêm pela página, até `limite` (padrão 50, de 1 a 200), e `total` conta todos. Sem registro, `coletadoEm` e `correlationId` vêm `null`, `total` 0 e `registros` vazio;
- `id` ausente ou `limite` fora da faixa respondem **400**, com `errors[]` por campo como no 422 das outras rotas. Fluxo inexistente responde 404. Base desligada por configuração, o padrão em produção até a [Q12](../07-gerenciamento/perguntas.md#q12), ou ClickHouse fora do ar respondem 503;
- o pseudônimo do cliente nunca sai na resposta nem vai para log.

### <a id="zoom-dos-erros"></a>Zoom dos erros (0.7.0, C-12)
O pedido veio da tela de saúde do back-office: o cartão "Coletas na última hora" dizia quantas coletas tinham falhado, mas não onde nem por quê, e a agenda parecia normal porque os fluxos com 500 seguem reagendados pelo backoff. O analista desce do total até a chamada ([RN95](regras-de-negocio.md#rn95), [RN96](regras-de-negocio.md#rn96)):
- `GET /erros` responde `{ atualizadoEm, de, ate, horas, totais { coletas, comFalha, semSucesso, taxaDeErro }, itens[] }`. Com `horas=1` (o padrão), a janela é a última hora, como a da saúde, e `comFalha` conta como o "com erro" dela. Cada item traz `transmissora`, `nome`, `familia`, `fluxo`, `endpoint`, `desfecho`, `codigo`, `contaFalha`, `ocorrencias`, `coletasDoEndpoint`, `fluxosAfetados`, `ultimaEm`, `aindaAcontecendo`, `explicacao` e `regra`;
- `GET /erros/evolucao` responde uma linha por hora (`hora`, `coletas`, `comFalha`, `ocorrencias`), da mais velha para a hora corrente, com `inicioDoProblema`, `comecouAntesDaJanela`, `ultimaEm` e `aindaAcontecendo`. O padrão é 24 horas, até 48;
- a lista de fluxos aceita `fluxo`, `desfecho` e `codigo` (igualdade), `comFalha=true` e `ordem=ultimaFalha` (a falha mais nova primeiro, o fluxo sem falha guardada no fim), e cada fluxo traz `ultimoCorrelationId`, `ultimaFalhaEm` e `faltamParaQuarentena`;
- `GET /fluxos/falha?id={fluxoId}` responde o fluxo (`estado`, `falhasSeguidas`, `faltamParaQuarentena`, `proximoVencimento`) e a `ultimaFalha`, com a `explicacao`, a `regra` e a `chamada`. Sem `id`, 400; fluxo inexistente, 404.

Os erros, a evolução e a chamada vêm da tabela de execuções da base de transações, no ClickHouse; o MongoDB dá só o estado dos fluxos ([ADR-012](../05-adr/ADR-012-execucoes-da-coleta-no-clickhouse.md)). `horas` fora de 1 a 48 responde 422. Com a base de transações desligada por configuração, o padrão em produção até a [Q12](../07-gerenciamento/perguntas.md#q12), as três leituras respondem 503 ("a base de transações está desligada neste ambiente"); com o ClickHouse fora do ar, também 503.

A reativação responde por fluxo:

| Resultado | Quando |
|---|---|
| `reativado` | O fluxo estava em quarentena ou bloqueado e voltou a `ativo` |
| `nao_reativavel` | O fluxo não está em quarentena nem bloqueado |
| `consentimento_revogado` | O consentimento está revogado na base de consentimentos |
| `consentimento_nao_autorizado` | A transmissora respondeu um estado diferente de `AUTHORISED` |
| `sem_resposta` | A conferência na transmissora não respondeu; tentar de novo depois |
| `nao_encontrado` | O `fluxoId` não existe |

### Alertas (C-09 e C-10)
| Severidade no Coletor | Nível na plataforma |
|---|---|
| Crítica | `vermelho` |
| Alta | `amarelo` |
| Média | `informativo` |

Cada alerta tem `alertaId`, `tipo`, `nivel`, `estado` (`aberto` ou `resolvido`), `abertoEm`, `resolvidoEm`, `transmissora` quando houver, e um `detalhe` sem dado de cliente. A lista de alertas está no [guia de operação](../08-operacao/README.md#alertas).

## <a id="decisoes"></a>O que o Coletor aceitou, alterou ou recusou
| Pedido | Situação | O que mudou em relação ao pedido |
|---|---|---|
| T-01 a T-03, T-05 a T-08, T-10 | ✅ Aceito | `X-Correlation-Id` gerado pelo Coletor quando falta. `X-Motivo` obrigatório em toda escrita |
| T-04 | ✏️ Alterado | `If-Match` vale para configuração e transmissoras. A reativação de fluxos não usa `If-Match`: ela só age sobre fluxos que ainda estão em quarentena ou bloqueados, e responde por fluxo |
| T-09 | ✏️ Alterado | p95 de 1 s na consulta de consentimentos. A janela de 90 dias não se aplica |
| T-11 | ✅ Aceito | Campos próprios em português, como o BFF pediu. O contrato de envio continua com campos próprios em inglês |
| C-01 | ✅ Aceito | `accountHash` no contrato de envio 0.5.0, só para a família Contas ([RN76](regras-de-negocio.md#rn76)) |
| C-02 | ✅ Aceito, pendente do time de segurança | Pacote `OpenFinance.Coletor.Pseudonimo` ([ADR-009](../05-adr/ADR-009-componente-de-pseudonimo.md), [Q16](../07-gerenciamento/perguntas.md#q16)) |
| C-03 | ✏️ Alterado | A rejeição fica como `rejection.rejectedBy` e `rejection.reason.code`, a estrutura oficial da API de Consentimentos, no lugar de `rejectedBy` e `rejectionReason` soltos |
| C-04 | ✏️ Alterado, ampliado na 0.5.0 | `rejection` no formato oficial; `fluxoId` em cada fluxo, para a reativação. Na 0.5.0, os fluxos cobrem todas as famílias que aparecem na API de Recursos |
| C-05, C-06 | ✅ Aceito, ampliado na 0.3.0 e na 0.4.0 | Rotas como pedidas. Na spec 009, a lista aceita qualquer estado e traz o `motivo`, e entra `GET /fluxos/resumo`, com os números por transmissora. Na 0.4.0, a lista traz a `periodicidade`, filtra por `atrasados`, `consentId` e `resourceId` e ordena pela próxima coleta. Série limitada a 24 h por pedido. A reativação responde com os resultados da spec 006, mais `nao_encontrado` |
| C-07 | ✅ Aceito | O gateway relê a seção `filtro-mqd` a cada 30 s ([RN74a](regras-de-negocio.md#rn74a)). As rotas da biblioteca saíram com o [ADR-010](../05-adr/ADR-010-gateway-de-medicao.md). A seção `familias` virou a seção `fluxos`, que já existia |
| C-08 | ✏️ Alterado | Sem `DELETE`: `ativa = false`. Só `nome` e `ativa`: sem `urlBase`, certificado nem QCA, porque a coleta vai pelo proxy ([ADR-010](../05-adr/ADR-010-gateway-de-medicao.md)) |
| C-09 | ✅ Aceito | `destinos-de-alerta` é uma seção de `/configuracao/{secao}` |
| C-10 | ✅ Aceito | |
| C-12 | ✅ Aceito na 0.7.0 (spec 011) | O zoom dos erros: `GET /erros`, `GET /erros/evolucao`, os filtros da lista pelo último desfecho e `GET /fluxos/falha`, com a última falha guardada no fluxo ([RN95](regras-de-negocio.md#rn95), [RN96](regras-de-negocio.md#rn96)) |

Nada foi recusado.
