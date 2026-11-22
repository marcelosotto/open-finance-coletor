# Estratégia de Testes

- **Meta:** 100% no domínio e 80% no total ([RNF10](../01-requisitos/requisitos.md#rnf10)). O CI quebra abaixo disso.
- **Testes primeiro:** o teste nasce falhando antes do código.
- **Fonte de dados:** nos testes de integração e de ponta a ponta, as transmissoras são as instituições do Simulator ([PR08](../00-visao-geral/premissas.md#pr08)). Cenários de falha usam as regras de cenário e os bancos de perfil dele.

| Camada | Ferramenta | O que prova |
|---|---|---|
| Domínio | xUnit, com relógio injetado | Janela, periodicidade, política de desfecho, backoff, quarentena, montagem de eventos e `eventId` |
| Limites | xUnit e Testcontainers (Redis) | Token bucket por transmissora × endpoint, minuto cheio, reserva e devolução de cota, virada do mês, concorrência entre instâncias |
| Estado | Testcontainers (MongoDB) | Claim sem duplicação, lease que vence e volta, renovação, commit que só avança com a saída aceita, auditoria |
| Caixa de saída | Testcontainers (MongoDB) e ingestão falsa | Pelo menos uma vez, reenvio idempotente, aceite parcial, backpressure, limite da caixa e descarte contado |
| Captura | Testes do adaptador com servidor falso | Nenhum bloqueio da chamada, retirada de credenciais, buffer cheio que descarta e conta, p99 do custo do adaptador ([RNF01](../01-requisitos/requisitos.md#rnf01)) |
| Contrato | Validação de cada evento contra o JSON Schema do [contrato de saída](../01-requisitos/contrato-de-saida.md) | Nenhum evento sai fora do contrato; mudança MAJOR sem a versão nova quebra o build |
| Contrato com consumidores | Testes de contrato dirigidos pelo consumidor, com exemplos do MQD e do PCM | O que o consumidor espera continua sendo produzido |
| Catálogo | Teste que compara o catálogo com a [tabela oficial](../00-visao-geral/referencias.md#f02) | Classe, TPM, cota, SLA e timeout iguais aos oficiais |
| Aceitação | Reqnroll com os `.feature` de [gherkin](../01-requisitos/gherkin/) | As regras em linguagem de negócio |
| Ponta a ponta | Docker Compose com o Simulator, o Coletor e uma ingestão falsa | Coleta completa de um consentimento, com 429, 423, 529, timeout e 401 provocados por regras de cenário do Simulator |
| Privacidade | Teste que percorre todas as saídas (eventos, logs, métricas, traces) | Nenhum CPF, CNPJ ou credencial em claro ([RNF08](../01-requisitos/requisitos.md#rnf08)) |
| Carga | k6 contra a API de captura e o Coletor contra o Simulator | Volume de captura ([RNF02](../01-requisitos/requisitos.md#rnf02)), atraso de entrega ([RNF03](../01-requisitos/requisitos.md#rnf03)) e memória limitada em paginação longa ([RNF07](../01-requisitos/requisitos.md#rnf07)) |
| Caos | Derrubar instância, MongoDB, Redis e ingestão durante a carga | Nenhuma perda depois do aceite da caixa ([RNF04](../01-requisitos/requisitos.md#rnf04)); perda antes dela é sempre contada |

## Regras específicas
- **Tempo:** relógio injetado. Nenhum teste espera um minuto, uma hora ou um mês de verdade.
- **Infraestrutura:** no CI, teste de integração sem a infraestrutura **falha** em vez de ser pulado. A POC pulava esses testes em silêncio.
- **Sorteio:** backoff com variação usa semente fixa em teste.
- **Simulator fixado:** a versão do Simulator usada no CI fica fixada, como as specs.
- **Herança da POC:** os cerca de 91 casos da POC (claim, cota, paginação, lote, backoff, saúde e reativação) entram como lista de cenários a cobrir, reescritos contra as regras deste projeto ([confronto](../01-requisitos/confronto-com-a-poc.md#testes-e-carga)).
