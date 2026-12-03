# language: pt
# Casos de uso: UC08, UC10, UC16, UC17 — ../casos-de-uso/README.md
# Regras (RNxx): ../regras-de-negocio.md · API: ../api-de-operacao.md
Funcionalidade: Atender o BFF do back-office pela API de operação
  Como BFF do back-office
  Quero consultar e configurar o Coletor com regras previsíveis
  Para mostrar e mudar o Coletor no portal interno sem expor dado de cliente

  # RN85
  Cenário: Só o BFF e as ferramentas do Coletor entram
    Dado um pedido sem token de serviço
    Quando ele chama "GET /api/v1/saude"
    Então a resposta deve ser 401 em "application/problem+json"

  # RN85
  Cenário: A orquestração vê a saúde do processo sem autenticação
    Quando a orquestração chama "GET /saude/pronto"
    Então a resposta deve ser 200 se o MongoDB e o Redis respondem

  # RN86
  Cenário: Sem X-Correlation-Id, o Coletor gera um
    Dado um pedido do BFF sem "X-Correlation-Id"
    Quando ele chama "GET /api/v1/alertas"
    Então a resposta deve trazer um "X-Correlation-Id" novo

  # RN86
  Cenário: Escrita sem motivo é recusada
    Dado que o BFF manda "PUT /api/v1/configuracao/cota" sem "X-Motivo"
    Então a resposta deve ser 422 com o campo "X-Motivo" em "errors"

  # RN87
  Esquema do Cenário: A escrita exige a versão que foi aprovada
    Dado que a seção "cota" está com o ETag "7"
    Quando o BFF manda o "PUT" com <ifmatch>
    Então a resposta deve ser <status>

    Exemplos:
      | ifmatch               | status |
      | "If-Match" "7"        | 200    |
      | "If-Match" "6"        | 412    |
      | nenhum "If-Match"     | 428    |

  # RN34, RN87
  Cenário: O teto da coleta não passa da parada pelo total
    Quando o BFF manda "tetoDaColetaPct" 80 e "paradaPeloTotalPct" 70
    Então a resposta deve ser 422

  # RN87, RN84
  Cenário: A mudança fica no histórico com quem aprovou
    Dado que Helena propôs e Otávio aprovou o teto da coleta em 15%
    Quando o BFF aplica com "X-Usuario" "helena", "X-Aprovador" "otavio" e "X-Proposta-Id" "p-42"
    Então o histórico deve ter o antes 20, o depois 15, o motivo, "otavio" e "p-42"

  # RN34, RNF12
  Cenário: O teto novo vale para a coleta sem reiniciar
    Dado que o BFF baixou o teto da coleta para 15%
    Quando passam 30 s
    Então a coleta deve parar ao chegar em 15% da cota

  # RN88
  Cenário: A consulta por pseudônimo vem no corpo e não vai para log
    Dado o "documentHash" de Mariana nas versões 1 e 2 da chave
    Quando o BFF chama "POST /api/v1/consentimentos/consultas" com os dois
    Então a resposta deve trazer o consentimento de Mariana com o Banco Estável
    E nenhum log nem trace deve conter o "documentHash"

  # RN76, RN88
  Cenário: Busca pela conta
    Dado que o recurso da conta de Mariana tem o "accountHash" gravado
    Quando o BFF consulta por "accountHashes"
    Então a resposta deve trazer o consentimento, o recurso e o fluxo de transações

  # RN18
  Cenário: A rejeição vem com os nomes oficiais
    Dado que o consentimento de Mariana com o Banco Instável foi revogado pela cliente
    Quando o BFF consulta pelo "consentId"
    Então a resposta deve ter "status" "REJECTED" e "rejection" com "rejectedBy" "USER" e "reason.code" "CUSTOMER_MANUALLY_REVOKED"

  # UC16
  Cenário: Dois critérios na mesma consulta são recusados
    Quando o BFF manda "documentHashes" e "consentId" no mesmo pedido
    Então a resposta deve ser 422

  # RN55, RN87
  Cenário: Reativação responde por fluxo, sem If-Match
    Dado que o fluxo "f-1" está em quarentena e o fluxo "f-2" já voltou a "ativo"
    Quando o BFF reativa "f-1", "f-2" e "f-3" com motivo
    Então "f-1" deve voltar com "reativado"
    E "f-2" deve voltar com "nao_reativavel"
    E "f-3" deve voltar com "nao_encontrado"

  # RN94, spec 009
  Cenário: A lista traz os fluxos em todos os estados
    Dado fluxos "ativo", "desligado", "em_quarentena" e "bloqueado" do Banco Estável e do Banco Lento
    Quando o BFF lista "GET /api/v1/fluxos" sem "estado"
    Então a resposta deve trazer os fluxos nos quatro estados
    E o fluxo desligado deve vir com o "motivo" "fluxo_desligado"

  # RN94, spec 009
  Cenário: A lista filtra pelo estado ativo
    Dado fluxos "ativo", "desligado", "em_quarentena" e "bloqueado" do Banco Estável e do Banco Lento
    Quando o BFF lista "GET /api/v1/fluxos" com "estado" "ativo" e o Banco Lento
    Então a resposta deve trazer só os fluxos ativos do Banco Lento

  # RN94, spec 009
  Cenário: Estado desconhecido na lista é recusado
    Quando o BFF lista "GET /api/v1/fluxos" com "estado" "parado"
    Então a resposta deve ser 422 com o campo "estado" em "errors"

  # RN94, agenda da coleta
  Cenário: A agenda traz os atrasados pela próxima coleta, com a periodicidade
    Dado fluxos ativos do Banco Lento vencidos há 90 e há 10 minutos e um do Banco Estável que vence daqui a 1 hora
    Quando o BFF lista "GET /api/v1/fluxos" só com os atrasados e "ordem" "proximaColeta"
    Então a resposta deve trazer os dois fluxos do Banco Lento, o mais atrasado primeiro
    E cada fluxo deve vir com a "periodicidade" "P1D"

  # RN94, agenda da coleta
  Cenário: A lista filtra pelo consentimento e pelo recurso
    Dado fluxos "ativo", "desligado", "em_quarentena" e "bloqueado" do Banco Estável e do Banco Lento
    Quando o BFF lista "GET /api/v1/fluxos" com "consentId" "c-2" e "resourceId" "conta-mariana"
    Então a resposta deve trazer só os fluxos do consentimento "c-2"

  # Agenda da coleta
  Cenário: Ordem desconhecida na lista é recusada
    Quando o BFF lista "GET /api/v1/fluxos" com "ordem" "fluxoId"
    Então a resposta deve ser 422 com o campo "ordem" em "errors"

  # RN81, RN94, spec 009
  Cenário: O resumo por transmissora
    Dado que o Banco Estável está cadastrado e tem 3 fluxos ativos e 1 em quarentena
    E que o Banco Lento não está cadastrado e tem 2 fluxos ativos vencidos há 90 minutos e 1 bloqueado
    E que o Banco Alfa está cadastrado e desligado, sem fluxos
    Quando o BFF lê "GET /api/v1/fluxos/resumo"
    Então o Banco Estável deve vir com o nome cadastrado, 4 fluxos, 3 ativos, 1 em quarentena e nenhum vencido
    E o Banco Lento deve vir pelo "organisationId", ativo, com 3 fluxos, 2 vencidos, 1 bloqueado e 90 minutos de atraso
    E o Banco Alfa deve vir com "ativa" falso e todos os números em zero
    E os totais devem somar 7 fluxos e 2 vencidos

  # C-08
  Cenário: Cadastro repetido de transmissora
    Dado que o Banco Estável está cadastrado
    Quando o BFF cadastra de novo o mesmo "organisationId"
    Então a resposta deve ser 409

  # C-08
  Cenário: Transmissora desligada sai da coleta
    Dado que o Banco Lento tem fluxos vencidos
    Quando o BFF muda o Banco Lento para "ativa" falso
    Então nenhum fluxo do Banco Lento deve entrar no próximo claim

  # RN89
  Esquema do Cenário: A severidade vira o nível da plataforma
    Dado um alerta "<alerta>" de severidade <severidade>
    Quando o BFF lista "GET /api/v1/alertas"
    Então o alerta deve vir com "nivel" "<nivel>"

    Exemplos:
      | alerta                  | severidade | nivel       |
      | Nenhuma instância ativa | crítica    | vermelho    |
      | Atraso da coleta        | alta       | amarelo     |
      | Quarentena em massa     | média      | informativo |

  # RN89
  Cenário: Destino de alerta só por referência conhecida
    Quando o BFF manda na seção "destinos-de-alerta" o canal "canal-que-nao-existe"
    Então a resposta deve ser 422

  # RN74a
  Cenário: O gateway passa a usar o filtro novo
    Dado que o BFF mudou a seção "filtro-mqd"
    Quando passam 30 s
    Então o gateway deve usar o filtro novo, sem reiniciar

  # RN95, zoom dos erros
  Cenário: Os erros da coleta vêm por código e endpoint, em ordem de impacto
    Dado que na última hora o Banco Delta teve 140 coletas com 500 e 60 com sucesso nas transações da conta, e 30 com 202 em preparação nos recursos
    E 150 fluxos de transações do Banco Delta estão com o último desfecho 500
    Quando o BFF lê "GET /api/v1/erros" do Banco Delta
    Então o primeiro erro deve ser o 500 das transações da conta, com 140 ocorrências, 150 fluxos afetados e a regra "RN50"
    E o 202 em preparação deve vir sem contar falha, com a regra "RN46b"
    E os totais devem ter 230 coletas e 140 com falha

  # RN95, zoom dos erros
  Cenário: A evolução por hora marca o começo do problema
    Dado que na última hora o Banco Delta teve 140 coletas com 500 e 60 com sucesso nas transações da conta, e 30 com 202 em preparação nos recursos
    Quando o BFF lê "GET /api/v1/erros/evolucao" do 500 do Banco Delta em 3 horas
    Então a evolução deve ter 3 horas, com 140 ocorrências e 200 coletas na hora corrente
    E o começo do problema deve ser a hora corrente, ainda acontecendo

  # RN95, ADR-012
  Cenário: Com a base de transações desligada, o zoom dos erros não está disponível
    Quando o BFF lê "GET /api/v1/erros" do Banco Delta
    Então a resposta deve ser 503

  # RN95, zoom dos erros
  Cenário: Janela fora do limite nos erros é recusada
    Quando o BFF lê "GET /api/v1/erros" com "horas" "49"
    Então a resposta deve ser 422 com o campo "horas" em "errors"

  # RN95, zoom dos erros
  Cenário: A lista de fluxos filtra pelo último desfecho e pelo código
    Dado fluxos ativos do Banco Estável com o último desfecho "falha_transitoria", código "500" e 1 e 2 falhas seguidas, e outro com "sucesso"
    Quando o BFF lista "GET /api/v1/fluxos" com "codigo" "500" e "comFalha" "true"
    Então a resposta deve trazer só os dois fluxos com o código "500", com 4 e 3 falhas para a quarentena

  # RN95
  Cenário: A lista pela última falha traz a mais nova primeiro, em páginas
    Dado fluxos do Banco Estável com a última falha há 10 minutos, há 1 minuto e sem falha guardada
    Quando o BFF lista "GET /api/v1/fluxos" com "ordem" "ultimaFalha" de um em um
    Então as páginas devem trazer a falha de 1 minuto, a de 10 minutos e o fluxo sem falha, nessa ordem

  # RN96
  Cenário: A última falha traz a chamada que falhou
    Dado que o fluxo "f-500" do Banco Estável guardou a última falha com 500 e o envelope de erro
    Quando o BFF lê "GET /api/v1/fluxos/falha" do fluxo "f-500"
    Então a resposta deve trazer a URL, o status 500, o correlationId, o envelope de erro e a regra "RN50"

  # RN96, ADR-012
  Cenário: Com a base de transações desligada, a chamada que falhou não está disponível
    Dado fluxos do Banco Estável com a última falha há 10 minutos, há 1 minuto e sem falha guardada
    Quando o BFF lê "GET /api/v1/fluxos/falha" do fluxo "u-um"
    Então a resposta deve ser 503

  # RN96
  Cenário: A última falha de um fluxo que não existe
    Quando o BFF lê "GET /api/v1/fluxos/falha" do fluxo "nao-existe"
    Então a resposta deve ser 404
