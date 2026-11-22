# ADR-007: TPM por transmissora × endpoint e cota reservada antes da chamada

**Status:** Proposto
**Data:** 2026-11-22

## Contexto
O limite de tráfego oficial é por endpoint e por origem ([RN30](../01-requisitos/regras-de-negocio.md#rn30)). A POC controlava o ritmo por transmissora × **classe**, o que junta endpoints diferentes no mesmo balde. A cota mensal é por endpoint, objeto, cliente e receptora, e a receptora é a instituição inteira, não só o Coletor ([RN35](../01-requisitos/regras-de-negocio.md#rn35)).

## Decisão (proposta)
- **Token bucket** no Redis por **transmissora × endpoint**: TPM da tabela oficial × uma fração configurável (padrão 0,9), com rajada de 1 s. Uma ficha antes de cada requisição.
- **Cota** reservada antes da primeira página, por transmissora × endpoint × objeto × cliente × mês. A primeira tentativa usa até 80%, e as repetições podem usar os 20% de reserva ([RN34](../01-requisitos/regras-de-negocio.md#rn34)). Reserva que não termina em 2XX é devolvida.
- O consumo capturado de outros sistemas da instituição entra no mesmo contador ([RN35](../01-requisitos/regras-de-negocio.md#rn35)).

## Por que não é desvio da regra oficial
A regra oficial é um teto, e usar menos que o teto não a contraria. A fração e a reserva são decisões de produto ([PR03](../00-visao-geral/premissas.md#pr03)).

## Consequências
Há mais chaves no Redis do que na POC, uma por endpoint. A prioridade entre o Coletor e os produtos quando a cota acaba segue aberta ([Q11](../07-gerenciamento/perguntas.md#q11)).
