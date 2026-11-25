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

    # A paginação completa depende da coleta ativa: entra com a spec 005.
    @spec-005
    Exemplos: Paginação da coleta ativa
      | chamada                                 | pcm                 | mqd                                          |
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

  # RN16, RN62. Depende da coleta ativa: entra com a spec 005. A spec 002 só registra o aceite por destino.
  @spec-005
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
  Esquema do Cenário: Falha transitória ou resposta não esperada é repetida por até 15 minutos
    Quando o ingestor responde <falha>
    Então a biblioteca deve logar o erro
    E deve repetir o lote com espera exponencial a partir de 1 s, teto de 60 s e variação
    E o lote deve continuar no buffer até o aceite ou por no máximo 15 minutos

    Exemplos:
      | falha                 |
      | 503 sem "Retry-After" |
      | 500                   |
      | falha de rede         |
      | 404                   |
      | 403                   |

  # RN63, RN16
  Cenário: Depois de 15 minutos, a biblioteca desiste e a coleta fica não finalizada
    Dado uma página da coleta ativa no buffer durável
    E o ingestor do Validador MQD fora do ar há 15 minutos
    Quando o prazo de envio acaba
    Então o evento deve sair do buffer e ir para o descarte com o motivo "envio_falhou"
    E deve sair um alerta crítico
    E a coleta daquele fluxo deve ficar como não finalizada, sem chamar a transmissora de novo nesse momento

  # RN63
  Cenário: Dentro do prazo, só o envio é repetido
    Dado uma página da coleta ativa no buffer durável
    Quando o ingestor do Validador MQD volta 5 minutos depois de cair
    Então a página deve ser enviada a partir do buffer
    E a transmissora não deve ser chamada de novo

  # UC09
  Esquema do Cenário: O lote fecha pelo que vier primeiro
    Dado o lote configurado com 5000 eventos, 5 MB ou 1 s
    Quando <situacao>
    Então o lote deve ser enviado

    Exemplos:
      | situacao                                  |
      | o buffer junta 5000 eventos               |
      | os eventos somam 5 MB                     |
      | passa 1 s desde o primeiro evento do lote |

  # UC09, RN63
  Cenário: Lote inválido vai inteiro para o descarte
    Quando o ingestor responde 400 sem a lista de recusados a um lote de 100 eventos
    Então os 100 eventos devem ir para o descarte com o motivo "lote_invalido", sem nova tentativa
    E deve sair um alerta

  # UC09, RN63, D19 do contrato
  Cenário: 400 com a lista de recusados é aceite parcial
    Dado um lote de 500 eventos
    Quando o ingestor do Validador PCM responde 400 com 2 eventos recusados por posição
    Então os 498 aceitos devem sair do buffer
    E só os 2 recusados devem ir para o descarte, com o motivo "recusado_ingestor"
    E deve sair um alerta

  # UC09
  Cenário: Credencial inválida pausa o destino sem perder eventos
    Quando o ingestor do Validador PCM responde 401
    Então os eventos devem continuar no buffer, dentro do prazo de envio
    E o envio ao Validador PCM deve pausar, com alerta crítico
    E a credencial deve ser testada de novo em 5 minutos
    Mas o envio ao Validador MQD deve seguir

  # UC09
  Cenário: Lote grande demais é dividido
    Quando o ingestor responde 413 a um lote de 1000 eventos
    Então a biblioteca deve reenviar dois lotes de 500 eventos

  # UC09, RN66
  Cenário: Evento que sozinho passa do limite vai para o descarte
    Quando o ingestor responde 413 a um lote de 1 evento
    Então o evento deve ir para o descarte com o motivo "evento_grande_demais"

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
      | motivo               |
      | fila_cheia           |
      | buffer_cheio         |
      | recusado_ingestor    |
      | lote_invalido        |
      | evento_grande_demais |
      | envio_falhou         |

  # RN64a, RN63
  Cenário: Nenhum evento fica no buffer além do prazo de envio
    Dado que um evento "chamada.capturada" está no buffer desde 15 minutos e 1 segundo atrás, sem aceite
    Quando o Coletor avalia o buffer
    Então o evento não deve estar mais no buffer
    E deve existir um alerta crítico de envio desistido
