# ADR-003: Captura de tráfego por adaptadores e uma API de captura

**Status:** Proposto
**Data:** 2026-11-22

## Contexto
O Coletor precisa ver toda chamada Open Finance da instituição, nas duas pontas ([RN01](../01-requisitos/regras-de-negocio.md#rn01)). Na POC, a captura era um `DelegatingHandler` dentro do processo que chamava, e só via as chamadas de saída. Em produção, as chamadas saem de vários sistemas e entram por um gateway ([Q02](../07-gerenciamento/perguntas.md#q02)).

## Decisão (proposta)
- A captura acontece em **adaptadores**, perto da chamada:
  - uma **biblioteca** .NET, com um handler de saída e um middleware de entrada, para os sistemas que chamam ou respondem;
  - um **exportador do gateway** para o tráfego que entra como transmissora.
- Todos os adaptadores falam com **uma única API de captura** do Coletor, com o mesmo formato de registro, em lote e de forma assíncrona.
- O adaptador faz só o mínimo no processo observado: medir, retirar credenciais ([RN73](../01-requisitos/regras-de-negocio.md#rn73)) e enfileirar. Identificar o endpoint, pseudonimizar e montar os eventos fica no Coletor.

## Alternativas consideradas
- **O Coletor como proxy no caminho:** vê tudo, mas vira ponto único de falha e soma latência, o que contraria [PR04](../00-visao-geral/premissas.md#pr04).
- **Ler logs do gateway em arquivo:** não exige código nos sistemas, mas os logs costumam não ter o corpo nem os cabeçalhos de correlação, e o atraso é grande.
- **Só biblioteca:** não cobre sistemas que não sejam .NET nem o gateway.

## Consequências
Cada sistema que chama APIs Open Finance precisa instalar o adaptador, e o gateway precisa de um exportador. A API de captura vira o ponto de controle de formato e de versão. O adaptador tem metas próprias de latência e de memória ([RNF01](../01-requisitos/requisitos.md#rnf01)).
