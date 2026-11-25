# language: pt
# Casos de uso: UC05, UC07 — ../casos-de-uso/README.md
# Regras (RNxx): ../regras-de-negocio.md
Funcionalidade: Respeitar os limites oficiais da transmissora
  Como instituição receptora
  Quero coletar dentro do TPM e do limite operacional
  Para nunca causar 429 ou 423 a quem usa os mesmos limites

  # RN30
  Cenário: O ritmo é por transmissora e endpoint
    Dado que "/accounts" do Banco Estável chegou ao ritmo máximo no minuto
    Quando o Coletor quer chamar "/accounts/{accountId}" no mesmo minuto
    Então a chamada deve ter ficha

  # RN30
  Cenário: Toda requisição pede ficha
    Quando o Coletor busca uma coleta de 3 páginas com uma repetição
    Então deve pedir 4 fichas

  # RN31
  Esquema do Cenário: TPM da alta pelo QCA calculado na base da instituição
    Dado que a Instituição A tem <qca> consentimentos ativos com o Banco Estável
    Então o TPM de um endpoint de classe alta deve ser <tpm>

    Exemplos:
      | qca     | tpm   |
      | 1000000 | 2500  |
      | 2000000 | 5000  |
      | 3000000 | 8000  |
      | 6000000 | 10000 |
      | 8000000 | 12000 |

  # RN32
  Cenário: O Coletor usa só uma fração do TPM
    Dado que o endpoint tem TPM 1000 e a fração configurada é 90%
    Quando o Coletor chama no mesmo minuto
    Então deve parar em 900 chamadas

  # RN32
  Cenário: O minuto é cheio
    Dado que o ritmo chegou ao máximo às 10h25m59s
    Quando o Coletor tenta às 10h26m00s
    Então a chamada deve ter ficha

  # RN33
  Esquema do Cenário: Só respostas 2XX contam na cota
    Dado que a primeira página respondeu <status>
    Então o consumo da cota deve somar <soma>

    Exemplos:
      | status | soma |
      | 200    | 1    |
      | 429    | 0    |
      | 500    | 0    |

  # RN33
  Cenário: Páginas seguintes não contam
    Quando o Coletor busca uma consulta de 5 páginas
    Então o consumo da cota deve somar 1

  # RN34
  Cenário: A coleta usa no máximo 20% da cota
    Dado que a cota mensal do endpoint é 30
    E a coleta ativa já recebeu 6 respostas 2XX no mês para esse objeto e cliente
    Quando chega o próximo vencimento do fluxo
    Então o Coletor não deve chamar
    E o fluxo deve voltar no início do mês seguinte

  # RN34
  Cenário: A coleta para quando o total chega a 70%
    Dado que a cota mensal do endpoint é 30
    E a coleta ativa recebeu 2 respostas 2XX e os produtos receberam 19 no mês
    Quando chega o próximo vencimento do fluxo
    Então o Coletor não deve chamar

  # RN34
  Cenário: Repetição conta no teto da coleta
    Dado que a cota é 30, a coleta recebeu 5 respostas 2XX e a última coleta falhou
    Quando o Coletor repete a coleta
    Então a repetição deve caber nos 20% da coleta

  # RN34
  Cenário: Reserva sem 2XX é devolvida
    Dado que o Coletor reservou a cota
    Quando a primeira página responde 500
    Então a reserva deve ser devolvida

  # RN35
  Cenário: O consumo dos produtos entra na conta
    Dado que o gateway mediu 10 respostas 2XX de um app da Instituição A em "/accounts/{accountId}/balances" para a conta de Mariana no mês
    Quando o Coletor calcula a cota disponível desse endpoint, objeto e cliente
    Então deve somar as 10 respostas ao consumo total

  # RN36
  Esquema do Cenário: 429 espera e não conta falha
    Dado que o Banco Restritivo responde 429 com "Retry-After" <retry>
    Então o fluxo deve voltar em <espera>
    E a contagem de falhas não deve mudar

    Exemplos:
      | retry   | espera |
      | 30      | 30 s   |
      | ausente | 60 s   |

  # RN37
  Cenário: 423 espera o mês seguinte
    Dado que o Banco Restritivo responde 423 em 2026-11-22
    Então o fluxo deve voltar no início de dezembro
    E a contagem de falhas não deve mudar

  # RN38
  Cenário: 529 reduz o ritmo naquela transmissora
    Dado que o Banco Instável responde 529
    Então a coleta deve terminar com o desfecho "falha_transitoria"
    E o Coletor deve reduzir o ritmo no Banco Instável pelo tempo configurado

  # RN39
  Cenário: O Coletor desiste depois do timeout oficial
    Quando o Banco Lento não responde em 15 s
    Então a chamada deve terminar com o desfecho "timeout"
    E ser registrada com o "statusCode" 408
