# ADR-004: O Coletor não guarda transações; o corpo sai no evento

**Status:** Proposto
**Data:** 2026-11-22

## Contexto
A POC gravava cada registro de `data[]` numa tabela do ClickHouse (`ReplacingMergeTree`, sem partição e sem TTL), mas nenhum consumidor lia essa tabela. Ela guardava dado pessoal sem máscara e sem expurgo e exigia deduplicação na leitura. O MQD valida a resposta inteira, não os registros soltos.

## Decisão (proposta)
- O Coletor **não mantém uma base de transações**. O corpo de cada página sai no evento `resposta.capturada` ([contrato de saída](../01-requisitos/contrato-de-saida.md)).
- O estado interno guarda só o necessário para coletar: data coberta, próximo vencimento, falhas, lease e cota.
- A data coberta avança quando todos os eventos da coleta foram aceitos pela caixa de saída ([RN16](../01-requisitos/regras-de-negocio.md#rn16)).

## Alternativas consideradas
- **Manter a tabela da POC:** custo e risco de LGPD, para um consumidor que não existe.
- **Guardar o corpo em objeto (blob) e enviar só a referência:** útil se a ingestão não aceitar corpos grandes. Fica como opção para [Q03](../07-gerenciamento/perguntas.md#q03).

## Consequências
Se surgir um consumidor da base de transações ([Q12](../07-gerenciamento/perguntas.md#q12)), ele lê os eventos na ingestão, e não no Coletor. A deduplicação de transações é tarefa de quem consome.
