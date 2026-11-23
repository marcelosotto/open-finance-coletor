# language: pt
# Casos de uso: UC09 — ../casos-de-uso/README.md
# Regras (RNxx): ../regras-de-negocio.md
Funcionalidade: Enviar os eventos ao ingestor de cada Validador
  Como time do Validador MQD e do Validador PCM
  Quero receber cada evento pelo menos uma vez
  Para não perder nenhuma chamada sem saber

  # RN60
  Esquema do Cenário: Cada chamada vira os eventos certos, cada um no seu destino
    Dado uma chamada <chamada>
    Então o Validador PCM deve receber <pcm>
    E o Validador MQD deve receber <mqd>

    Exemplos:
      | chamada                                 | pcm                 | mqd                                          |
      | GET 200 com corpo em endpoint conhecido | "chamada.capturada" | "resposta.capturada"                         |
      | GET 500                                 | "chamada.capturada" | nada                                         |
      | GET 200 em URL fora do catálogo         | "chamada.capturada" | nada                                         |
      | POST 201 em /consents                   | "chamada.capturada" | nada                                         |
      | GET que fecha uma paginação completa    | "chamada.capturada" | "resposta.capturada" e "paginacao.concluida" |

  # RN61
  Cenário: O mesmo fato tem o mesmo eventId
    Dado que o evento da página 2 foi enviado e o aceite se perdeu
    Quando a biblioteca reenvia o evento
    Então o "eventId" deve ser igual ao do primeiro envio

  # RN62
  Cenário: O evento só sai do buffer depois do aceite
    Dado um evento no buffer
    Quando o ingestor responde com falha
    Então o evento deve continuar no buffer

  # RN62
  Cenário: Na coleta ativa, a queda de uma instância não perde eventos
    Dado 1000 eventos da coleta ativa gravados no buffer durável
    Quando a instância cai antes de enviar
    Então os 1000 eventos devem ser enviados depois

  # RN16, RN62
  Cenário: A data coberta espera o aceite dos dois ingestores
    Dado que o Validador PCM aceitou todas as páginas de uma coleta
    Mas o Validador MQD ainda não aceitou a última página
    Então a data coberta não deve avançar

  # RN63
  Cenário: Aceite parcial manda os recusados para o descarte
    Dado um lote de 500 eventos
    Quando o ingestor recusa 2 por validação
    Então os 498 aceitos devem sair do buffer
    E os 2 recusados devem ir para o descarte com o motivo, sem nova tentativa
    E deve sair um alerta

  # RN63
  Cenário: Falha transitória do ingestor é repetida
    Quando o ingestor responde 503
    Então a biblioteca deve repetir o lote com espera crescente e variação

  # RN64
  Cenário: Ingestor cheio reduz o envio e a coleta ativa
    Dado que o ingestor do Validador MQD responde 429 com "Retry-After" 10
    E o buffer durável passou do limite
    Então a biblioteca deve esperar 10 s para enviar ao Validador MQD
    E deve reduzir a coleta ativa
    Mas a captura de tráfego deve continuar

  # RN65
  Cenário: As páginas saem em ordem e o resumo depois
    Dado uma paginação de 3 páginas
    Então os eventos das páginas 1, 2 e 3 devem sair nessa ordem
    E "paginacao.concluida" deve sair depois da página 3

  # RN66
  Esquema do Cenário: Todo descarte é contado e alertado
    Quando um evento é descartado por "<motivo>"
    Então a métrica de descarte com o motivo "<motivo>" deve somar 1
    E deve sair um alerta em até 5 minutos

    Exemplos:
      | motivo             |
      | fila_cheia         |
      | buffer_cheio       |
      | recusado_ingestor  |

  # RN64a
  Cenário: Evento parado há mais de 1 hora gera alerta crítico
    Dado que um evento "chamada.capturada" está no buffer durável desde 1 hora e 1 minuto atrás
    Quando o Coletor avalia a saúde
    Então deve existir um alerta crítico de atraso de envio
