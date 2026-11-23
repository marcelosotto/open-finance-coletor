# ADR-008: Catálogo de endpoints a partir das specs oficiais fixadas por commit

**Status:** Proposto
**Data:** 2026-11-22

## Contexto
O Coletor precisa reconhecer o template, a versão, a família e a classe de cada chamada ([RN04](../01-requisitos/regras-de-negocio.md#rn04)). Na POC, o cadastro era editado à mão numa tela, e a classe de 25 dos 69 endpoints de dados estava diferente da oficial, como mostrou o confronto do Simulator.

## Decisão (proposta)
- O catálogo sai do repositório `open-finance-specs`, **fixado por commit**, de preferência o mesmo commit do Simulator.
- Classe, TPM, limite operacional, SLA e timeout vêm da [tabela oficial](../00-visao-geral/referencias.md#f02), num arquivo versionado. Um teste compara os dois ([RN91](../01-requisitos/regras-de-negocio.md#rn91)).
- O commit é trocado por PR, com o CI mostrando as operações novas, alteradas e removidas.

## Consequências
O catálogo é embutido na biblioteca de captura, que identifica o endpoint no próprio processo ([ADR-003](ADR-003-captura-por-biblioteca.md)). Trocar o commit das specs gera uma versão nova da biblioteca, e cada sistema a adota no seu ritmo.

Não há tela para editar a classe de um endpoint: a correção entra pelo arquivo versionado. Ligar ou desligar uma versão para a coleta ativa continua sendo configuração ([RN92](../01-requisitos/regras-de-negocio.md#rn92)).
