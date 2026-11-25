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
      | a Instituição A | o Banco Alfa    | /credit-cards-accounts/v2/accounts | CLIENT | Instituição A | Banco Alfa    |

  # RN02
  Cenário: O gateway mede e envia direto aos ingestores
    Dado que o app da Instituição A chama o Open Finance pelo gateway de medição
    Quando a Instituição A faz 10 chamadas GET com resposta 200 ao Banco Estável
    Então o ingestor do Validador PCM deve receber 10 eventos "chamada.capturada"
    E o ingestor do Validador MQD deve receber 10 eventos "resposta.capturada"

  # RN02. As chamadas recebidas não passam pelo gateway: pendente (Q19).
  @pendente-q19
  Cenário: O lado SERVER mede pelo middleware
    Dado que a biblioteca está instalada como middleware na API de contas da Instituição A
    Quando o Banco Alfa chama "/accounts/v2/accounts"
    Então deve sair "chamada.capturada" com "role" "SERVER"
    E "processTimespan" deve ir da chegada da chamada ao último byte da resposta enviado

  # RN03
  Cenário: O registro traz os dados da chamada
    Dado que a Instituição A chama o Banco Estável em "/accounts/v2/accounts/{accountId}/transactions" com o "x-fapi-interaction-id" "6f1c2b8e-1d4a-4c3b-9e2f-7a5b8c9d0e1f"
    E o Banco Estável responde 200 com o "x-fapi-interaction-id" "6f1c2b8e-1d4a-4c3b-9e2f-7a5b8c9d0e1f"
    Quando o registro chega ao Coletor
    Então ele deve trazer método, URL, status, instantes de envio e de fim em UTC com milissegundos, tamanho, query string e "consentId"
    E deve trazer o "x-fapi-interaction-id" enviado e o recebido

  # RN02 — o gateway repassa sem mudar a chamada
  Cenário: O gateway devolve a resposta do proxy como veio
    Dado que o app da Instituição A chama o gateway em "/{consentId}/open-banking/accounts/v2/accounts" com um token
    Quando o proxy do fornecedor responde 200 com um corpo
    Então o app deve receber o mesmo status, os mesmos cabeçalhos e o mesmo corpo
    E o proxy deve ter recebido o mesmo token, a mesma rota e o mesmo consentimento

  # RN03a
  Cenário: O banco e o cliente vêm do consentimento
    Dado que o consentimento "c-1" é de Mariana no Banco Estável
    Quando o app chama o gateway com o consentimento "c-1"
    Então o evento "chamada.capturada" deve trazer o "serverOrgId" do Banco Estável e o "documentHash" de Mariana

  # RN03a, RN66
  Cenário: Consentimento desconhecido vai para o descarte contado
    Dado que o consentimento "c-desconhecido" não está no registro de consentimentos
    Quando o app chama o gateway com esse consentimento
    Então a chamada deve ser repassada e respondida normalmente
    Mas nenhum evento deve sair
    E a métrica de descarte com o motivo "contexto_incompleto" deve somar 1

  # RN04 (a identificação em si está em catalogo.feature)
  Cenário: URL fora do catálogo também é entregue
    Dado que a Instituição A chama "/open-banking/accounts/v99/accounts"
    Quando o Coletor identifica o endpoint
    Então o evento "chamada.capturada" deve sair com o endpoint vazio e "unknownEndpoint" verdadeiro

  # RN05, RNF01. A meta de tempo é medida pela carga do gateway (quickstart da spec 003), não no CI.
  @medido-pela-carga
  Cenário: A captura não bloqueia a chamada
    Dado que os dois ingestores estão fora do ar
    Quando a Instituição A chama o Banco Estável
    Então a chamada deve terminar em no máximo 10 ms a mais que direto no proxy, no p99

  # RN05, PR04
  Cenário: Uma falha da medição não muda a chamada
    Dado que a medição falha ao montar o evento de uma chamada
    Quando o app chama o gateway
    Então o app deve receber a resposta do proxy normalmente
    E a falha deve virar log e métrica

  # RN73
  Cenário: O token passa pelo gateway sem ser guardado
    Dado que o app chama o gateway com "Authorization: Bearer token-de-teste"
    Quando a chamada termina
    Então o proxy deve ter recebido o token
    Mas o token não deve aparecer em evento, log, trace nem buffer

  # RN05
  Cenário: Um ingestor fora do ar não segura o outro
    Dado que o ingestor do Validador MQD está fora do ar
    Quando a Instituição A faz chamadas ao Banco Estável
    Então o ingestor do Validador PCM deve continuar recebendo os eventos

  # RN05
  Cenário: Buffer cheio descarta e conta
    Dado que a fila do Coletor para o Validador PCM está cheia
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

  # RN05a. Depende da coleta ativa: entra com a spec 005.
  @spec-005
  Cenário: Cada página leva o seu próprio x-fapi-interaction-id
    Dado que a coleta ativa busca 3 páginas de transações de Mariana no Banco Estável
    Então as 3 requisições devem ter "x-fapi-interaction-id" diferentes, todos UUID
    E as 3 devem ter o mesmo "correlationId"

  # RN93. Precisa de uma captura da lista de endpoints aceitos pela PCM no repositório.
  @pendente-lista-pcm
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

  # RN92. Depende da configuração de versões da coleta ativa: entra com a spec 005.
  @spec-005
  Cenário: Versão desligada para a coleta continua capturada
    Dado que a versão "v1" de "/accounts/{accountId}/transactions" está desligada para a coleta ativa
    Quando um sistema da Instituição A chama essa versão no Banco Estável
    Então a coleta ativa não deve usar essa versão
    Mas a chamada deve ser capturada
