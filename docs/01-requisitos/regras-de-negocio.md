# Regras de Negócio

> Valem as [premissas](../00-visao-geral/premissas.md), em especial [PR01](../00-visao-geral/premissas.md#pr01): a regra oficial vem antes, e o desvio só existe com ADR ([PR03](../00-visao-geral/premissas.md#pr03)). Todas as regras estão em **rascunho**.

Relacionados: [casos de uso](casos-de-uso/README.md) · [requisitos](requisitos.md) · [contrato de saída](contrato-de-saida.md) · [confronto com a POC](confronto-com-a-poc.md) · [glossário](glossario.md) · [perguntas](../07-gerenciamento/perguntas.md)

**Coluna Origem:** `Oficial` cita a [fonte](../00-visao-geral/referencias.md) da regra; `Produto` é decisão deste projeto e pode ser mudada pela equipe. Uma regra `Produto` nunca contraria uma regra oficial sem ADR.

## Captura de tráfego
| ID | Regra | Origem |
|---|---|---|
| <a id="rn01"></a>RN01 | O Coletor captura **toda chamada Open Finance** da instituição, nas duas pontas: como **receptora**, quando um sistema da instituição chama outra participante, e como **transmissora**, quando outra participante chama a instituição. Cada chamada vira um **registro de captura** com o **papel** da instituição, nos termos do PCM: `CLIENT` é quem pede os dados (receptora) e `SERVER` é quem os devolve (transmissora). Chamadas sem sucesso (4XX e 5XX) também são capturadas. | Oficial [F14](../00-visao-geral/referencias.md#f14) + Produto |
| <a id="rn02"></a>RN02 | A captura acontece em **adaptadores** (uma biblioteca no processo que chama ou responde, e um exportador do gateway), que enviam os registros para a **API de captura** do Coletor. Onde cada adaptador fica depende de [Q02](../07-gerenciamento/perguntas.md#q02). | Produto |
| <a id="rn03"></a>RN03 | O registro de captura traz: papel; `clientOrgId` e `serverOrgId` (`organisationId` do Diretório); no papel `CLIENT`, o `clientSSId` (software statement) e o prefixo da URL antes de `/open-banking`; método; URL chamada; status HTTP; os instantes medidos como o PCM define ([RN06](#rn06)); tamanho da resposta; o `x-fapi-interaction-id` enviado e o recebido; `consentId` quando houver; o documento do cliente, só para pseudonimizar ([RN71](#rn71)); a query string; e, em resposta 2XX, o corpo ([RN74](#rn74)). | Oficial [F12](../00-visao-geral/referencias.md#f12) e [F14](../00-visao-geral/referencias.md#f14) + Produto |
| <a id="rn04"></a>RN04 | O endpoint é identificado pelo **template da spec oficial** (`/open-banking/accounts/v2/accounts/{accountId}/transactions`), nunca pela URL real. A versão vem da URL. Família, grupo e classe de frequência vêm do [catálogo](#rn90). URL fora do catálogo é entregue com `endpoint` vazio e `desconhecido = true`: não deixa de existir para o PCM. | Oficial [F12](../00-visao-geral/referencias.md#f12) + Produto |
| <a id="rn05"></a>RN05 | A captura é **assíncrona** e nunca bloqueia a chamada observada ([PR04](../00-visao-geral/premissas.md#pr04)). O adaptador usa um buffer em memória com limite. Cheio, descarta o registro mais novo e conta em métrica. Com a API de captura fora do ar, o adaptador tenta de novo com backoff, dentro do mesmo limite. | Produto |
| <a id="rn05a"></a>RN05a | Toda requisição feita pela coleta ativa leva um `x-fapi-interaction-id` **novo**, UUID RFC 4122, inclusive cada página e cada repetição: o valor identifica um único par requisição-resposta e é a chave de pareamento do PCM. As páginas de uma mesma consulta são ligadas pelo `correlationId`, que é livre para quem reporta. | Oficial [F12](../00-visao-geral/referencias.md#f12) e [F14](../00-visao-geral/referencias.md#f14) |
| <a id="rn06"></a>RN06 | Os instantes seguem a definição do PCM. No papel `CLIENT`, `timestamp` é o momento imediatamente antes do primeiro byte enviado, e `processTimespan` vai até o **primeiro byte** da resposta. No papel `SERVER`, `timestamp` é o momento em que a chamada foi recebida, e `processTimespan` vai até o fim do envio da resposta. O adaptador mede também o fim da leitura da resposta, para uso interno. Todos em UTC, com milissegundos. | Oficial [F14](../00-visao-geral/referencias.md#f14) |
| <a id="rn06a"></a>RN06a | Chamada sem resposta é capturada mesmo assim. Timeout é registrado com **status 408** e `processTimespan` igual ao tempo esperado, como manda o PCM. Erro de rede sem status sai com o desfecho `rede` e sem status. | Oficial [F14](../00-visao-geral/referencias.md#f14) + Produto |
| <a id="rn07"></a>RN07 | O Coletor **não corrige nem julga** o que captura ([PR02](../00-visao-geral/premissas.md#pr02)). Um `x-fapi-interaction-id` diferente do enviado, um corpo fora do schema ou um status fora da spec são registrados como vieram. | Produto |
| <a id="rn08"></a>RN08 | Toda chamada Open Finance entra na captura, inclusive Token, DCR, Consentimentos e Recursos. O que cada consumidor usa é filtrado no contrato de saída, e não na captura. | Oficial [F14](../00-visao-geral/referencias.md#f14) + Produto |
| <a id="rn09"></a>RN09 | Todo registro traz a **marca do ambiente** da configuração da implantação (`dev`, `hml`, `prd` ou outro). Em produção a marca também é preenchida, para o consumidor nunca confundir a origem. | Produto |

## Coleta ativa
| ID | Regra | Origem |
|---|---|---|
| <a id="rn10"></a>RN10 | Além de capturar, o Coletor **chama** as transmissoras para coletar os dados dos consentimentos da instituição como receptora. Cada chamada feita pela coleta ativa também é capturada ([RN01](#rn01)), com a origem `coleta`. | Produto |
| <a id="rn11"></a>RN11 | Só é coletado o recurso de um consentimento `AUTHORISED`, com permissão para a família, cujo recurso esteja `AVAILABLE` na API de Recursos. Dados Cadastrais não aparecem em Recursos. | Oficial [F06](../00-visao-geral/referencias.md#f06), [F07](../00-visao-geral/referencias.md#f07) e [F09](../00-visao-geral/referencias.md#f09) |
| <a id="rn12"></a>RN12 | Os **fluxos** coletados nesta versão são os da tabela abaixo. Incluir outras famílias depende de [Q05](../07-gerenciamento/perguntas.md#q05). Um fluxo é configuração, não código: incluir um fluxo não exige deploy. | Produto |
| <a id="rn13"></a>RN13 | A janela de cada chamada sai da **data coberta** do fluxo: sem data coberta, `/transactions` dos **12 meses** anteriores; com a data coberta nos últimos **7 dias (D-6)**, `/transactions-current` da data coberta até hoje; mais antiga que isso, `/transactions` só do trecho que falta. Os limites são os do contrato oficial de cada família. | Oficial [F12](../00-visao-geral/referencias.md#f12) |
| <a id="rn14"></a>RN14 | O Coletor envia sempre o **par** `from*` e `to*`, porque enviar só um responde 422 `PARAMETRO_NAO_INFORMADO`. Faturas usam `fromDueDate` e `toDueDate`. Pagamentos de empréstimos não têm filtro de data nem paginação: a coleta é uma foto. | Oficial [F12](../00-visao-geral/referencias.md#f12) |
| <a id="rn15"></a>RN15 | O próprio dia coberto entra de novo na janela seguinte, porque ele pode não ter terminado. O Coletor não deduplica transações: ele entrega o que veio, e cada evento tem identificação própria ([RN61](#rn61)). Como o `transactionId` só é imutável depois de `TRANSACAO_EFETIVADA`, um identificador provisório pode sumir e dar lugar ao definitivo, e isso não é erro do Coletor. | Oficial [F08](../00-visao-geral/referencias.md#f08) + Produto |
| <a id="rn16"></a>RN16 | A data coberta só avança quando **todas** as páginas da coleta foram aceitas pela saída ([RN62](#rn62)). Coleta interrompida recomeça da mesma janela, desde a primeira página. | Produto |
| <a id="rn17"></a>RN17 | A **periodicidade** é por fluxo e configurável. O padrão está na tabela abaixo. O Coletor nunca agenda mais chamadas do que cabem na cota mensal do endpoint ([RN33](#rn33)). | Produto |
| <a id="rn18"></a>RN18 | A **lista de recursos a coletar** vem de quem gere os consentimentos da instituição ([Q06](../07-gerenciamento/perguntas.md#q06)). Consentimento revogado ou vencido sai da fila na próxima atualização, sem esperar o 401. | Produto |
| <a id="rn19"></a>RN19 | A coleta ativa usa as credenciais de produção da instituição, com mTLS e o token de acesso do consentimento, como qualquer receptora. O Coletor não guarda refresh token: pede o token de acesso a quem gere os consentimentos ([Q06](../07-gerenciamento/perguntas.md#q06)). | Oficial [F15](../00-visao-geral/referencias.md#f15) + Produto |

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
| <a id="rn34"></a>RN34 | O Coletor reserva a cota **antes** da primeira página, por transmissora × endpoint × objeto × cliente × mês. Na primeira tentativa usa até 80% da cota, e as repetições podem usar os 20% de reserva. Uma reserva que não terminou em 2XX é devolvida. | Produto |
| <a id="rn35"></a>RN35 | A cota é da **instituição receptora**, não do Coletor: os produtos da instituição que chamam o mesmo endpoint, para o mesmo objeto e cliente, gastam a mesma cota. O Coletor soma ao seu consumo as respostas 2XX capturadas de outros sistemas ([RN01](#rn01)). Quem tem prioridade quando a cota acaba é [Q11](../07-gerenciamento/perguntas.md#q11). | Oficial [F04](../00-visao-geral/referencias.md#f04) + Produto |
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
| <a id="rn45"></a>RN45 | Cada página é entregue à saída assim que chega, como `resposta.capturada`. A paginação inteira nunca fica em memória. | Produto |
| <a id="rn46"></a>RN46 | Ao fim de uma paginação **completa**, o Coletor emite `paginacao.concluida`, com o número de páginas, o `meta.totalRecords` declarado (quando o contrato do endpoint o declara), a quantidade de registros recebidos e os identificadores de cada página. As páginas e o resumo compartilham o mesmo `correlationId` ([RN05a](#rn05a)). Paginação encerrada antes do fim não emite o evento. | Oficial [F05](../00-visao-geral/referencias.md#f05) + Produto |

## Falhas, bloqueio e quarentena
| ID | Regra | Origem |
|---|---|---|
| <a id="rn50"></a>RN50 | **Falha transitória** (5xx, 529, timeout, rede ou paginação encerrada antes do fim) soma uma falha e reagenda com backoff de 5 min, 30 min, 2 h, 6 h e 24 h, com teto de 24 h e variação de ±20%. Toda nova tentativa passa pela cota. | Produto |
| <a id="rn51"></a>RN51 | Depois de 5 falhas seguidas, o fluxo vai para **quarentena** e só volta por reativação. Um sucesso zera a contagem. | Produto |
| <a id="rn52"></a>RN52 | **401** em chamada de dados indica consentimento sem validade, inclusive revogado. O fluxo fica **bloqueado** e não é repetido sozinho. | Oficial [F06](../00-visao-geral/referencias.md#f06) |
| <a id="rn53"></a>RN53 | **403** com `STATUS_RESOURCE_TEMPORARILY_UNAVAILABLE` ou `STATUS_RESOURCE_PENDING_AUTHORISATION` não bloqueia: o recurso existe e pode voltar. O fluxo é reagendado com o maior passo do backoff, sem contar falha. **403** com `STATUS_RESOURCE_UNAVAILABLE` bloqueia o fluxo. | Oficial [F07](../00-visao-geral/referencias.md#f07) + Produto |
| <a id="rn54"></a>RN54 | 422 de parâmetro (`PARAMETRO_INVALIDO`, `PARAMETRO_NAO_INFORMADO`) indica defeito do Coletor ou do catálogo: soma uma falha e gera alerta para o time. | Oficial [F12](../00-visao-geral/referencias.md#f12) + Produto |
| <a id="rn55"></a>RN55 | **Reativação** de um fluxo em quarentena ou bloqueado exige usuário e motivo, e fica na auditoria. Um fluxo bloqueado só volta se o consentimento estiver `AUTHORISED` na transmissora, conferido por `GET /consents/{consentId}`. | Oficial [F06](../00-visao-geral/referencias.md#f06) + Produto |

## Gravação e entrega
| ID | Regra | Origem |
|---|---|---|
| <a id="rn60"></a>RN60 | Todo registro capturado vira um ou mais **eventos** do [contrato de saída](contrato-de-saida.md): `chamada.capturada` sempre, `resposta.capturada` em 2XX de endpoint conhecido e `paginacao.concluida` no fim de uma paginação completa. | Produto |
| <a id="rn61"></a>RN61 | Todo evento tem um `eventId` **determinístico**, que se repete quando o mesmo fato é reenviado. É a chave de deduplicação dos consumidores. | Produto |
| <a id="rn62"></a>RN62 | Antes de enviar, o evento é gravado numa **caixa de saída durável** do Coletor. Ele só sai da caixa quando a [API de ingestão](../05-adr/ADR-001-entrega-por-api-de-ingestao.md) confirma o aceite. A garantia é **pelo menos uma vez**. | Produto |
| <a id="rn63"></a>RN63 | Falha transitória da ingestão é repetida com backoff e variação. Um evento recusado pela validação da ingestão não é repetido: vai para a área de descarte do Coletor, com o motivo, e gera alerta. | Produto |
| <a id="rn64"></a>RN64 | Com a ingestão acima da capacidade (429 ou 503 com `Retry-After`), o Coletor reduz o envio e, se a caixa de saída passar do limite, reduz também a coleta ativa. A captura de tráfego nunca é pausada: se a caixa encher, descarta e conta ([RN05](#rn05)). | Produto |
| <a id="rn64a"></a>RN64a | O PCM exige que 95% dos reportes de um dia cheguem até as 8h do dia seguinte (horário de Brasília) e 99% em até 7 dias, e recusa reporte com mais de 7 dias. O atraso de entrega do Coletor ([RNF03](requisitos.md#rnf03)) e o tempo máximo na caixa de saída são medidos contra esses prazos, e um evento com mais de 6 dias na caixa gera alerta crítico. | Oficial [F14](../00-visao-geral/referencias.md#f14) e [F18](../00-visao-geral/referencias.md#f18) |
| <a id="rn65"></a>RN65 | Não há ordem global entre eventos. As páginas de uma paginação saem na ordem em que chegaram, e `paginacao.concluida` sai depois da última página. | Produto |
| <a id="rn66"></a>RN66 | Todo descarte, em qualquer ponto, vira métrica e alerta, com a contagem por motivo. Não existe perda silenciosa. | Produto |

## Privacidade
| ID | Regra | Origem |
|---|---|---|
| <a id="rn70"></a>RN70 | O Coletor trata dado pessoal só para a finalidade de monitorar a conformidade do Open Finance, e retém pelo prazo definido em [Q09](../07-gerenciamento/perguntas.md#q09). Os registros dos mecanismos de acompanhamento e controle ficam à disposição do Banco Central por **5 anos**; isso vale para os registros guardados pelos consumidores, e não para a caixa de saída do Coletor. | Oficial [F16](../00-visao-geral/referencias.md#f16) + Produto |
| <a id="rn71"></a>RN71 | O documento do cliente (CPF ou CNPJ) vira um **pseudônimo**: HMAC-SHA256 do documento normalizado, com uma chave do cofre. É a mesma função nas duas pontas e na coleta ativa. O documento em claro nunca é gravado nem sai do Coletor. | Produto |
| <a id="rn72"></a>RN72 | A chave do pseudônimo tem versão, e todo evento traz a versão usada. A troca da chave não reescreve eventos já entregues. | Produto |
| <a id="rn73"></a>RN73 | Credenciais nunca são capturadas: `Authorization`, cookies, tokens, `client_secret` e asserções são retirados no adaptador, antes de sair do processo. | Produto |
| <a id="rn74"></a>RN74 | O corpo da resposta 2XX é capturado inteiro, sem truncar, nos dois papéis, porque o MQD valida o corpo completo. O uso do MQD como **transmissora** é obrigatório, e como receptora é opcional; o MQD oficial valida só respostas de `GET`. Se ele trafega mascarado ou não depende de [Q03](../07-gerenciamento/perguntas.md#q03). Acima de um tamanho máximo configurável, o corpo não é enviado, e o evento sai com o motivo `corpo_grande_demais`. | Oficial [F17](../00-visao-geral/referencias.md#f17) + Produto |
| <a id="rn75"></a>RN75 | `consentId` e `resourceId` são identificadores técnicos e saem no evento. Eles servem para investigar, e a retenção segue [RN70](#rn70). | Produto |

## Saúde e operação
| ID | Regra | Origem |
|---|---|---|
| <a id="rn80"></a>RN80 | Cada instância atualiza um sinal de vida a cada 30 s. Sem sinal há mais de 2 minutos, ou parada de forma normal, a instância conta como **parada**. | Produto |
| <a id="rn81"></a>RN81 | A saúde mostra, por transmissora: vencidos, o vencido mais antigo, coletas na última hora, 429, 423 e 529, taxa de erro, quarentena e bloqueados. Mostra também a caixa de saída: tamanho, idade do mais antigo e descartes por motivo. | Produto |
| <a id="rn82"></a>RN82 | O **semáforo** fica vermelho se nenhuma instância estiver ativa, se o atraso passar de 60 minutos ou se houver descarte; amarelo se o atraso passar de 15 minutos ou se a taxa de erro da última hora passar de 5%; verde nos demais casos. Os limites são configuráveis. O motivo nomeia o pior caso. | Produto |
| <a id="rn83"></a>RN83 | A cada minuto, uma só instância grava uma foto da fila e do ritmo, guardada por 30 dias, para os gráficos de 24 horas. | Produto |
| <a id="rn84"></a>RN84 | Toda alteração feita pela operação (reativação, mudança de periodicidade, ligar ou desligar um fluxo) grava usuário, data, motivo, antes e depois. | Produto |

## Catálogo de endpoints
| ID | Regra | Origem |
|---|---|---|
| <a id="rn90"></a>RN90 | O catálogo sai das specs oficiais do repositório `open-finance-specs`, **fixadas por commit**, o mesmo usado pelo Simulator. Nenhuma rota é escrita à mão. | Oficial [F12](../00-visao-geral/referencias.md#f12) |
| <a id="rn91"></a>RN91 | Classe de frequência, TPM, limite operacional, SLA e timeout de cada endpoint vêm da [tabela oficial](../00-visao-geral/referencias.md#f02). Um teste compara o catálogo com a tabela. | Oficial [F02](../00-visao-geral/referencias.md#f02) |
| <a id="rn93"></a>RN93 | O template de cada endpoint precisa estar na lista de **endpoints aceitos pelo PCM**, porque o campo `endpoint` do reporte é um valor dessa lista, e não o caminho real. Um teste compara o catálogo com a lista, que o PCM atualiza a cada quinze dias. | Oficial [F14](../00-visao-geral/referencias.md#f14) |
| <a id="rn92"></a>RN92 | Uma versão de endpoint pode ser desligada para a coleta ativa por configuração, com histórico. A captura de tráfego nunca é desligada por versão. | Produto |

## <a id="pendencias"></a>Pendências
| ID | Ponto | Pergunta |
|---|---|---|
| <a id="pa01"></a>PA01 | Escopo da captura: receptora, transmissora e coleta ativa | [Q01](../07-gerenciamento/perguntas.md#q01) |
| <a id="pa02"></a>PA02 | Fuso usado pelas transmissoras na virada do mês da cota | A conferir na fonte oficial ([F04](../00-visao-geral/referencias.md#f04)) |
| <a id="pa03"></a>PA03 | O corpo trafega mascarado? | [Q03](../07-gerenciamento/perguntas.md#q03) |
| <a id="pa04"></a>PA04 | Prioridade da cota entre o Coletor e os produtos | [Q11](../07-gerenciamento/perguntas.md#q11) |
| <a id="pa05"></a>PA05 | Origem dos consentimentos e dos tokens | [Q06](../07-gerenciamento/perguntas.md#q06) |

## <a id="adiados"></a>Adiados
- Coleta ativa de Dados Cadastrais, saldos, limites e contratos ([Q05](../07-gerenciamento/perguntas.md#q05)).
- Iniciação de pagamentos, Pix, portabilidade e Open Insurance.
