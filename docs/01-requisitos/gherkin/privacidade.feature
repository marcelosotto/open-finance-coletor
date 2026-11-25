# language: pt
# Casos de uso: UC01, UC13, UC16 — ../casos-de-uso/README.md
# Regras (RNxx): ../regras-de-negocio.md
Funcionalidade: Proteger o dado pessoal desde a captura
  Como analista de conformidade e privacidade
  Quero que nenhum documento de cliente nem credencial saia em claro
  Para tratar só o necessário para a finalidade

  # RN70
  Cenário: O produtor não guarda o evento depois do aceite
    Dado que o ingestor aceitou um evento da coleta ativa
    Então o evento não deve estar mais no buffer durável

  # RN47, RN70. Depende da base de transações: entra com a spec 005.
  @spec-005
  Cenário: A base de transações respeita a retenção
    Dado que o prazo de retenção da base de transações passou para um mês
    Então a partição daquele mês deve ter sido apagada

  # RN71
  Esquema do Cenário: O documento vira um pseudônimo igual em todo caminho
    Dado o documento "<documento>" de "<cliente>" no consentimento
    Quando sai o evento de uma chamada <caminho>
    Então o evento deve trazer o HMAC-SHA256 do documento normalizado
    E nunca o documento em claro

    Exemplos:
      | cliente               | documento          | caminho                    |
      | Mariana Alves         | 900.123.456-78     | de um app pelo gateway     |
      | Mariana Alves         | 90012345678        | de outro sistema pelo gateway |
      | Indústria Aurora Ltda | 12.ABC.345/01DE-35 | da coleta ativa            |

  # RN71
  Cenário: Formatação diferente dá o mesmo pseudônimo
    Dado os documentos "900.123.456-78" e "90012345678"
    Então os dois pseudônimos devem ser iguais

  # RN76
  Esquema do Cenário: A conta vira um pseudônimo com a mesma chave
    Dado a conta de Mariana no Banco Estável com compeCode "<compe>", branchCode "<agencia>", number "<numero>" e checkDigit "<digito>"
    Quando o Coletor calcula o "accountHash"
    Então ele deve ser o HMAC-SHA256 de "<texto>"
    E o evento nunca deve trazer a conta em claro

    Exemplos:
      | compe | agencia | numero     | digito | texto                        |
      | 001   | 6272    | 0094088392 | 4      | conta\|001\|6272\|94088392\|4 |
      | 001   | 6272    | 94088392   | 4      | conta\|001\|6272\|94088392\|4 |
      | 341   |         | 12345678   | x      | conta\|341\|\|12345678\|X     |

  # RN76
  Cenário: Conta e documento nunca dão o mesmo pseudônimo
    Dado o documento "90012345678" e uma conta com os mesmos dígitos
    Então o "documentHash" e o "accountHash" devem ser diferentes

  # RN76
  Cenário: Sem conhecer a conta, o campo fica vazio
    Dado que o gateway acabou de subir
    Quando o produto chama "/accounts/v2/accounts/{accountId}/balances" sem ter listado as contas
    Então o evento "chamada.capturada" deve sair com "accountHash" vazio

  # RN76
  Cenário: A lista de contas ensina o gateway
    Dado que o produto recebeu 200 em "/accounts/v2/accounts" com a conta "acc-1" de Mariana
    Quando o produto chama "/accounts/v2/accounts/acc-1/transactions"
    Então o evento deve trazer o "accountHash" da conta "acc-1"

  # RN77
  Cenário: A versão antiga continua valendo na busca
    Dado que a chave passou da versão 1 para a 2, e a versão 1 ficou "so-busca"
    Quando o componente de pseudônimo lista as versões válidas
    Então a lista deve ter a versão 2 "ativa" e a versão 1 "so-busca"
    E o Coletor deve calcular os eventos novos só com a versão 2

  # RN72
  Cenário: A troca da chave não reescreve o passado
    Dado que a chave do pseudônimo passou da versão 1 para a 2
    Então os eventos novos devem trazer a versão 2
    E os eventos já enviados devem continuar com a versão 1

  # RN71
  Cenário: No ambiente local a chave é falsa
    Dado que o Coletor roda com docker compose
    Então o Coletor deve usar a chave falsa e fixa do ambiente local
    E nunca a chave do cofre de produção

  # RN73
  Esquema do Cenário: Credenciais nunca saem do processo
    Dado uma chamada com "<cabecalho>"
    Quando o Coletor monta os eventos
    Então o registro não deve ter "<cabecalho>"

    Exemplos:
      | cabecalho     |
      | Authorization |
      | Cookie        |
      | client_secret |
      | client_assertion |

  # RN74
  Esquema do Cenário: O corpo vai só ao Validador MQD, pelo filtro
    Dado uma chamada <chamada>
    Então o Validador PCM deve receber "chamada.capturada" sem corpo
    E o Validador MQD deve receber <mqd>

    Exemplos:
      | chamada                               | mqd                              |
      | GET 200 com corpo, endpoint conhecido | "resposta.capturada" com o corpo |
      | POST 201 com corpo                    | nada                             |
      | GET 404                               | nada                             |
      | GET 200 em URL fora do catálogo       | nada                             |

  # RN74
  Cenário: Corpo grande demais não é enviado
    Dado que o tamanho máximo do corpo é 2 MB
    Quando chega uma resposta 200 de 3 MB
    Então o evento "resposta.capturada" deve sair sem o corpo, com o motivo "corpo_grande_demais"

  # RN75
  Cenário: Identificadores técnicos saem no evento
    Quando o Coletor emite um evento de uma chamada de dados
    Então ele deve trazer "consentId" e "resourceId"

  # RNF08
  Cenário: Nenhuma saída tem documento em claro
    Dado um conjunto de chamadas com CPFs e CNPJs conhecidos
    Quando o teste percorre todos os eventos, logs, o buffer durável e a base de transações
    Então nenhum desses documentos deve aparecer em claro
