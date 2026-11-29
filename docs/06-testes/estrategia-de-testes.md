# Estratégia de Testes

- **Meta:** 100% no domínio e 80% no total ([RNF10](../01-requisitos/requisitos.md#rnf10)). Os portões quebram abaixo disso.
- **Portões antes do merge:** rodam na máquina, com `bash tools/cobertura-no-docker.sh`: formatação, build com análise estática, specs, catálogo, testes com cobertura e as três imagens, num contêiner Linux igual ao do CI. O CI do GitHub roda o mesmo pipeline só no que chega na `main` e pelo botão manual da aba Actions, para gastar menos minutos.
- **Testes primeiro:** o teste nasce falhando antes do código.
- **Fonte de dados:** nos testes de integração e de ponta a ponta, as transmissoras são as instituições do Simulator ([PR08](../00-visao-geral/premissas.md#pr08)). Cenários de falha usam as regras de cenário e os bancos de perfil dele. A medição fica na biblioteca, nunca no Simulator.
- **Execução local:** todo teste roda na máquina do desenvolvedor, com `docker compose` e Testcontainers ([RNF11](../01-requisitos/requisitos.md#rnf11)).

| Camada | Ferramenta | O que prova |
|---|---|---|
| Domínio | xUnit, com relógio injetado | Janela, periodicidade, política de desfecho, backoff, quarentena, montagem de eventos e `eventId` |
| Limites | xUnit e Testcontainers (Redis) | Token bucket por transmissora × endpoint, minuto cheio, reserva e devolução de cota, virada do mês, concorrência entre instâncias |
| Estado | Testcontainers (MongoDB) | Claim sem duplicação, lease que vence e volta, renovação, commit que só avança com o aceite dos dois ingestores, auditoria |
| Envio | Ingestores falsos (MQD e PCM) e Testcontainers (MongoDB) para o buffer durável | Pelo menos uma vez, reenvio idempotente, aceite parcial, backpressure, destinos independentes, limite do buffer e descarte contado |
| Captura | Testes do handler e do middleware da biblioteca com servidor falso | Nenhum bloqueio da chamada, retirada de credenciais, fila cheia que descarta e conta, filtro do MQD, p99 do custo da biblioteca ([RNF01](../01-requisitos/requisitos.md#rnf01)) |
| Base de transações | Testcontainers (ClickHouse) | Registros com pseudônimo, partição por mês, TTL e falha que não segura a coleta |
| Contrato | Validação de cada evento contra o JSON Schema do [contrato de envio](../01-requisitos/contrato-de-envio.md) | Nenhum evento sai fora do contrato; mudança MAJOR sem a versão nova quebra o build |
| Contrato com os Validadores | Testes de contrato dirigidos pelo Validador, com exemplos do Validador MQD e do Validador PCM | O que cada ingestor espera continua sendo produzido |
| Pseudônimo | Vetores fixos no CI do pacote `OpenFinance.Coletor.Pseudonimo`, com a chave falsa do ambiente local. A biblioteca e o BFF rodam os mesmos vetores | CPF, CNPJ alfanumérico e conta dão o mesmo HMAC em todo lugar; conta e documento nunca colidem ([ADR-009](../05-adr/ADR-009-componente-de-pseudonimo.md)) |
| API de operação | Testes de contrato contra o [OpenAPI 3.1](../../openapi/coletor-operacao.yaml) e Testcontainers (MongoDB) | Cabeçalhos, `ETag` e `If-Match` com 412 e 428, `problem+json`, cursor, consulta em até 1 s no p95 e nenhum pseudônimo em log ([RNF14](../01-requisitos/requisitos.md#rnf14)) |
| Catálogo | Teste que compara o catálogo com a [tabela oficial](../00-visao-geral/referencias.md#f02) | Classe, TPM, cota, SLA e timeout iguais aos oficiais |
| Aceitação | Reqnroll com os `.feature` de [gherkin](../01-requisitos/gherkin/) | As regras em linguagem de negócio |
| Ponta a ponta | `docker compose` com o Simulator, o Coletor e os ingestores dos Validadores (ou falsos, enquanto eles não existem), com a chave HMAC falsa | Coleta completa de um consentimento, com 429, 423, 529, timeout e 401 provocados por regras de cenário do Simulator |
| Privacidade | Teste que percorre todas as saídas (eventos, logs, métricas, traces, buffer durável e base de transações) | Nenhum CPF, CNPJ ou credencial em claro ([RNF08](../01-requisitos/requisitos.md#rnf08)) |
| Carga | k6 contra um serviço de teste com a biblioteca, e o Coletor contra o Simulator, por comando na máquina e fora do CI ([roteiro da spec 010](../../specs/010-carga-de-ponta-a-ponta/quickstart.md)). O resultado decide se o gRPC entra ([Q04](../07-gerenciamento/perguntas.md#q04)) | Volume de captura ([RNF02](../01-requisitos/requisitos.md#rnf02)), p99 acrescentado pelo gateway ([RNF01](../01-requisitos/requisitos.md#rnf01)), TPM e cota respeitados com o tráfego dos produtos, atraso de envio ([RNF03](../01-requisitos/requisitos.md#rnf03)), perda visível ([RNF05](../01-requisitos/requisitos.md#rnf05)) e memória limitada em paginação longa ([RNF07](../01-requisitos/requisitos.md#rnf07)) |
| Caos | Derrubar instância, MongoDB, Redis e um ingestor durante a carga | Na coleta ativa, nenhuma perda depois do aceite do buffer durável ([RNF04](../01-requisitos/requisitos.md#rnf04)). O outro ingestor segue recebendo. Descarte sempre contado |

## Regras específicas
- **Tempo:** relógio injetado. Nenhum teste espera um minuto, uma hora ou um mês de verdade.
- **Infraestrutura:** no CI, teste de integração sem a infraestrutura **falha** em vez de ser pulado. A POC pulava esses testes em silêncio.
- **Sorteio:** backoff com variação usa semente fixa em teste.
- **Simulator fixado:** a versão do Simulator usada no CI fica fixada, como as specs.
- **Herança da POC:** os cerca de 91 casos da POC (claim, cota, paginação, lote, backoff, saúde e reativação) entram como lista de cenários a cobrir, reescritos contra as regras deste projeto ([confronto](../01-requisitos/confronto-com-a-poc.md#testes-e-carga)).
