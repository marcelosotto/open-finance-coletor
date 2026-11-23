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
    Dado que a seção "cota" está com o ETag "v7"
    Quando o BFF manda o "PUT" com <ifmatch>
    Então a resposta deve ser <status>

    Exemplos:
      | ifmatch               | status |
      | "If-Match" "v7"       | 200    |
      | "If-Match" "v6"       | 412    |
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
    Quando o BFF reativa "f-1" e "f-2" com motivo
    Então "f-1" deve voltar com "reativado"
    E "f-2" deve voltar com "nao_estava_parado"

  # C-08
  Cenário: Referência de certificado que não existe no cofre
    Quando o BFF cadastra o Banco Novo com "referenciaDoCertificado" "cert-que-nao-existe"
    Então a resposta deve ser 422
    E o certificado nunca deve passar pela API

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

  # RN74a
  Cenário: A biblioteca recebe o filtro novo
    Dado que o filtro do MQD mudou na seção "filtro-mqd"
    Quando a biblioteca lê "GET /api/v1/biblioteca/configuracao" com o ETag antigo
    Então ela deve receber o filtro novo e passar a usá-lo em até 30 s

  # RN74a
  Cenário: Sem a API de operação, a biblioteca mantém o último filtro
    Dado que a API de operação está fora do ar
    Então a biblioteca deve continuar com o último filtro recebido
