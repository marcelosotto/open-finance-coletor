# ADR-012: As execuções da coleta e a chamada que falhou no ClickHouse

**Status:** Aceito. A premissa é do usuário (03/12/2026). A retenção acompanha a da base de transações, pendente do jurídico ([Q09](../07-gerenciamento/perguntas.md#q09), [Q12](../07-gerenciamento/perguntas.md#q12)).
**Data:** 2026-12-03

## Contexto
O zoom dos erros da saúde ([RN95](../01-requisitos/regras-de-negocio.md#rn95), spec 011) precisa de três coisas que o Coletor não guardava:
- as coletas por transmissora, família, fluxo, endpoint, desfecho e código, numa janela de até 48 horas;
- a mesma contagem hora a hora, para marcar o começo do problema;
- a chamada que encerrou a última coleta sem sucesso de um fluxo: a URL, o status, os identificadores e o corpo do erro ([RN96](../01-requisitos/regras-de-negocio.md#rn96)).

A primeira versão da spec 011 guardava a chamada num subdocumento do fluxo, no MongoDB, e as contagens em hashes por hora no Redis. O usuário fixou uma premissa: **o que é volume vai para o ClickHouse**, e o MongoDB fica só com o estado transacional (fluxos, consentimentos e configuração). Nenhuma coleção do MongoDB pode crescer com o número de chamadas, e a série de erros por código e por hora também é volume.

Antes de criar a tabela, foi conferido o que a captura já manda aos Validadores ([RN01](../01-requisitos/regras-de-negocio.md#rn01), [RN10](../01-requisitos/regras-de-negocio.md#rn10), [contrato de envio](../01-requisitos/contrato-de-envio.md)):
- `chamada.capturada` vai ao Validador PCM com o `statusCode`, o `fapiInteractionId`, o `correlationId`, o `endpoint` (template) e o `errors[0].code` em `additionalInfo.errorCodes`. Ela **nunca** leva o corpo, a query string nem a URL com a consulta ([RN73](../01-requisitos/regras-de-negocio.md#rn73)), e não leva o fluxo da coleta;
- `resposta.capturada` vai ao Validador MQD só para `GET` 2XX com corpo ([RN74](../01-requisitos/regras-de-negocio.md#rn74)). O corpo de um erro não vai a nenhum Validador;
- depois do aceite, o Coletor não guarda o evento ([RN62](../01-requisitos/regras-de-negocio.md#rn62)).

Ou seja, o corpo do erro não é guardado em lugar nenhum, e os metadados que estão no Validador PCM ficam em outro módulo, sem a ligação com o fluxo.

## Decisão
- **Tabela irmã** `execucoes` no mesmo banco da base de transações ([ADR-004](ADR-004-base-de-transacoes-para-engenharia.md)): uma linha por coleta terminada, inclusive o sucesso, com a transmissora, a família, o fluxo, o endpoint, o desfecho, o código, se conta falha, o `fluxoId`, o consentimento, o recurso e o `correlationId`.
- **A chamada que falhou** vai na mesma linha, só nas coletas sem sucesso e quando houve chamada: o método, o caminho e a consulta como foram ao proxy, o status ou o timeout, o `x-fapi-interaction-id` enviado e o recebido, as repetições da [RN44](../01-requisitos/regras-de-negocio.md#rn44), a duração, os `errors[].code` e o corpo **só quando é o envelope de erro oficial**, até 4 KB. Corpo de dados, mesmo de um 2XX, nunca é gravado.
- **Sem gravar duas vezes:** a tabela guarda o corpo do erro, que não existe em outro lugar, e o mínimo de metadados para ligar a chamada ao fluxo. O status e o `fapiInteractionId` também estão na medição do Validador PCM. Eles se repetem aqui porque a tela do zoom não pode depender de outro módulo para mostrar uma chamada, e o custo é de poucos bytes por linha. A medição oficial continua sendo a do Validador PCM.
- **Mesma chave da base:** a tabela é criada e gravada só com `Coletor:BaseDeTransacoes:Ligada`. Desligada, como em produção até a [Q12](../07-gerenciamento/perguntas.md#q12), as rotas do zoom dos erros e da última falha respondem 503, e a tela diz que o dado não está disponível neste ambiente.
- **Retenção:** TTL próprio, `RetencaoDasExecucoesEmDias` (padrão 30 dias), partição por dia e ordem por `(transmissora, familia, fluxo, em)`, com um índice de bloom filter no `fluxoId` para a última falha.
- **Gravação:** insert assíncrono, como as páginas. Uma falha é contada (`coletor.coleta.base_de_transacoes` com `resultado=execucao_falha`) e não segura a coleta.
- **O que fica no MongoDB:** só o estado do fluxo, que já existia (`ultimoDesfecho`, `ultimoCodigoDeErro`, `falhasSeguidas`, `ultimoCorrelationId`), mais `ultimaFalhaEm`, a hora da última falha, para a lista ordenar pela falha mais recente. O fluxo não guarda a chamada.
- **O que fica no Redis:** nada novo. As contagens por minuto da saúde continuam como estavam ([RN83](../01-requisitos/regras-de-negocio.md#rn83)).

## Alternativas consideradas
- **A chamada no documento do fluxo (MongoDB):** um subdocumento por fluxo, sobrescrito a cada falha. Não cresce com as chamadas, mas mistura volume com estado e vai contra a premissa do usuário.
- **Contagens por hora no Redis:** pequenas e com TTL, mas são série de volume, e a evolução e a última falha passariam a vir de dois lugares.
- **Ler a medição do Validador PCM:** não tem o corpo nem o fluxo, e acopla a tela a outro módulo.

## Consequências
- O zoom dos erros só existe onde a base de transações está ligada. Em produção, até o jurídico responder, a tela mostra que o dado não está disponível.
- A primeira hora depois da subida não tem histórico: a evolução e a última falha começam a encher com as coletas novas.
- O "com falha" do zoom vem da tabela de execuções, e o "com erro" da saúde, das contagens por minuto no Redis. Os dois contam as mesmas coletas e só divergem quando uma gravação na base falha, o que é contado.
- A tabela é de acesso restrito ao time de engenharia de Open Finance, como a base de transações.
