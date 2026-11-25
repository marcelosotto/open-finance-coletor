# ADR-006: Pseudônimo do cliente por HMAC com uma chave única da plataforma

**Status:** Proposto. A decisão é do usuário, de 22/11/2026, e a ADR aguarda a aprovação do staff de engenharia e de conformidade. O [ADR-009](ADR-009-componente-de-pseudonimo.md) propõe que o BFF do back-office também leia a chave, pelo componente de pseudônimo; essa revisão depende do time de segurança.
**Data:** 2026-11-22

> **Revisto pelo [ADR-010](ADR-010-gateway-de-medicao.md) (24/11/2026):** não há mais biblioteca nos sistemas. Só o componente de pseudônimo lê a chave, dentro do Coletor (e, se aprovado, no BFF). O documento chega já como pseudônimo pelo registro de consentimentos.

## Contexto
Na POC, o coletor calculava um SHA-256 com um sal fixo no arquivo de configuração, e o pipeline de telemetria aplicava um HMAC por cima. Por isso, o mesmo cliente tinha pseudônimos diferentes na coleta e no tráfego, e a busca por cliente falhava. Além disso, um SHA-256 com sal conhecido permite descobrir o CPF por força bruta.

O Validador MQD e o Validador PCM precisam ver o mesmo pseudônimo para o mesmo cliente.

## Decisão
- **Função:** o pseudônimo é o **HMAC-SHA256** do documento normalizado: CPF com 11 dígitos, ou CNPJ com 14 caracteres, inclusive o alfanumérico. A conta usa a mesma chave, com a normalização da [RN76](../01-requisitos/regras-de-negocio.md#rn76).
- **Chave:**
  - uma **chave única da plataforma**, com valor aleatório gerado pelo time de segurança;
  - guardada no cofre de segredos da instituição;
  - com versão e rotação. Todo evento traz `hmacKeyVersion`, ao lado do `documentHash` ([RN72](../01-requisitos/regras-de-negocio.md#rn72)).
- **Quem calcula:** só a biblioteca de captura lê a chave (revisão proposta no [ADR-009](ADR-009-componente-de-pseudonimo.md): só o componente de pseudônimo lê a chave, na biblioteca e no BFF). Ela calcula o pseudônimo uma única vez, na captura e na coleta ativa ([RN71](../01-requisitos/regras-de-negocio.md#rn71)). Os Validadores recebem o pseudônimo pronto e nunca leem a chave.
- **Dono da chave:** o Coletor.
- **Ambiente local:** uma chave falsa e fixa, que nunca é usada fora dele.

## Alternativas consideradas
- **SHA-256 com sal:** vulnerável à força bruta, porque o espaço de CPFs é pequeno.
- **Uma chave por módulo:** o mesmo cliente teria pseudônimos diferentes em cada Validador.
- **Tokenização reversível:** exigiria um cofre de tokens e daria um poder de reidentificação de que ninguém precisa.

## Consequências
- O documento em claro não sai do processo onde a chamada acontece. Ele vira pseudônimo no segundo plano da biblioteca.
- Todo sistema com a biblioteca precisa de acesso de leitura à chave no cofre. Esse acesso é o ponto mais sensível da plataforma e precisa de auditoria.
- Trocar a chave quebra a ligação com os pseudônimos antigos. Se um Validador precisar dessa ligação, recebe uma tabela de transição com controle de acesso.
