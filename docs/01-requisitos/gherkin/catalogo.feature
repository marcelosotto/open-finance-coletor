# language: pt
# Casos de uso: UC01, UC02, UC11 — ../casos-de-uso/README.md
# Regras (RNxx): ../regras-de-negocio.md
Funcionalidade: Conhecer os endpoints Open Finance pelas specs oficiais fixadas
  Como biblioteca de captura e coleta ativa
  Quero identificar o endpoint oficial e a classe de cada chamada
  Para que o Validador PCM e o Validador MQD recebam o template oficial e nunca a URL com identificadores

  # RN90
  Cenário: O catálogo vem das specs fixadas por commit
    Dado que o arquivo de travamento aponta para o commit "7bdb9c1a6c4c265d7aabcdbc662f94c61718135e"
    E os hashes dos arquivos de spec conferem
    Quando o catálogo é carregado
    Então toda operação das specs fixadas deve estar no catálogo, com API, família, grupo, versão, método e template
    E nenhuma rota pode ter sido escrita à mão

  # RN90
  Cenário: O catálogo funciona sem rede
    Dado que o processo não tem acesso à rede
    Quando o catálogo embutido é carregado
    Então ele deve trazer as mesmas operações do commit fixado

  # RN90, UC11
  Cenário: Spec adulterada quebra o build
    Dado que o arquivo "contracts/expansion/snapshots/accounts-2.5.1.yaml" tem um SHA-256 diferente do registrado
    Quando o build confere as specs
    Então o build deve falhar nomeando "contracts/expansion/snapshots/accounts-2.5.1.yaml"

  # UC11
  Cenário: A troca de commit mostra o que mudou
    Dado um PR que troca o commit fixado e cujos hashes conferem
    Quando o CI compara os dois commits
    Então o relatório deve listar as operações novas, alteradas e removidas

  # RN04
  Esquema do Cenário: O endpoint é identificado pelo template da spec
    Dado uma chamada "<metodo>" para "<url>"
    Quando o Coletor identifica o endpoint
    Então o template deve ser "<template>"
    E a versão deve ser "<versao>"
    E a família deve ser "<familia>"

    Exemplos:
      | metodo | url                                                                              | template                                                             | versao | familia           |
      | GET    | https://srv.exemplo/open-banking/accounts/v2/accounts/abc-123/transactions?page=2 | /open-banking/accounts/v2/accounts/{accountId}/transactions          | v2     | Contas            |
      | GET    | https://srv.exemplo/gw/x/open-banking/accounts/v2/accounts/                      | /open-banking/accounts/v2/accounts                                   | v2     | Contas            |
      | GET    | https://srv.exemplo/open-banking/credit-cards-accounts/v2/accounts               | /open-banking/credit-cards-accounts/v2/accounts                      | v2     | Cartão de Crédito |
      | GET    | https://srv.exemplo/open-banking/accounts/v2/accounts/abc/transactions-current   | /open-banking/accounts/v2/accounts/{accountId}/transactions-current  | v2     | Contas            |

  # RN04
  Cenário: O caminho fixo vence o caminho com parâmetro
    Dado um catálogo com "/x/transactions-current" e "/x/{id}"
    Quando o Coletor identifica "/x/transactions-current"
    Então o template deve ser "/x/transactions-current"

  # RN04
  Esquema do Cenário: URL fora do catálogo é marcada como desconhecida
    Dado uma chamada "GET" para "<url>"
    Quando o Coletor identifica o endpoint
    Então o endpoint deve ser vazio e "unknownEndpoint" verdadeiro
    E nenhum erro deve ser lançado

    Exemplos:
      | url                                                 |
      | https://srv.exemplo/open-banking/accounts/v9/accounts |
      | https://srv.exemplo/qualquer/coisa                  |

  # RN91
  Cenário: O catálogo bate com a tabela oficial
    Dado o catálogo carregado
    Então classe, TPM, limite operacional e SLA de cada endpoint devem ser iguais aos da tabela oficial
    E o timeout comum deve ser de 15 segundos

  # RN91
  Cenário: Endpoint sem linha na tabela quebra o build
    Dado uma operação do catálogo sem linha na tabela oficial e fora da lista de exclusões
    Quando o CI roda
    Então o build deve falhar nomeando a operação

  # RN91
  Cenário: TPM que depende dos consentimentos ativos
    Dado um endpoint com TPM "Faixa QCA" na tabela oficial
    Quando o catálogo é consultado
    Então o endpoint deve vir marcado como dependente dos consentimentos ativos
