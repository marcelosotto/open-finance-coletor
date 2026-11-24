# ADR-009: Componente de pseudônimo em pacote próprio, usado também pelo BFF

**Status:** Proposto. O Coletor aceitou o pedido C-02 do back-office em 23/11/2026. A leitura da chave pelo BFF depende do **time de segurança** ([Q16](../07-gerenciamento/perguntas.md#q16)). Se aprovada, esta ADR revisa o ADR-006 no ponto "quem calcula".
**Data:** 2026-11-23

> **Revisto pelo [ADR-010](ADR-010-gateway-de-medicao.md) (24/11/2026):** o componente roda no Coletor (gateway e coleta ativa), e não em uma biblioteca dentro dos sistemas. O resto desta ADR não muda.

## Contexto
Pelo [ADR-006](ADR-006-pseudonimo-hmac.md), o pseudônimo é o HMAC-SHA256 do documento, com a chave única da plataforma, e só a biblioteca de captura lê a chave.

O perfil `atendimento` do back-office busca o cliente por CPF, CNPJ ou conta. O BFF precisa chegar ao mesmo `documentHash` e ao mesmo `accountHash` que a biblioteca calculou, sem guardar o valor em claro. O back-office comparou três caminhos: usar o componente do Coletor, chamar um serviço de pseudônimo, ou ter uma cópia própria da função. Ele escolheu o primeiro.

## Decisão
- O Coletor publica o **componente de pseudônimo** como um pacote NuGet separado, `OpenFinance.Coletor.Pseudonimo`. O pacote contém:
  - a normalização do documento ([RN71](../01-requisitos/regras-de-negocio.md#rn71)) e da conta ([RN76](../01-requisitos/regras-de-negocio.md#rn76));
  - o HMAC-SHA256;
  - a leitura da chave versionada no cofre;
  - a lista das **versões válidas** da chave, com o estado de cada uma: `ativa` (usada nos eventos novos) ou `so-busca` (aceita só na busca, até o fim da retenção) ([RN77](../01-requisitos/regras-de-negocio.md#rn77)).
- A biblioteca de captura passa a depender desse pacote, e o código da função existe num lugar só.
- **Só o componente lê a chave.** Ele roda na biblioteca e, se o time de segurança aprovar, no BFF. O cofre libera a leitura para a identidade do BFF, com auditoria.
- O BFF calcula o HMAC com todas as versões válidas e manda os valores no corpo de um `POST` de consulta. O documento e a conta em claro são descartados logo depois do cálculo e nunca vão para log, trace, banco ou URL ([RN88](../01-requisitos/regras-de-negocio.md#rn88)).
- Um teste de contrato no CI do pacote confere vetores fixos (CPF, CNPJ alfanumérico e conta), com a chave falsa do ambiente local. A biblioteca e o BFF rodam o mesmo teste.
- O Coletor continua dono da função, da chave e da rotação ([UC13](../01-requisitos/casos-de-uso/README.md#uc13)).

## Alternativas consideradas
- **Serviço de pseudônimo no Coletor, chamado pelo BFF:** só um serviço leria a chave, mas o documento em claro passaria pela rede e pelo log de acesso de mais um serviço.
- **Cópia da função no BFF:** duas implementações podem divergir na normalização, e a busca falharia sem aviso.
- **Recusar o pedido:** a busca por documento e por conta deixaria de existir no back-office.

## Consequências
- A leitura da chave fica mais ampla: além dos sistemas com a biblioteca, também o BFF ([R15](../07-gerenciamento/riscos.md)). O time de segurança decide se aceita.
- A rotação precisa manter a versão anterior em `so-busca` enquanto houver dado com ela dentro da retenção. Uma versão retirada antes disso deixa de achar registros antigos.
- O pacote é versionado em SemVer. Uma mudança na normalização é MAJOR, porque muda todos os pseudônimos.
- Enquanto o time de segurança não decide, o ambiente local usa a chave falsa e fixa, e o BFF pode ser testado de ponta a ponta.
