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

  # RN52
  Cenário: 401 bloqueia
    Dado que o Banco Estável responde 401 para o consentimento de Mariana
    Então o fluxo deve ficar "bloqueado"
    E não deve ser repetido sozinho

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
