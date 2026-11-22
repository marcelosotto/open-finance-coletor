# language: pt
# Casos de uso: UC09 — ../casos-de-uso/README.md
# Regras (RNxx): ../regras-de-negocio.md
Funcionalidade: Entregar os eventos à API de ingestão
  Como time do MQD e do PCM
  Quero receber cada evento pelo menos uma vez
  Para não perder nenhuma chamada sem saber

  # RN60
  Esquema do Cenário: Cada registro vira os eventos certos
    Dado uma chamada <chamada>
    Então devem sair os eventos <eventos>

    Exemplos:
      | chamada                                      | eventos                                    |
      | com 200 em endpoint conhecido                | "chamada.capturada" e "resposta.capturada" |
      | com 500                                      | só "chamada.capturada"                     |
      | com 200 em URL fora do catálogo              | só "chamada.capturada"                     |
      | que fecha uma paginação completa da coleta   | também "paginacao.concluida"               |

  # RN61
  Cenário: O mesmo fato tem o mesmo eventId
    Dado que o evento da página 2 foi enviado e o aceite se perdeu
    Quando o Coletor reenvia o evento
    Então o "eventId" deve ser igual ao do primeiro envio

  # RN62
  Cenário: O evento só sai da caixa depois do aceite
    Dado um evento na caixa de saída
    Quando a ingestão responde com falha
    Então o evento deve continuar na caixa

  # RN62
  Cenário: A queda de uma instância não perde eventos
    Dado 1000 eventos gravados na caixa de saída
    Quando a instância cai antes de enviar
    Então os 1000 eventos devem ser enviados depois

  # RN63
  Cenário: Aceite parcial manda os recusados para o descarte
    Dado um lote de 500 eventos
    Quando a ingestão recusa 2 por validação
    Então os 498 aceitos devem sair da caixa
    E os 2 recusados devem ir para o descarte com o motivo, sem nova tentativa
    E deve sair um alerta

  # RN63
  Cenário: Falha transitória da ingestão é repetida
    Quando a ingestão responde 503
    Então o Coletor deve repetir o lote com espera crescente e variação

  # RN64
  Cenário: Ingestão cheia reduz o envio e a coleta ativa
    Dado que a ingestão responde 429 com "Retry-After" 10
    E a caixa de saída passou do limite
    Então o Coletor deve esperar 10 s para enviar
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
      | buffer_cheio       |
      | caixa_cheia        |
      | recusado_ingestao  |

  # RN64a
  Cenário: Evento parado há mais de 6 dias gera alerta crítico
    Dado que um evento "chamada.capturada" está na caixa de saída desde 6 dias e 1 hora atrás
    Quando o Coletor avalia a saúde
    Então deve existir um alerta crítico de prazo do PCM
