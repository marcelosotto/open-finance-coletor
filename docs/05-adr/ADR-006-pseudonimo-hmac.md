# ADR-006: Pseudônimo do cliente por HMAC com chave versionada

**Status:** Proposto
**Data:** 2026-11-22

## Contexto
Na POC, o coletor calculava um SHA-256 com um sal fixo no arquivo de configuração, e o pipeline de telemetria aplicava um HMAC por cima. Por isso o mesmo cliente tinha pseudônimos diferentes na coleta e no tráfego, e a busca por cliente falhava. Além disso, SHA-256 com sal conhecido permite descobrir o CPF por força bruta.

## Decisão (proposta)
- Pseudônimo = **HMAC-SHA256** do documento normalizado (CPF com 11 dígitos, CNPJ com 14 caracteres, inclusive o alfanumérico), com uma chave guardada no cofre.
- **Uma só função**, aplicada uma só vez, no Coletor, para a captura e para a coleta ativa ([RN71](../01-requisitos/regras-de-negocio.md#rn71)).
- A chave tem versão, e todo evento traz `pseudonymKeyVersion` ([RN72](../01-requisitos/regras-de-negocio.md#rn72)).

## Alternativas consideradas
- **SHA-256 com sal:** vulnerável à força bruta, porque o espaço de CPFs é pequeno.
- **Tokenização reversível:** exigiria um cofre de tokens e daria ao Coletor um poder de reidentificação de que ele não precisa.

## Consequências
Trocar a chave quebra a ligação com os pseudônimos antigos. Se um consumidor precisar dessa ligação, recebe uma tabela de transição com controle de acesso. O adaptador envia o documento em claro para a API de captura por canal autenticado e cifrado, e só o Coletor o vê.
