# language: pt
# Casos de uso: UC01, UC02, UC11 — ../casos-de-uso/README.md
# Regras (RNxx): ../regras-de-negocio.md
Funcionalidade: Capturar o tráfego Open Finance nas duas pontas
  Como time do Validador PCM e do Validador MQD
  Quero que toda chamada Open Finance da instituição seja registrada
  Para encontrar não conformidades antes do regulador

  # RN01
  Esquema do Cenário: Toda chamada vira um registro com o papel da instituição
    Dado que <origem> chama <destino> em "<endpoint>"
    Quando a chamada termina
    Então deve existir um evento "chamada.capturada" com o "role" "<role>"
    E "clientOrgId" e "serverOrgId" devem ser os "organisationId" de "<cliente>" e "<servidor>"

    Exemplos:
      | origem          | destino         | endpoint                           | role   | cliente       | servidor      |
      | a Instituição A | o Banco Estável | /accounts/v2/accounts              | CLIENT | Instituição A | Banco Estável |
      | o Banco Alfa    | a Instituição A | /credit-cards-accounts/v2/accounts | SERVER | Banco Alfa    | Instituição A |

  # RN02
  Cenário: A biblioteca envia direto aos ingestores
    Dado que a biblioteca está instalada no app da Instituição A
    Quando a Instituição A faz 10 chamadas GET com resposta 200 ao Banco Estável
    Então o ingestor do Validador PCM deve receber 10 eventos "chamada.capturada"
    E o ingestor do Validador MQD deve receber 10 eventos "resposta.capturada"

  # RN02
  Cenário: O lado SERVER mede pelo middleware
    Dado que a biblioteca está instalada como middleware na API de contas da Instituição A
    Quando o Banco Alfa chama "/accounts/v2/accounts"
    Então deve sair "chamada.capturada" com "role" "SERVER"
    E "processTimespan" deve ir da chegada da chamada ao último byte da resposta enviado

  # RN03
  Cenário: O registro traz os dados da chamada
    Dado que a Instituição A chama o Banco Estável em "/accounts/v2/accounts/{accountId}/transactions" com o "x-fapi-interaction-id" "a1b2"
    E o Banco Estável responde 200 com o "x-fapi-interaction-id" "a1b2"
    Quando o registro chega ao Coletor
    Então ele deve trazer método, URL, status, instantes de envio e de fim em UTC com milissegundos, tamanho, query string e "consentId"
    E deve trazer o "x-fapi-interaction-id" enviado e o recebido

  # RN04
  Cenário: O endpoint é identificado pelo template da spec
    Dado que a Instituição A chama "/open-banking/accounts/v2/accounts/abc-123/transactions"
    Quando o Coletor identifica o endpoint
    Então o template deve ser "/open-banking/accounts/v2/accounts/{accountId}/transactions"
    E a versão deve ser "v2"
    E família, grupo e classe de frequência devem vir do catálogo

  # RN04
  Cenário: URL fora do catálogo também é entregue
    Dado que a Instituição A chama "/open-banking/accounts/v99/accounts"
    Quando o Coletor identifica o endpoint
    Então o evento "chamada.capturada" deve sair com o endpoint vazio e "unknownEndpoint" verdadeiro

  # RN05
  Cenário: A captura não bloqueia a chamada
    Dado que os dois ingestores estão fora do ar
    Quando a Instituição A chama o Banco Estável
    Então a chamada deve terminar no mesmo tempo que terminaria sem a biblioteca

  # RN05
  Cenário: Um ingestor fora do ar não segura o outro
    Dado que o ingestor do Validador MQD está fora do ar
    Quando a Instituição A faz chamadas ao Banco Estável
    Então o ingestor do Validador PCM deve continuar recebendo os eventos

  # RN05
  Cenário: Buffer cheio descarta e conta
    Dado que a fila da biblioteca para o Validador PCM está cheia
    Quando chega um novo registro de captura
    Então o registro mais novo deve ser descartado
    E a métrica de descarte com o motivo "fila_cheia" deve somar 1

  # RN06
  Esquema do Cenário: Os instantes seguem a definição da PCM oficial da release 2026D
    Dado que a chamada com "role" "<role>" começou às 10:00:00.000
    E o primeiro byte da resposta passou às 10:00:00.200
    E o último byte da resposta passou às 10:00:00.900
    Quando sai o evento "chamada.capturada"
    Então "timestamp" deve ser 10:00:00.000
    E "processTimespan" deve ser 900
    E "timeToFirstByte" deve ser 200

    Exemplos:
      | role   |
      | CLIENT |
      | SERVER |

  # RN06
  Cenário: Timeout não tem primeiro byte
    Dado que a chamada da Instituição A ao Banco Lento não recebeu resposta em 15 segundos
    Quando sai o evento "chamada.capturada"
    Então "statusCode" deve ser 408
    E "processTimespan" deve ser o tempo esperado
    E "timeToFirstByte" deve ficar vazio

  # RN06a
  Esquema do Cenário: Chamada sem resposta também é capturada
    Dado que a chamada da Instituição A ao Banco Lento termina em "<falha>"
    Quando o registro chega ao Coletor
    Então o evento "chamada.capturada" deve ter o "outcome" "<outcome>" e o "statusCode" <status>

    Exemplos:
      | falha                          | outcome               | status |
      | 15 s sem resposta              | timeout               | 408    |
      | conexão recusada               | connection-failure    | vazio  |
      | cancelada antes de ser enviada | cancelled-before-send | vazio  |

  # RN05a
  Cenário: Cada página leva o seu próprio x-fapi-interaction-id
    Dado que a coleta ativa busca 3 páginas de transações de Mariana no Banco Estável
    Então as 3 requisições devem ter "x-fapi-interaction-id" diferentes, todos UUID
    E as 3 devem ter o mesmo "correlationId"

  # RN93
  Cenário: O catálogo só usa endpoints aceitos pela PCM oficial
    Quando o catálogo é comparado com a lista de endpoints aceitos pela PCM oficial
    Então todo template do catálogo deve estar na lista

  # RN07
  Cenário: O Coletor não corrige o que captura
    Dado que o Banco Estável devolve um "x-fapi-interaction-id" diferente do enviado
    E um corpo fora do schema
    Quando o Coletor registra a chamada
    Então os dois valores e o corpo devem sair como vieram
    E nenhum erro deve ser atribuído pelo Coletor

  # RN08
  Esquema do Cenário: Toda API Open Finance entra na captura
    Quando a Instituição A chama "<api>" no Banco Estável
    Então deve existir um evento "chamada.capturada"

    Exemplos:
      | api                         |
      | POST /token                 |
      | POST /consents/v3/consents  |
      | GET /resources/v3/resources |
      | GET /accounts/v2/accounts   |

  # RN09
  Esquema do Cenário: Todo evento traz a marca do ambiente
    Dado que a implantação tem a marca "<marca>"
    Quando o Coletor emite um evento
    Então o campo "environment" deve ser "<marca>"

    Exemplos:
      | marca |
      | dev   |
      | hml   |
      | prd   |

  # RN90
  Cenário: O catálogo vem das specs fixadas por commit
    Dado que o commit fixado das specs oficiais muda
    Quando o catálogo é carregado
    Então os templates devem sair das specs do commit novo
    E nenhuma rota pode ter sido escrita à mão

  # RN91
  Cenário: O catálogo bate com a tabela oficial
    Dado o catálogo carregado
    Então classe, TPM, limite operacional, SLA e timeout de cada endpoint devem ser iguais aos da tabela oficial

  # RN92
  Cenário: Versão desligada para a coleta continua capturada
    Dado que a versão "v1" de "/accounts/{accountId}/transactions" está desligada para a coleta ativa
    Quando um sistema da Instituição A chama essa versão no Banco Estável
    Então a coleta ativa não deve usar essa versão
    Mas a chamada deve ser capturada
