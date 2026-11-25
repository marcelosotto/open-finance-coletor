# language: pt
# Casos de uso: UC03, UC04, UC05 — ../casos-de-uso/README.md
# Regras (RNxx): ../regras-de-negocio.md
Funcionalidade: Agendar e coletar ativamente os fluxos dos consentimentos
  Como engenheira de plataforma
  Quero que cada fluxo seja coletado uma vez, no tempo certo
  Para gerar tráfego de dados sem desperdiçar cota

  Contexto:
    Dado que Mariana tem um consentimento "AUTHORISED" com a Instituição A no Banco Estável
    E a conta dela está "AVAILABLE" na API de Recursos

  # RN10
  Cenário: A chamada da coleta ativa também é capturada
    Quando o Coletor coleta as transações da conta de Mariana
    Então deve existir um evento "chamada.capturada" com a origem "coleta"

  # RN11
  Esquema do Cenário: Só recurso disponível de consentimento autorizado é coletado
    Dado que o consentimento está "<consentimento>"
    E o recurso está "<recurso>"
    Então o fluxo <resultado> estar na fila

    Exemplos:
      | consentimento | recurso                 | resultado |
      | AUTHORISED    | AVAILABLE               | deve      |
      | AUTHORISED    | TEMPORARILY_UNAVAILABLE | não deve  |
      | REJECTED      | AVAILABLE               | não deve  |

  # RN11
  Cenário: Dados Cadastrais não vêm da API de Recursos
    Dado que o consentimento só tem permissões cadastrais
    Então nenhum fluxo de recurso deve ser criado

  # RN12
  Cenário: Incluir um fluxo é configuração
    Quando o engenheiro liga um fluxo novo na configuração
    Então o fluxo deve valer sem deploy

  # UC12, RN84
  Cenário: A mudança de configuração fica no histórico
    Dado a configuração de fluxos na versão 1
    Quando Rafael muda a periodicidade das faturas com a versão 1 e um motivo
    Então a configuração deve ficar na versão 2
    E o histórico deve ter usuário, data, motivo, antes e depois

  # UC12
  Cenário: Mudança com versão antiga é recusada
    Dado a configuração de fluxos na versão 2
    Quando alguém muda a configuração com a versão 1
    Então a mudança deve ser recusada
    E a configuração deve ficar na versão 2

  # RN13
  Esquema do Cenário: A janela sai da data coberta
    Dado que hoje é 2026-11-22
    E a data coberta do fluxo é <coberta>
    Quando o Coletor coleta o fluxo
    Então deve chamar "<chamada>" de <de> até 2026-11-22

    Exemplos:
      | coberta    | chamada               | de         |
      | vazia      | /transactions         | 2025-11-22 |
      | 2026-11-19 | /transactions-current | 2026-11-19 |
      | 2026-10-01 | /transactions         | 2026-10-01 |

  # RN14
  Cenário: As datas vão sempre em par
    Quando o Coletor chama "/transactions" da conta de Mariana
    Então a URL deve ter "fromBookingDate" e "toBookingDate"

  # RN14
  Cenário: Pagamentos de empréstimo são uma foto
    Dado que Mariana tem um empréstimo no Banco Estável
    Quando o Coletor coleta o fluxo "pagamentos"
    Então a chamada deve ser "/contracts/{contractId}/payments" sem datas

  # RN15
  Cenário: O dia coberto entra de novo
    Dado que a data coberta é 2026-11-21
    Quando o Coletor coleta o fluxo
    Então a janela deve começar em 2026-11-21

  # RN15
  Cenário: Identificador provisório que muda não é erro do Coletor
    Dado que uma transação veio com identificador provisório em "TRANSACAO_PROCESSANDO"
    E no dia seguinte veio "TRANSACAO_EFETIVADA" com o identificador definitivo
    Então o Coletor deve entregar as duas respostas como vieram

  # RN16
  Cenário: A data coberta só avança com todas as páginas aceitas
    Dado uma coleta de 3 páginas
    E a página 3 ainda não foi aceita pelos dois ingestores
    Então a data coberta não deve avançar

  # RN16
  Cenário: Coleta interrompida recomeça da primeira página
    Dado que a instância caiu depois da página 2
    Quando o fluxo é coletado de novo
    Então a coleta deve começar pela página 1 da mesma janela

  # RN17
  Cenário: A periodicidade não passa da cota
    Dado que o endpoint tem cota mensal de 8
    Quando o engenheiro configura a periodicidade diária
    Então a configuração deve ser recusada

  # RN18
  Cenário: Consentimento revogado sai da fila sem esperar o 401
    Quando o sistema de consentimentos publica o evento de revogação do consentimento de Mariana
    Então os fluxos dele devem ficar bloqueados

  # RN18
  Cenário: A conferência periódica pega um evento perdido
    Dado que o evento de revogação do consentimento de Mariana se perdeu
    Quando roda a conferência periódica com o sistema de consentimentos
    Então os fluxos dele devem ficar bloqueados

  # RN18a
  Cenário: A conferência cria o consentimento cujo evento de criação se perdeu
    Dado que o evento de criação do consentimento de João se perdeu
    Quando roda a conferência periódica com o sistema de consentimentos
    Então o consentimento de João deve estar no Coletor, só com o pseudônimo do documento

  # RN18a
  Cenário: Consentimento que sumiu da lista inteira é alertado, sem bloqueio
    Dado que a lista inteira do sistema de consentimentos não traz o consentimento ativo de Mariana
    Quando roda a conferência diária
    Então os fluxos dele devem continuar na fila
    E a ausência deve ser contada e alertada com o consentId

  # RN18a
  Cenário: A conferência de hora em hora busca só o que mudou
    Dado que a última conferência que deu certo começou às 09:00
    E que só o consentimento de João mudou depois disso
    Quando roda a conferência das 10:00
    Então a lista deve ser pedida com atualizadoDesde 08:50
    E só o consentimento de João deve ser regravado

  # RN18a
  Cenário: Lista que falhou no meio não bloqueia ninguém
    Dado que o sistema de consentimentos caiu na segunda página da lista
    Quando roda a conferência periódica
    Então nenhum fluxo deve ser bloqueado
    E a falha deve ser contada e alertada

  # RN18a
  Cenário: Evento mais antigo não desfaz o mais novo
    Dado que o Coletor já gravou a revogação do consentimento de Mariana
    Quando chega atrasado o evento de autorização, com atualizadoEm anterior
    Então os fluxos dele devem continuar bloqueados

  # RN18a
  Cenário: Evento repetido não cria fluxo em dobro
    Quando o evento de autorização do consentimento de Mariana chega duas vezes
    Então deve existir um só fluxo de transações para a conta dela

  # RN19
  Cenário: O Coletor não guarda refresh token
    Quando o Coletor precisa chamar o Banco Estável
    Então deve chamar o proxy do fornecedor com o token do proxy
    E nenhum token de consentimento nem refresh token deve ser gravado

  # RN20
  Cenário: Dois workers não coletam o mesmo fluxo
    Dado duas instâncias fazendo claim ao mesmo tempo
    Quando há 100 fluxos vencidos
    Então cada fluxo deve ficar com uma só instância

  # RN20
  Cenário: O lease é renovado enquanto o worker trabalha
    Dado que um fluxo está sendo coletado há 3 minutos
    Então o lease dele deve continuar válido

  # RN21
  Cenário: Worker que cai devolve o fluxo
    Dado que a instância caiu com o fluxo em lease
    Quando passam 2 minutos
    Então outra instância deve poder pegar o fluxo
    E o update da instância antiga não deve valer

  # RN22
  Cenário: Uma transmissora lenta não segura as outras
    Dado que o Banco Lento demora 10 s por chamada
    Quando o Coletor trabalha
    Então os fluxos do Banco Estável devem seguir no ritmo normal

  # RN23
  Esquema do Cenário: Fluxo fora de ação sai da fila
    Dado que o fluxo está "<status>"
    Então ele não deve entrar no claim

    Exemplos:
      | status        |
      | bloqueado     |
      | em quarentena |
