# language: pt
# Casos de uso: UC01, UC13 — ../casos-de-uso/README.md
# Regras (RNxx): ../regras-de-negocio.md
Funcionalidade: Proteger o dado pessoal desde a captura
  Como analista de conformidade e privacidade
  Quero que nenhum documento de cliente nem credencial saia em claro
  Para tratar só o necessário para a finalidade

  # RN70
  Cenário: O dado é retido só pelo prazo definido
    Dado que o prazo de retenção definido passou
    Então o dado guardado pelo Coletor deve ter sido apagado

  # RN71
  Esquema do Cenário: O documento vira um pseudônimo igual nas duas pontas
    Dado o documento "<documento>" de "<cliente>"
    Quando ele aparece numa chamada <ponta>
    Então o evento deve trazer o HMAC-SHA256 do documento normalizado
    E nunca o documento em claro

    Exemplos:
      | cliente              | documento          | ponta                 |
      | Mariana Alves        | 900.123.456-78     | como receptora        |
      | Mariana Alves        | 90012345678        | como transmissora     |
      | Indústria Aurora Ltda | 12.ABC.345/01DE-35 | da coleta ativa       |

  # RN71
  Cenário: Formatação diferente dá o mesmo pseudônimo
    Dado os documentos "900.123.456-78" e "90012345678"
    Então os dois pseudônimos devem ser iguais

  # RN72
  Cenário: A troca da chave não reescreve o passado
    Dado que a chave do pseudônimo passou da versão 1 para a 2
    Então os eventos novos devem trazer a versão 2
    E os eventos já entregues devem continuar com a versão 1

  # RN73
  Esquema do Cenário: Credenciais nunca saem do processo
    Dado uma chamada com "<cabecalho>"
    Quando o adaptador monta o registro de captura
    Então o registro não deve ter "<cabecalho>"

    Exemplos:
      | cabecalho     |
      | Authorization |
      | Cookie        |
      | client_secret |
      | client_assertion |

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
    Quando o teste percorre todos os eventos, logs e tabelas do Coletor
    Então nenhum desses documentos deve aparecer em claro
