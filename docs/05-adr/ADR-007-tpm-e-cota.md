# ADR-007: TPM por transmissora × endpoint e cota com prioridade dos produtos

**Status:** Proposto. A prioridade dos produtos é decisão do usuário ([Q11](../07-gerenciamento/perguntas.md#q11)). O meio de contar o consumo dos produtos é proposta deste documento.
**Data:** 2026-11-22

> **Revisto pelo [ADR-010](ADR-010-gateway-de-medicao.md) (24/11/2026):** as chamadas dos produtos passam pelo gateway de medição, e o Coletor conta as respostas 2XX ele mesmo. Não há envio de contagem por uma biblioteca nem endpoint para recebê-la.

## Contexto
O limite de tráfego oficial vale por endpoint e por origem ([RN30](../01-requisitos/regras-de-negocio.md#rn30)). A POC controlava o ritmo por transmissora × **classe**, o que juntava endpoints diferentes no mesmo balde.

A cota mensal vale por endpoint, objeto, cliente e receptora. A receptora é a instituição inteira, não só o Coletor ([RN35](../01-requisitos/regras-de-negocio.md#rn35)). O usuário decidiu que os produtos vêm primeiro.

## Decisão
- **TPM:** um contador no Redis por **transmissora × endpoint × minuto cheio**, como define a [RN32](../01-requisitos/regras-de-negocio.md#rn32). O teto é o TPM da tabela oficial × uma fração configurável (padrão 0,9). A coleta pede uma ficha antes de cada requisição e, sem ficha, espera o minuto seguinte. *Ajustado na spec 005:* o token bucket com rajada de 1 s da primeira versão desta ADR foi trocado pelo contador por minuto, que segue a RN32 ao pé da letra e não precisa de script.
- **Cota:** reservada antes da primeira página, por transmissora × endpoint × objeto × cliente × mês ([RN34](../01-requisitos/regras-de-negocio.md#rn34)). Valem dois tetos, ambos configuráveis:
  - a coleta ativa usa no máximo **20%** da cota mensal, contando as repetições;
  - a coleta para quando o consumo total da instituição, dela e dos produtos, chega a **70%** da cota.
- Uma reserva que não termina em 2XX é devolvida.
- **Consumo dos produtos (entra na spec 005):** o gateway de medição conta, em segundo plano, as respostas 2XX dos produtos em endpoints com limite operacional, por transmissora × endpoint × objeto × pseudônimo, e soma ao consumo da coleta no Redis. Uma contagem perdida não para nada.

## Por que não é desvio da regra oficial
A regra oficial é um teto, e usar menos que ele não a contraria. A fração do TPM e os dois tetos da cota são decisões de produto ([PR03](../00-visao-geral/premissas.md#pr03)).

## Alternativas consideradas
- **Cota dividida por configuração, sem contar os produtos:** é mais simples, mas o teto de 70% exige saber o consumo total.
- **Ler o consumo no Validador PCM:** ele não tem o objeto da cota e acoplaria o Coletor a outro módulo.
- **Sem prioridade:** a coleta poderia levar o produto a receber 423 diante do cliente ([R03](../07-gerenciamento/riscos.md)).

## Consequências
- Há mais chaves no Redis que na POC, uma por endpoint.
- A contagem dos produtos é um terceiro destino da biblioteca, pequeno e agregado. Se ela se perder, o Coletor subestima o consumo dos produtos, e o teto de 20% limita o efeito.
