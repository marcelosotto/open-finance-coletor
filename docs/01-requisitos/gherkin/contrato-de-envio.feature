# language: pt
# Casos de uso: UC09, UC14 — ../casos-de-uso/README.md
# Regras (RNxx): ../regras-de-negocio.md · Contrato: ../contrato-de-envio.md
Funcionalidade: Cumprir o contrato de envio
  Como time do Validador MQD e do Validador PCM
  Quero eventos com formato, campos e versão previsíveis
  Para receber no meu ingestor sem conhecer o Coletor por dentro

  # RN60
  Cenário: Todo evento tem o envelope comum
    Quando a biblioteca emite qualquer evento
    Então ele deve ter "eventId", "eventType", "schemaVersion", "source", "environment", "producer" e "producedAt"

  # RN60
  Cenário: chamada.capturada traz o que o Validador PCM precisa, sem corpo
    Dado que a Instituição A chamou o Banco Estável em "/accounts/v2/accounts" e recebeu 200 em 320 ms
    Quando sai o evento "chamada.capturada"
    Então ele deve ter "role" "CLIENT", "clientOrgId", "serverOrgId", "httpMethod", "endpoint", "statusCode" 200, o "outcome" "response", "timestamp", "processTimespan" e "fapiInteractionId"
    E ele não deve ter corpo nem query string

  # RN60, RN74
  Cenário: resposta.capturada traz o corpo inteiro
    Dado uma resposta 200 de 478 KB em "/accounts/v2/accounts/{accountId}/transactions"
    Quando sai o evento "resposta.capturada"
    Então o corpo deve estar inteiro, sem truncar
    E o evento deve ter a query string e o "x-fapi-interaction-id" enviado e o recebido

  # RN46
  Cenário: paginacao.concluida aponta a primeira página
    Quando sai o evento "paginacao.concluida"
    Então ele deve ter o "correlationId", o "firstFapiInteractionId", as páginas, o total declarado, os registros recebidos e os identificadores por página

  # RN61
  Cenário: O eventId é determinístico
    Dado o mesmo fato emitido duas vezes
    Então os dois eventos devem ter o mesmo "eventId"
    E fatos diferentes devem ter "eventId" diferentes

  # RN66
  Cenário: O descarte é contado
    Quando um evento não chega ao ingestor por qualquer motivo
    Então o descarte deve estar contado na métrica com o motivo

  # UC14
  Esquema do Cenário: Mudança de contrato segue o versionamento
    Dado que o contrato está na versão "1.2.0"
    Quando a mudança é "<mudanca>"
    Então a nova versão deve ser "<versao>"
    E os ingestores devem aceitar <emissao>

    Exemplos:
      | mudanca                         | versao | emissao                              |
      | correção de texto ou de exemplo | 1.2.1  | só a versão nova                     |
      | campo novo e opcional           | 1.3.0  | só a versão nova                     |
      | campo removido                  | 2.0.0  | as duas versões durante a transição  |
      | sentido de um campo mudado      | 2.0.0  | as duas versões durante a transição  |

  # UC14
  Esquema do Cenário: Antes da 1.0.0, toda mudança de campo sobe o MINOR
    Dado que o contrato está na versão "0.5.0"
    Quando a mudança é "<mudanca>"
    Então a nova versão deve ser "0.6.0"
    E a mudança deve ser combinada com os dois times <transicao>

    Exemplos:
      | mudanca                    | transicao                  |
      | campo novo e opcional      | sem transição              |
      | campo removido             | sem a transição de 30 dias |
      | sentido de um campo mudado | sem a transição de 30 dias |

  # UC14
  Cenário: A transição de uma versão MAJOR tem prazo mínimo
    Quando uma versão MAJOR é publicada
    Então o contrato deve trazer a data de fim da transição
    E a transição deve durar pelo menos 30 dias

  # RN76. Depende do cálculo do pseudônimo na biblioteca: entra com a spec 003. A spec 002 cobre o campo no JSON Schema.
  @spec-003
  Cenário: accountHash é opcional e vem com a versão da chave
    Dado uma chamada da família Contas em que a biblioteca conhece a conta
    Quando saem "chamada.capturada" e "resposta.capturada"
    Então os dois devem ter o mesmo "accountHash" e o mesmo "hmacKeyVersion"
    E "schemaVersion" deve ser "0.5.0"

  # Versionamento. No Coletor roda contra um ingestor falso; a prova real é dos Validadores.
  Cenário: Um ingestor que não conhece o campo novo aceita o evento
    Dado um ingestor que valida pela versão 0.4.0 do contrato
    Quando chega um evento 0.5.0 com "accountHash"
    Então o ingestor deve aceitar o evento e ignorar o campo
