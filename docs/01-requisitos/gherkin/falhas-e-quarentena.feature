# language: pt
# Casos de uso: UC07, UC08 — ../casos-de-uso/README.md
# Regras (RNxx): ../regras-de-negocio.md
Funcionalidade: Reagir às falhas sem insistir onde não adianta
  Como operador Open Finance
  Quero que cada desfecho tenha a reação certa
  Para não gastar cota nem esconder problemas

  # RN50
  Esquema do Cenário: Falha transitória espera cada vez mais
    Dado que o fluxo do Banco Instável tem <falhas> falhas seguidas
    Quando a coleta falha com 500
    Então o próximo vencimento deve ser em <espera>, com variação de até 20%

    Exemplos:
      | falhas | espera |
      | 0      | 5 min  |
      | 1      | 30 min |
      | 2      | 2 h    |
      | 3      | 6 h    |

  # RN50
  Cenário: O backoff tem teto
    Dado qualquer quantidade de falhas
    Então o próximo vencimento nunca deve passar de 24 h, mais a variação

  # RN50
  Cenário: Timeout e paginação recusada contam como falha
    Dado que o fluxo do Banco Instável tem 0 falhas seguidas
    Quando a coleta termina com "timeout"
    Então a contagem de falhas deve ser 1

  # RN46b
  Cenário: O 202 da API de Recursos no prazo de preparação não conta falha
    Dado que o fluxo de recursos de Mariana foi criado há 1 minuto e tem 2 falhas seguidas
    Quando o Banco Estável responde 202 sem corpo na API de Recursos
    Então o desfecho deve ser "em_preparacao", sem contar falha
    E a nova tentativa deve ser em até 2 min

  # RN46b
  Cenário: O 202 depois do prazo de preparação é desvio e conta falha
    Dado que o fluxo de recursos de Mariana foi criado há 10 minutos e tem 2 falhas seguidas
    Quando o Banco Estável responde 202 sem corpo na API de Recursos
    Então o desfecho deve ser "falha_transitoria" com o código "202", com 3 falhas seguidas

  # RN96, ADR-012
  Cenário: A chamada que falhou vai à base de transações, e o fluxo guarda só a hora
    Dado que o fluxo tem 1 falhas seguidas
    Quando a coleta falha com 500
    Então a execução deve ir à base de transações com o status 500, a URL e o correlationId da coleta
    E o fluxo deve guardar só a hora da última falha

  # RN51
  Cenário: Cinco falhas levam à quarentena
    Dado que o fluxo tem 4 falhas seguidas
    Quando a coleta falha de novo
    Então o fluxo deve ficar "em quarentena"

  # RN51
  Cenário: Sucesso zera as falhas
    Dado que o fluxo tem 3 falhas seguidas
    Quando a coleta termina com sucesso
    Então a contagem de falhas deve ser 0

  # RN51
  Cenário: Fluxo desligado durante a coleta não entra em quarentena
    Dado que o fluxo tem 4 falhas seguidas
    E o fluxo é desligado na configuração durante a coleta
    Quando a coleta falha de novo
    Então o fluxo deve ficar "desligado"
    E a contagem de falhas deve ser 5

  # RN52
  Cenário: 401 bloqueia
    Dado que o Banco Estável responde 401 para o consentimento de Mariana
    Então o fluxo deve ficar "bloqueado"
    E não deve ser repetido sozinho

  # RN52, UC05
  Cenário: Token do proxy recusado não bloqueia
    Dado que o proxy recusa o token duas vezes
    Então o fluxo deve ficar "ativo"
    E a contagem de falhas deve ser 1
    E deve sair um alerta de token recusado

  # RN53
  Esquema do Cenário: 403 depende do estado do recurso
    Dado que o Banco Estável responde 403 com "<code>"
    Então o fluxo deve <reacao>

    Exemplos:
      | code                                    | reacao                           |
      | STATUS_RESOURCE_TEMPORARILY_UNAVAILABLE | voltar em 24 h, sem contar falha |
      | STATUS_RESOURCE_PENDING_AUTHORISATION   | voltar em 24 h, sem contar falha |
      | STATUS_RESOURCE_UNAVAILABLE             | ficar bloqueado                  |

  # RN54
  Cenário: 422 de parâmetro é defeito nosso
    Dado que o Banco Estável responde 422 "PARAMETRO_INVALIDO"
    Então o fluxo deve somar uma falha
    E deve sair um alerta para o time

  # UC07
  Cenário: Falha no envio não conta como falha do banco
    Dado que o fluxo tem 2 falhas seguidas
    Quando os ingestores não aceitam a paginação a tempo
    Então a contagem de falhas deve ser 2
    E o próximo vencimento deve ser em 5 min
    E a data coberta não deve avançar

  # RN55
  Cenário: Reativar exige motivo
    Dado que Otávio seleciona 40 fluxos em quarentena do Banco Instável
    Quando ele reativa sem motivo
    Então a reativação deve ser recusada

  # RN55
  Cenário: Reativação grava auditoria
    Quando Otávio reativa 40 fluxos com o motivo "janela fora do ar encerrada"
    Então os fluxos devem voltar para a fila com 0 falhas
    E a auditoria deve ter usuário, data, motivo, antes e depois

  # RN55
  Esquema do Cenário: Bloqueado só volta com consentimento válido
    Dado que o fluxo de Mariana está bloqueado
    E o "GET /consents/{consentId}" no Banco Estável devolve "<status>"
    Quando Otávio reativa o fluxo com motivo
    Então a reativação deve ser <resultado>

    Exemplos:
      | status     | resultado |
      | AUTHORISED | aceita    |
      | REJECTED   | recusada  |

  # UC08
  Cenário: Fluxo ativo não é reativado
    Dado que o fluxo de Mariana está ativo
    Quando Otávio reativa o fluxo com motivo
    Então a reativação deve ser recusada para esse fluxo
    E a auditoria não deve ter registro desse fluxo

  # UC08, RN12
  Cenário: Fluxo desligado na configuração volta desligado
    Dado que o fluxo de Mariana está em quarentena
    E o fluxo de transações está desligado na configuração
    Quando Otávio reativa o fluxo com motivo
    Então o fluxo deve ficar "desligado"
