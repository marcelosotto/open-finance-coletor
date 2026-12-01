# ADR-004: Base de transações só para análise da engenharia

**Status:** Proposto. O uso da base foi decidido pelo usuário. A forma, o acesso e a retenção dependem do jurídico ([Q12](../07-gerenciamento/perguntas.md#q12)).
**Data:** 2026-11-22

## Contexto
A POC gravava cada registro de `data[]` numa tabela do ClickHouse (`ReplacingMergeTree`, sem partição e sem TTL), mas nenhum consumidor lia essa tabela. Ela guardava dado pessoal sem máscara e sem expurgo.

O Validador MQD valida a resposta inteira e recebe o corpo no evento. Ele não precisa de uma base de transações.

O usuário decidiu que existe uma base de transações. O time de engenharia de Open Finance a usa para análise, e ela não é distribuída a produtos.

## Decisão (proposta)
- A **coleta ativa** grava as transações, faturas e pagamentos de cada página numa **base de transações** do Coletor, além de enviar o corpo ao Validador MQD.
- Só a coleta ativa alimenta a base. O tráfego capturado nos sistemas da instituição não entra nela, porque a biblioteca não grava nada fora do envio.
- Cada registro guarda:
  - o pseudônimo do cliente, em HMAC ([RN71](../01-requisitos/regras-de-negocio.md#rn71));
  - a transmissora, a família, o recurso, o `correlationId` e o `fapiInteractionId` da página;
  - o registro como veio.
- O documento em claro nunca é gravado.
- O acesso é restrito ao time de engenharia de Open Finance. A base não faz parte do [contrato de envio](../01-requisitos/contrato-de-envio.md), e nenhum outro módulo nem produto a lê.
- A gravação na base não segura a coleta. Uma falha nela é contada e alertada, e a data coberta avança pelo aceite dos ingestores ([RN16](../01-requisitos/regras-de-negocio.md#rn16)).
- **Armazenamento:** ClickHouse gerenciado no modelo BYOC, dentro da conta de nuvem da instituição, particionado por mês e com TTL igual à retenção ([Q07](../07-gerenciamento/perguntas.md#q07), [ADR-002](ADR-002-stack-e-execucao-local.md)). Localmente, um contêiner ClickHouse. O jurídico ainda precisa revisar o acesso de operação do fornecedor do ClickHouse ([Q12](../07-gerenciamento/perguntas.md#q12)).
- **Retenção:** pendente do jurídico ([Q09](../07-gerenciamento/perguntas.md#q09)).

## Alternativas consideradas
- **Sem base de transações:** era a proposta anterior. Não atende à análise que a engenharia quer.
- **Montar a base a partir do log do Validador MQD:** acopla o Coletor ao log de outro módulo, e esse log guarda o corpo bruto só por 7 dias.
- **Manter a tabela da POC:** sem partição, sem TTL e sem controle de acesso.

## Consequências
- O Coletor passa a ter um armazenamento analítico, com custo e controle de acesso próprios.
- A deduplicação de transações fica na leitura. Um `transactionId` só é estável depois de `TRANSACAO_EFETIVADA` ([RN15](../01-requisitos/regras-de-negocio.md#rn15)).
- A base entra na varredura de privacidade ([RNF08](../01-requisitos/requisitos.md#rnf08)).

## Revisão de 01/12/2026: gravação em lote
- **Contexto:** o Coletor fazia um INSERT por página. Cada INSERT cria um part no ClickHouse. Com centenas de páginas por segundo, que é o volume previsto para produção, as fusões não acompanham, e o ClickHouse passa a recusar gravações ("too many parts").
- **Decisão:** o INSERT vai como **insert assíncrono do ClickHouse**, esperando o lote ser gravado (`async_insert=1` e `wait_for_async_insert=1`).
  - O ClickHouse junta as páginas que chegam de todas as instâncias e grava um part por lote. O lote fecha pelo tempo, que se ajusta sozinho até 200 ms, ou pelo tamanho, de 10 MB. Esses são os valores padrão do ClickHouse.
  - Com a espera, a resposta só volta depois da gravação. Uma falha do lote ainda é contada como falha da página, e a coleta segue.
- **Alternativas consideradas:**
  - **Fila em memória no Coletor**, com gravação a cada N linhas ou X segundos: exige mais código, perde o que está na fila se a instância cair e só reduz as requisições HTTP, que não são o gargalo.
  - **Pelo Redpanda**, com o Kafka engine e uma view materializada: é durável e separa as pontas, mas traz tópico e infraestrutura novos para uma base que fica desligada em produção até o jurídico decidir ([Q12](../07-gerenciamento/perguntas.md#q12)). Vale rever se a base virar dado de produção.
  - **Tabela Buffer:** é a forma antiga de fazer o mesmo, e o ClickHouse recomenda o insert assíncrono no lugar dela.
- **Consequência:** cada página espera até cerca de 200 ms pelo lote, o que é pouco perto da resposta da transmissora. Continua uma requisição HTTP por página.
