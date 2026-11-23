# Regras de Negócio

> Valem as [premissas](../00-visao-geral/premissas.md), em especial [PR01](../00-visao-geral/premissas.md#pr01): a regra oficial vem antes, e o desvio só existe com ADR ([PR03](../00-visao-geral/premissas.md#pr03)). Todas as regras estão em **rascunho**.

Relacionados: [casos de uso](casos-de-uso/README.md) · [requisitos](requisitos.md) · [contrato de envio](contrato-de-envio.md) · [confronto com a POC](confronto-com-a-poc.md) · [glossário](glossario.md) · [perguntas](../07-gerenciamento/perguntas.md)

**Coluna Origem:** `Oficial` cita a [fonte](../00-visao-geral/referencias.md) da regra; `Produto` é decisão deste projeto e pode ser mudada pela equipe. Uma regra `Produto` nunca contraria uma regra oficial sem ADR.

## Captura de tráfego
| ID | Regra | Origem |
|---|---|---|
| <a id="rn01"></a>RN01 | O Coletor captura **toda chamada Open Finance** da instituição, nas duas pontas: como **receptora**, quando um sistema da instituição chama outra participante, e como **transmissora**, quando outra participante chama a instituição. Cada chamada vira um **registro de captura** com o **papel** da instituição, nos termos da PCM oficial: `CLIENT` é quem pede os dados (receptora) e `SERVER` é quem os devolve (transmissora). Chamadas sem sucesso (4XX e 5XX) também são capturadas. | Oficial [F14](../00-visao-geral/referencias.md#f14) + Produto |
| <a id="rn02"></a>RN02 | A captura acontece na **biblioteca de captura** do Coletor. No papel `CLIENT`, ela é um handler de `HttpClient` nos sistemas que chamam. No papel `SERVER`, é um middleware nas APIs que respondem. Os dois lados medem do mesmo jeito, e a coleta ativa usa o mesmo handler. A biblioteca envia direto aos ingestores do Validador MQD e do Validador PCM ([ADR-003](../05-adr/ADR-003-captura-por-biblioteca.md), [ADR-001](../05-adr/ADR-001-um-ingestor-por-modulo.md)). | Produto |
| <a id="rn03"></a>RN03 | O registro de captura traz: papel; `clientOrgId` e `serverOrgId` (`organisationId` do Diretório); no papel `CLIENT`, o `clientSSId` (software statement) e o prefixo da URL antes de `/open-banking`; método; URL chamada; status HTTP; os instantes medidos como a PCM oficial define ([RN06](#rn06)); tamanho da resposta; o `x-fapi-interaction-id` enviado e o recebido; o caminho chamado, sem query string; `consentId` quando houver; o documento do cliente e, na família Contas, a conta, só para pseudonimizar ([RN71](#rn71), [RN76](#rn76)); a query string; e, na resposta que passa no filtro do MQD, o corpo ([RN74](#rn74)). | Oficial [F12](../00-visao-geral/referencias.md#f12) e [F14](../00-visao-geral/referencias.md#f14) + Produto |
| <a id="rn04"></a>RN04 | O endpoint é identificado pelo **template da spec oficial** (`/open-banking/accounts/v2/accounts/{accountId}/transactions`), nunca pela URL real. A versão vem da URL. Família, grupo e classe de frequência vêm do [catálogo](#rn90). URL fora do catálogo é entregue com `endpoint` vazio e `unknownEndpoint = true`: não deixa de existir para o Validador PCM. | Oficial [F12](../00-visao-geral/referencias.md#f12) + Produto |
| <a id="rn05"></a>RN05 | A captura é **assíncrona** e nunca bloqueia a chamada observada ([PR04](../00-visao-geral/premissas.md#pr04)). No caminho da chamada, a biblioteca só copia os dados e enfileira. O resto roda em segundo plano. O buffer tem limite e uma fila por destino. Se a fila encher, a biblioteca descarta o registro mais novo e conta em métrica. Com um ingestor fora do ar, ela tenta de novo com backoff, dentro do mesmo limite, sem afetar o outro destino. | Produto |
| <a id="rn05a"></a>RN05a | Toda requisição feita pela coleta ativa leva um `x-fapi-interaction-id` **novo**, UUID RFC 4122, inclusive cada página e cada repetição: o valor identifica um único par requisição-resposta e é a chave de pareamento da PCM. As páginas de uma mesma consulta são ligadas pelo `correlationId`, que é livre para quem reporta. | Oficial [F12](../00-visao-geral/referencias.md#f12) e [F14](../00-visao-geral/referencias.md#f14) |
| <a id="rn06"></a>RN06 | Os instantes seguem a definição da PCM oficial vigente na data da chamada. Desde a release 2026D: no papel `CLIENT`, `timestamp` é o momento imediatamente antes do primeiro byte enviado, e `processTimespan` vai até o **último byte** da resposta recebido, antes de qualquer processamento; no papel `SERVER`, `timestamp` é o momento em que a chamada foi recebida, e `processTimespan` vai até o último byte da resposta enviado. A biblioteca envia também `timeToFirstByte`, do `timestamp` até o primeiro byte da resposta, que era a medida do `CLIENT` na definição anterior (2026B). Todos em UTC, com milissegundos. | Oficial [F14](../00-visao-geral/referencias.md#f14), [F19](../00-visao-geral/referencias.md#f19) |
| <a id="rn06a"></a>RN06a | Chamada sem resposta é capturada mesmo assim. Timeout é registrado com **status 408** e `processTimespan` igual ao tempo esperado, como manda a PCM oficial. Erro de rede sem status sai com `outcome` = `connection-failure` e sem status. Chamada que não saiu da instituição sai com `outcome` = `cancelled-before-send`. | Oficial [F14](../00-visao-geral/referencias.md#f14) + Produto |
| <a id="rn07"></a>RN07 | O Coletor **não corrige nem julga** o que captura ([PR02](../00-visao-geral/premissas.md#pr02)). Um `x-fapi-interaction-id` diferente do enviado, um corpo fora do schema ou um status fora da spec são registrados como vieram. | Produto |
| <a id="rn08"></a>RN08 | Toda chamada Open Finance entra na captura, inclusive Token, DCR, Consentimentos e Recursos. A biblioteca filtra por destino, como manda o [contrato de envio](contrato-de-envio.md): o Validador PCM recebe todas as chamadas, e o Validador MQD só as que passam no filtro dele ([RN74](#rn74)). | Oficial [F14](../00-visao-geral/referencias.md#f14) + Produto |
| <a id="rn09"></a>RN09 | Todo registro traz a **marca do ambiente** da configuração da implantação (`dev`, `hml`, `prd` ou outro). Em produção a marca também é preenchida, para o consumidor nunca confundir a origem. | Produto |

## Coleta ativa
| ID | Regra | Origem |
|---|---|---|
| <a id="rn10"></a>RN10 | Além de capturar, o Coletor **chama** as transmissoras para coletar os dados dos consentimentos da instituição como receptora. Cada chamada feita pela coleta ativa também é capturada ([RN01](#rn01)), com a origem `coleta`. | Produto |
| <a id="rn11"></a>RN11 | Só é coletado o recurso de um consentimento `AUTHORISED`, com permissão para a família, cujo recurso esteja `AVAILABLE` na API de Recursos. Dados Cadastrais não aparecem em Recursos. | Oficial [F06](../00-visao-geral/referencias.md#f06), [F07](../00-visao-geral/referencias.md#f07) e [F09](../00-visao-geral/referencias.md#f09) |
| <a id="rn12"></a>RN12 | Os **fluxos** coletados estão na tabela abaixo. As famílias são configuráveis: a primeira versão começa pelas da POC (transações, faturas e pagamentos) e amplia aos poucos. Um fluxo é configuração, não código, e incluir um fluxo não exige deploy. | Produto |
| <a id="rn13"></a>RN13 | A janela de cada chamada sai da **data coberta** do fluxo: sem data coberta, `/transactions` dos **12 meses** anteriores; com a data coberta nos últimos **7 dias (D-6)**, `/transactions-current` da data coberta até hoje; mais antiga que isso, `/transactions` só do trecho que falta. Os limites são os do contrato oficial de cada família. | Oficial [F12](../00-visao-geral/referencias.md#f12) |
| <a id="rn14"></a>RN14 | O Coletor envia sempre o **par** `from*` e `to*`, porque enviar só um responde 422 `PARAMETRO_NAO_INFORMADO`. Faturas usam `fromDueDate` e `toDueDate`. Pagamentos de empréstimos não têm filtro de data nem paginação: a coleta é uma foto. | Oficial [F12](../00-visao-geral/referencias.md#f12) |
| <a id="rn15"></a>RN15 | O próprio dia coberto entra de novo na janela seguinte, porque ele pode não ter terminado. O Coletor não deduplica transações: ele entrega o que veio, e cada evento tem identificação própria ([RN61](#rn61)). Como o `transactionId` só é imutável depois de `TRANSACAO_EFETIVADA`, um identificador provisório pode sumir e dar lugar ao definitivo, e isso não é erro do Coletor. | Oficial [F08](../00-visao-geral/referencias.md#f08) + Produto |
| <a id="rn16"></a>RN16 | A data coberta só avança quando **todas** as páginas da coleta foram aceitas pelos dois ingestores ([RN62](#rn62)). Coleta interrompida recomeça da mesma janela, desde a primeira página. | Produto |
| <a id="rn17"></a>RN17 | A **periodicidade** é por fluxo e configurável. O padrão está na tabela abaixo. O Coletor nunca agenda mais chamadas do que cabem na cota mensal do endpoint ([RN33](#rn33)). | Produto |
| <a id="rn18"></a>RN18 | A **lista de recursos a coletar** vem do sistema de consentimentos da instituição. Ele avisa por evento a criação e a revogação de cada consentimento, e o Coletor confere a lista periodicamente para pegar um evento perdido. Consentimento revogado ou vencido sai da fila no evento ou na conferência seguinte, sem esperar o 401. O Coletor guarda também o `rejection` do consentimento (`rejectedBy` e `reason.code`), com os nomes da API de Consentimentos oficial, para a consulta do back-office ([C-04](api-de-operacao.md#consulta-de-consentimentos)). | Oficial [F12](../00-visao-geral/referencias.md#f12) + Produto |
| <a id="rn19"></a>RN19 | A coleta ativa usa as credenciais de produção da instituição, com mTLS e o token de acesso do consentimento, como qualquer receptora. O token é pedido na hora ao sistema que já guarda os tokens e fica só em memória. O Coletor nunca guarda refresh token. | Oficial [F15](../00-visao-geral/referencias.md#f15) + Produto |

### Fluxos da coleta ativa
| Família | Fluxo | Chamadas | Filtro de data | Periodicidade padrão |
|---|---|---|---|---|
| Contas | `transacoes` | `/accounts/{accountId}/transactions` e `/transactions-current` | `fromBookingDate` / `toBookingDate` | Diária |
| Cartão | `transacoes` | `/accounts/{creditCardAccountId}/transactions` e `/transactions-current` | `fromTransactionDate` / `toTransactionDate` | 6 dias |
| Cartão | `faturas` | `/accounts/{creditCardAccountId}/bills` | `fromDueDate` / `toDueDate` | Mensal |
| Empréstimo | `pagamentos` | `/contracts/{contractId}/payments` | — (foto) | Semanal |
| Renda Fixa Bancária, Renda Fixa Crédito, Renda Variável, Tesouro Direto | `transacoes` | `/investments/{investmentId}/transactions` e `/transactions-current` | `fromTransactionDate` / `toTransactionDate` | Diária |
| Fundos | `transacoes` | `/investments/{investmentId}/transactions` e `/transactions-current` | `fromTransactionConversionDate` / `toTransactionConversionDate` | Diária |

A periodicidade padrão vem da POC e ainda precisa ser conferida contra a cota de cada endpoint na [tabela de endpoints](../00-visao-geral/referencias.md#f02).

## Agendamento e lease
| ID | Regra | Origem |
|---|---|---|
| <a id="rn20"></a>RN20 | Cada **fluxo de um recurso** tem um próximo vencimento. Uma instância do Coletor pega os vencidos por **claim**, com um **lease** curto (padrão 2 minutos), renovado enquanto trabalha. Dois workers nunca coletam o mesmo fluxo ao mesmo tempo. | Produto |
| <a id="rn21"></a>RN21 | Se o worker cair, o lease vence e o fluxo volta para a fila, sem perda. O update de quem perdeu o lease não vale. | Produto |
| <a id="rn22"></a>RN22 | Cada transmissora tem o seu laço em cada instância, para que uma transmissora lenta ou no limite não segure as outras. O claim divide o trabalho entre instâncias, com um teto por claim. | Produto |
| <a id="rn23"></a>RN23 | Fluxos `bloqueado` e `em quarentena` saem da fila sozinhos e só voltam por [reativação](#rn55). | Produto |

## Limites oficiais
| ID | Regra | Origem |
|---|---|---|
| <a id="rn30"></a>RN30 | O **limite de tráfego (TPM)** de uma transmissora vale **por endpoint e por origem**, e a origem é a instituição receptora. O Coletor controla o próprio ritmo por **transmissora × endpoint**, num contador compartilhado entre as instâncias, e pede uma ficha antes de **cada** requisição, inclusive as páginas seguintes e as repetições. | Oficial [F03](../00-visao-geral/referencias.md#f03) |
| <a id="rn31"></a>RN31 | O TPM segue a classe do endpoint: baixa 1.000, média 1.500, média-alta 2.000. A alta depende da quantidade de consentimentos ativos (QCA) entre a receptora e a transmissora, pelas faixas oficiais. O Coletor calcula o QCA pela base de consentimentos da instituição. | Oficial [F03](../00-visao-geral/referencias.md#f03) |
| <a id="rn32"></a>RN32 | A janela do TPM é o **minuto cheio** (de 00,000 a 59,999). O Coletor usa uma fração configurável do TPM (padrão 90%), porque outros sistemas da instituição usam o mesmo limite ([RN35](#rn35)). | Oficial [F03](../00-visao-geral/referencias.md#f03) + Produto |
| <a id="rn33"></a>RN33 | O **limite operacional** é mensal e conta por endpoint, objeto (consentimento, recurso ou produto), cliente e receptora. Os mínimos por mês são 8 (baixa), 30 (média), 120 (média-alta), 240 (alta) e 420 para saldos e limites da conta. Só contam respostas **2XX**, e as páginas seguintes da mesma consulta não contam. | Oficial [F04](../00-visao-geral/referencias.md#f04) e [F01](../00-visao-geral/referencias.md#f01) |
| <a id="rn34"></a>RN34 | O Coletor reserva a cota **antes** da primeira página, por transmissora × endpoint × objeto × cliente × mês. Dois tetos configuráveis valem juntos. A coleta ativa usa no máximo **20%** da cota mensal, contando as repetições. E ela para quando o consumo total da instituição chega a **70%** da cota, somando o da coleta e o dos produtos. Uma reserva que não terminou em 2XX é devolvida. | Produto |
| <a id="rn35"></a>RN35 | A cota é da **instituição receptora**, não do Coletor. Os produtos da instituição que chamam o mesmo endpoint, para o mesmo objeto e cliente, gastam a mesma cota, e **os produtos vêm primeiro**. A biblioteca, no papel `CLIENT`, soma por minuto as respostas 2XX dos produtos e envia a contagem ao Coletor, que a junta ao próprio consumo ([ADR-007](../05-adr/ADR-007-tpm-e-cota.md)). | Oficial [F04](../00-visao-geral/referencias.md#f04) + Produto |
| <a id="rn36"></a>RN36 | **429:** o Coletor espera o `Retry-After` (sem ele, 60 s) e tenta de novo. O 429 não conta como falha. | Oficial [F03](../00-visao-geral/referencias.md#f03) + Produto |
| <a id="rn37"></a>RN37 | **423:** a cota daquele endpoint, objeto e cliente acabou no mês. O fluxo volta no início do mês seguinte e não conta como falha. O mês é o mês civil; o fuso usado pela transmissora para virar o mês ainda está em [PA02](#pa02). | Oficial [F04](../00-visao-geral/referencias.md#f04) |
| <a id="rn38"></a>RN38 | **529:** a transmissora passou da sua capacidade. O Coletor trata como falha transitória ([RN50](#rn50)) e reduz o ritmo naquela transmissora por um tempo configurável. | Oficial [F01](../00-visao-geral/referencias.md#f01) + Produto |
| <a id="rn39"></a>RN39 | O **timeout oficial** de cada endpoint é 15 segundos. O Coletor espera até 15 s e, sem resposta, encerra a chamada e a registra com status 408 ([RN06a](#rn06a)). | Oficial [F02](../00-visao-geral/referencias.md#f02) e [F14](../00-visao-geral/referencias.md#f14) |

## Paginação
| ID | Regra | Origem |
|---|---|---|
| <a id="rn40"></a>RN40 | O Coletor pede `page-size=1000`, o máximo oficial. A transmissora pode aplicar um máximo menor, e o Coletor aceita o tamanho que veio. | Oficial [F05](../00-visao-geral/referencias.md#f05) |
| <a id="rn41"></a>RN41 | O Coletor segue o `links.next` **exatamente como veio**, sem montar URL nem mudar filtros, até não haver `next`. | Oficial [F05](../00-visao-geral/referencias.md#f05) |
| <a id="rn42"></a>RN42 | A `pagination-key` vale até **60 minutos**. O Coletor encerra uma paginação que passe de um teto configurável (padrão 50 minutos) e a recomeça depois, desde a primeira página. | Oficial [F04](../00-visao-geral/referencias.md#f04) + Produto |
| <a id="rn43"></a>RN43 | Pela regra oficial, com a chave inválida ou expirada, a transmissora gera uma chave nova, responde com sucesso e conta a chamada na cota. Se a transmissora responder 422 nesse caso, o Coletor encerra a paginação sem repetir, com o desfecho `paginacao_recusada`, e o evento capturado mostra o desvio aos consumidores. | Oficial [F04](../00-visao-geral/referencias.md#f04) + Produto |
| <a id="rn44"></a>RN44 | Página com 5xx, timeout ou erro de rede é repetida na **mesma URL** até 3 vezes, com espera crescente. Página com 429 espera o `Retry-After` e repete. As repetições pedem ficha de TPM ([RN30](#rn30)) e não reservam cota de novo, porque página seguinte não conta. | Oficial [F04](../00-visao-geral/referencias.md#f04) + Produto |
| <a id="rn45"></a>RN45 | Cada página é enviada pela biblioteca assim que chega, como `resposta.capturada` e `chamada.capturada`. A paginação inteira nunca fica em memória. | Produto |
| <a id="rn46"></a>RN46 | Ao fim de uma paginação **completa**, o Coletor emite `paginacao.concluida`, com o número de páginas, o `meta.totalRecords` declarado (quando o contrato do endpoint o declara), a quantidade de registros recebidos e os identificadores de cada página. As páginas e o resumo compartilham o mesmo `correlationId` ([RN05a](#rn05a)). Paginação encerrada antes do fim não emite o evento. | Oficial [F05](../00-visao-geral/referencias.md#f05) + Produto |
| <a id="rn47"></a>RN47 | A coleta ativa grava os registros de cada página (transações, faturas e pagamentos) na **base de transações**, só para análise do time de engenharia de Open Finance. Cada registro leva o pseudônimo do cliente, nunca o documento em claro. O acesso é restrito ao time, e a base não é distribuída a produtos nem a outros módulos. Uma falha na gravação é contada e alertada e não segura a coleta. A retenção é pendente do jurídico ([ADR-004](../05-adr/ADR-004-base-de-transacoes-para-engenharia.md), [Q12](../07-gerenciamento/perguntas.md#q12)). | Produto |

## Falhas, bloqueio e quarentena
| ID | Regra | Origem |
|---|---|---|
| <a id="rn50"></a>RN50 | **Falha transitória** (5xx, 529, timeout, rede ou paginação encerrada antes do fim) soma uma falha e reagenda com backoff de 5 min, 30 min, 2 h, 6 h e 24 h, com teto de 24 h e variação de ±20%. Toda nova tentativa passa pela cota. | Produto |
| <a id="rn51"></a>RN51 | Depois de 5 falhas seguidas, o fluxo vai para **quarentena** e só volta por reativação. Um sucesso zera a contagem. | Produto |
| <a id="rn52"></a>RN52 | **401** em chamada de dados indica consentimento sem validade, inclusive revogado. O fluxo fica **bloqueado** e não é repetido sozinho. | Oficial [F06](../00-visao-geral/referencias.md#f06) |
| <a id="rn53"></a>RN53 | **403** com `STATUS_RESOURCE_TEMPORARILY_UNAVAILABLE` ou `STATUS_RESOURCE_PENDING_AUTHORISATION` não bloqueia: o recurso existe e pode voltar. O fluxo é reagendado com o maior passo do backoff, sem contar falha. **403** com `STATUS_RESOURCE_UNAVAILABLE` bloqueia o fluxo. | Oficial [F07](../00-visao-geral/referencias.md#f07) + Produto |
| <a id="rn54"></a>RN54 | 422 de parâmetro (`PARAMETRO_INVALIDO`, `PARAMETRO_NAO_INFORMADO`) indica defeito do Coletor ou do catálogo: soma uma falha e gera alerta para o time. | Oficial [F12](../00-visao-geral/referencias.md#f12) + Produto |
| <a id="rn55"></a>RN55 | **Reativação** de um fluxo em quarentena ou bloqueado exige usuário e motivo, e fica na auditoria. Um fluxo bloqueado só volta se o consentimento estiver `AUTHORISED` na transmissora, conferido por `GET /consents/{consentId}`. | Oficial [F06](../00-visao-geral/referencias.md#f06) + Produto |

## Envio
| ID | Regra | Origem |
|---|---|---|
| <a id="rn60"></a>RN60 | Toda chamada capturada vira um ou mais **eventos** do [contrato de envio](contrato-de-envio.md). `chamada.capturada` sai sempre e vai ao Validador PCM. `resposta.capturada` sai quando a chamada passa no filtro do MQD e vai ao Validador MQD. `paginacao.concluida` sai no fim de uma paginação completa e vai ao Validador MQD. | Produto |
| <a id="rn61"></a>RN61 | Todo evento tem um `eventId` **determinístico**, que se repete quando o mesmo fato é reenviado. É a chave de deduplicação dos ingestores. | Produto |
| <a id="rn62"></a>RN62 | O evento espera o envio num **buffer** da biblioteca, com uma fila por destino ([ADR-005](../05-adr/ADR-005-buffer-de-envio.md)). Nos sistemas da instituição, o buffer fica em memória. Na coleta ativa, ele é durável, no MongoDB do Coletor. O evento só sai do buffer quando o ingestor confirma o aceite. A garantia é **pelo menos uma vez** a partir do buffer. Depois do aceite, o produtor não guarda nada. | Produto |
| <a id="rn63"></a>RN63 | Falha transitória do ingestor é repetida com backoff e variação. Um evento recusado pela validação do ingestor não é repetido: ele é descartado, contado com o motivo, e gera alerta. | Produto |
| <a id="rn64"></a>RN64 | Com um ingestor acima da capacidade (429 ou 503 com `Retry-After`), a biblioteca reduz o envio para aquele destino. Na coleta ativa, se o buffer durável passar do limite, a coleta desacelera. A captura do tráfego nunca é pausada: se a fila encher, a biblioteca descarta e conta ([RN05](#rn05)). | Produto |
| <a id="rn64a"></a>RN64a | A PCM oficial exige que 95% dos reportes de um dia cheguem até as 8h do dia seguinte e 99% em até 7 dias, e recusa reporte com mais de 7 dias. Quem reporta é o fornecedor de Open Finance. O Validador PCM compara a medição da biblioteca com esse reporte e precisa dela antes do prazo. Por isso, o atraso de envio é medido contra o prazo de D+1 ([RNF03](requisitos.md#rnf03)). Um evento com mais de 1 hora no buffer (configurável) gera alerta crítico. | Oficial [F14](../00-visao-geral/referencias.md#f14) e [F18](../00-visao-geral/referencias.md#f18) + Produto |
| <a id="rn65"></a>RN65 | Não há ordem global entre eventos. As páginas de uma paginação saem na ordem em que chegaram, e `paginacao.concluida` sai depois da última página. | Produto |
| <a id="rn66"></a>RN66 | Todo descarte, em qualquer ponto, vira métrica e alerta, com a contagem por motivo. Não existe perda silenciosa. | Produto |

## Privacidade
| ID | Regra | Origem |
|---|---|---|
| <a id="rn70"></a>RN70 | O Coletor trata dado pessoal só para monitorar a conformidade do Open Finance e para a análise da engenharia de Open Finance ([RN47](#rn47)). O produtor não guarda evento depois do aceite. Os prazos nos Validadores e na base de transações são proposta pendente do jurídico ([Q09](../07-gerenciamento/perguntas.md#q09)). A regra oficial manda guardar por **5 anos** os registros dos mecanismos de acompanhamento e controle, e o jurídico precisa conciliar os prazos propostos com ela. | Oficial [F16](../00-visao-geral/referencias.md#f16) + Produto |
| <a id="rn71"></a>RN71 | O documento do cliente (CPF ou CNPJ) vira um **pseudônimo**: HMAC-SHA256 do documento normalizado, com a **chave única da plataforma**, guardada no cofre. A função é a mesma nas duas pontas e na coleta ativa, e só a biblioteca lê a chave. O documento em claro nunca é gravado nem sai do processo onde a biblioteca roda ([ADR-006](../05-adr/ADR-006-pseudonimo-hmac.md)). | Produto |
| <a id="rn72"></a>RN72 | A chave do pseudônimo tem versão, e todo evento traz a versão usada. A troca da chave não reescreve eventos já entregues. | Produto |
| <a id="rn73"></a>RN73 | Credenciais nunca são capturadas: `Authorization`, cookies, tokens, `client_secret` e asserções são retirados pela biblioteca, antes de qualquer envio. | Produto |
| <a id="rn74"></a>RN74 | O corpo vai **só ao Validador MQD**, e o Validador PCM nunca o recebe. A biblioteca aplica um filtro configurável. O padrão é `GET`, status 2XX, corpo não vazio e endpoint do catálogo, nos dois papéis, porque o MQD oficial valida só respostas de `GET`. O uso do MQD oficial é obrigatório como transmissora e opcional como receptora. O filtro também reduz o dado pessoal enviado, como pede a LGPD. O corpo vai inteiro, sem truncar. Acima de um tamanho máximo configurável, o corpo não é enviado, e o evento sai com o motivo `corpo_grande_demais`. O tratamento do corpo no log do ingestor é proposta pendente do jurídico ([Q03](../07-gerenciamento/perguntas.md#q03)). | Oficial [F17](../00-visao-geral/referencias.md#f17) + Produto |
| <a id="rn74a"></a>RN74a | A biblioteca recebe o filtro do MQD pela API de operação: ela lê `GET /api/v1/biblioteca/configuracao` a cada 30 s, com `If-None-Match`. Sem resposta, mantém o último filtro recebido; sem nenhum, usa o padrão embutido no pacote. A versão do filtro em uso aparece na saúde, por sistema. | Produto |
| <a id="rn75"></a>RN75 | `consentId` e `resourceId` são identificadores técnicos e saem no evento. Eles servem para investigar, e a retenção segue [RN70](#rn70). | Produto |
| <a id="rn76"></a>RN76 | A conta da família Contas vira um **pseudônimo da conta** (`accountHash`): HMAC-SHA256 de `conta\|{compeCode}\|{branchCode}\|{number}\|{checkDigit}`, com a mesma chave e a mesma versão do documento. `compeCode` com 3 dígitos e `branchCode` com 4, com zero à esquerda (`branchCode` vazio só na conta pré-paga); `number` só com os dígitos, sem zeros à esquerda; `checkDigit` em maiúscula. O campo é opcional: a biblioteca só o envia quando conhece a conta ([pseudônimo da conta](contrato-de-envio.md#pseudonimo-da-conta)). | Oficial [F12](../00-visao-geral/referencias.md#f12) + Produto |
| <a id="rn77"></a>RN77 | Cada versão da chave tem um estado: `ativa`, usada nos eventos novos, ou `so-busca`, aceita só para buscar dado antigo até o fim da retenção. Só uma versão é `ativa` por vez. O componente de pseudônimo expõe a lista das versões válidas ([ADR-009](../05-adr/ADR-009-componente-de-pseudonimo.md)). | Produto |

## Saúde e operação
| ID | Regra | Origem |
|---|---|---|
| <a id="rn80"></a>RN80 | Cada instância atualiza um sinal de vida a cada 30 s. Sem sinal há mais de 2 minutos, ou parada de forma normal, a instância conta como **parada**. | Produto |
| <a id="rn81"></a>RN81 | A saúde mostra, por transmissora: vencidos, o vencido mais antigo, coletas na última hora, 429, 423 e 529, taxa de erro, quarentena e bloqueados. Mostra também o buffer durável da coleta (tamanho, idade do mais antigo e descartes por motivo) e os descartes informados pela biblioteca em cada sistema. | Produto |
| <a id="rn82"></a>RN82 | O **semáforo** fica vermelho se nenhuma instância estiver ativa, se o atraso passar de 60 minutos ou se houver descarte; amarelo se o atraso passar de 15 minutos ou se a taxa de erro da última hora passar de 5%; verde nos demais casos. Os limites são configuráveis. O motivo nomeia o pior caso. | Produto |
| <a id="rn83"></a>RN83 | A cada minuto, uma só instância grava uma foto da fila e do ritmo, guardada por 30 dias, para os gráficos de 24 horas. | Produto |
| <a id="rn84"></a>RN84 | Toda alteração feita pela operação (reativação, mudança de periodicidade, ligar ou desligar um fluxo, configuração e transmissoras) grava usuário, data, motivo, antes e depois, mais o que chega nos cabeçalhos da [RN86](#rn86). | Produto |

## API de operação
Contrato em [api-de-operacao.md](api-de-operacao.md) e em [OpenAPI 3.1](../../openapi/coletor-operacao.yaml).

| ID | Regra | Origem |
|---|---|---|
| <a id="rn85"></a>RN85 | A API de operação só aceita o BFF do back-office e as ferramentas do Coletor, por mTLS interno ou token de serviço. No ambiente local, um token de teste fixo. `/saude/vivo` e `/saude/pronto` ficam fora da autenticação, para a orquestração. | Produto |
| <a id="rn86"></a>RN86 | Todo pedido traz `X-Correlation-Id`, `X-Usuario` e `X-Perfil`. Toda escrita traz também `X-Motivo`, e, quando houver, `X-Aprovador` e `X-Proposta-Id`. Escrita sem `X-Usuario` ou sem `X-Motivo` responde 422. Sem `X-Correlation-Id`, o Coletor gera um e o devolve. | Produto |
| <a id="rn87"></a>RN87 | Item de configuração e transmissora saem com `ETag`. A escrita exige `If-Match`: 412 se a versão mudou, 428 sem o cabeçalho. A reativação de fluxos não usa `If-Match`: ela só age sobre o fluxo que ainda está em quarentena ou bloqueado e responde por fluxo. | Produto |
| <a id="rn88"></a>RN88 | `documentHash` e `accountHash` só chegam no corpo de um `POST` de consulta, nunca na URL. O Coletor não grava esse corpo em log nem em trace. Nenhuma resposta traz documento ou conta em claro. | Produto |
| <a id="rn89"></a>RN89 | Os alertas do Coletor usam os três níveis da plataforma: severidade crítica vira `vermelho`, alta vira `amarelo` e média vira `informativo`. Os destinos de cada nível são só referências a canais, configuradas na seção `destinos-de-alerta`. Um alerta tem estado `aberto` ou `resolvido` e nunca traz dado de cliente. | Produto |

## Catálogo de endpoints
| ID | Regra | Origem |
|---|---|---|
| <a id="rn90"></a>RN90 | O catálogo sai das specs oficiais do repositório `open-finance-specs`, **fixadas por commit**, o mesmo usado pelo Simulator. Nenhuma rota é escrita à mão. | Oficial [F12](../00-visao-geral/referencias.md#f12) |
| <a id="rn91"></a>RN91 | Classe de frequência, TPM, limite operacional, SLA e timeout de cada endpoint vêm da [tabela oficial](../00-visao-geral/referencias.md#f02). Um teste compara o catálogo com a tabela. | Oficial [F02](../00-visao-geral/referencias.md#f02) |
| <a id="rn93"></a>RN93 | O template de cada endpoint precisa estar na lista de **endpoints aceitos pela PCM oficial**, porque o campo `endpoint` do reporte é um valor dessa lista, e não o caminho real. Um teste compara o catálogo com a lista, que a PCM oficial atualiza a cada quinze dias. | Oficial [F14](../00-visao-geral/referencias.md#f14) |
| <a id="rn92"></a>RN92 | Uma versão de endpoint pode ser desligada para a coleta ativa por configuração, com histórico. A captura de tráfego nunca é desligada por versão. | Produto |

## <a id="pendencias"></a>Pendências
| ID | Ponto | Situação |
|---|---|---|
| <a id="pa01"></a>PA01 | ~~Escopo da captura: receptora, transmissora e coleta ativa~~ | **Respondida:** captura tudo, ou seja, coleta ativa, tráfego `CLIENT` dos produtos e tráfego `SERVER` ([Q01](../07-gerenciamento/perguntas.md#q01)) |
| <a id="pa02"></a>PA02 | Fuso usado pelas transmissoras na virada do mês da cota | **Pendente (engenharia):** conferir na fonte oficial ([F04](../00-visao-geral/referencias.md#f04)) |
| <a id="pa03"></a>PA03 | O corpo fica bruto no log do ingestor? | **Pendente (jurídico):** proposta de corpo bruto por 7 dias, com acesso restrito ([Q03](../07-gerenciamento/perguntas.md#q03)) |
| <a id="pa04"></a>PA04 | ~~Prioridade da cota entre o Coletor e os produtos~~ | **Respondida:** os produtos vêm primeiro ([RN34](#rn34), [Q11](../07-gerenciamento/perguntas.md#q11)) |
| <a id="pa05"></a>PA05 | ~~Origem dos consentimentos e dos tokens~~ | **Respondida:** evento com conferência periódica, e token pedido na hora ([RN18](#rn18), [RN19](#rn19), [Q06](../07-gerenciamento/perguntas.md#q06)) |

## <a id="adiados"></a>Adiados
- Coleta ativa de Dados Cadastrais, saldos, limites e contratos. As famílias são configuráveis e entram aos poucos ([RN12](#rn12), [Q05](../07-gerenciamento/perguntas.md#q05)).
- Iniciação de pagamentos, Pix, portabilidade e Open Insurance.
