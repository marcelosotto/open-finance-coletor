# language: pt
# Casos de uso: UC06 — ../casos-de-uso/README.md
# Regras (RNxx): ../regras-de-negocio.md
Funcionalidade: Paginar como manda a regra oficial
  Como instituição receptora
  Quero buscar todas as páginas sem gastar cota a mais
  Para enviar a consulta completa ao Validador MQD

  # RN40
  Cenário: O Coletor pede o máximo oficial
    Quando o Coletor chama "/transactions"
    Então a URL deve ter "page-size=1000"

  # RN40
  Cenário: A transmissora aplica um máximo menor
    Dado que o Banco Restritivo entrega no máximo 500 por página
    Quando o Coletor pagina
    Então deve aceitar páginas de 500

  # RN41
  Cenário: O next é seguido como veio
    Dado que a primeira página tem "links.next" com a "pagination-key" "k1"
    Quando o Coletor busca a página seguinte
    Então deve chamar exatamente a URL de "links.next"

  # RN41
  Cenário: Sem next a paginação termina
    Dado que a página 3 não tem "links.next"
    Então o Coletor não deve chamar mais páginas

  # RN42
  Cenário: Paginação longa é encerrada antes da chave vencer
    Dado que o teto de duração é 50 minutos
    Quando a paginação passa de 50 minutos
    Então o Coletor deve encerrá-la
    E a próxima coleta deve começar pela página 1

  # RN43
  Cenário: Chave recusada com 422 encerra sem repetir
    Dado que o Banco Restritivo responde 422 "PAGINATION_KEY_EXPIRED" na página 4
    Então a coleta deve terminar com o desfecho "paginacao_recusada"
    E a página não deve ser repetida
    E o evento "chamada.capturada" do 422 deve ser entregue

  # RN43
  Cenário: Chave expirada respondida como manda a regra oficial
    Dado que o Banco Estável responde 200 com uma chave nova para uma chave expirada
    Então o Coletor deve seguir a paginação normalmente

  # RN44
  Esquema do Cenário: Página com falha é repetida na mesma URL
    Dado que a página 2 responde <falha> nas <vezes> primeiras tentativas
    Então o Coletor deve <resultado>

    Exemplos:
      | falha   | vezes | resultado                                   |
      | 500     | 2     | seguir com a página 2 na terceira tentativa |
      | timeout | 4     | encerrar a paginação                        |

  # RN44
  Cenário: Repetição de página não reserva cota
    Dado que a página 2 foi repetida 2 vezes
    Então o consumo da cota deve continuar 1
    Mas o Coletor deve ter pedido uma ficha de TPM para cada repetição

  # RN44
  Cenário: 429 numa página seguinte espera e repete
    Dado que a página 3 responde 429 com "Retry-After" 5
    Então o Coletor deve esperar 5 s e repetir a página 3

  # RN45
  Cenário: Cada página sai assim que chega
    Dado uma paginação de 10 páginas da Indústria Aurora no Banco Lento
    Quando a página 1 chega
    Então o evento "resposta.capturada" da página 1 deve ir para o buffer antes de a página 2 ser pedida
    E os registros da página 1 devem ir para a base de transações

  # RN46
  Cenário: Paginação completa emite o resumo
    Dado uma paginação de 3 páginas com "meta.totalRecords" 2500
    Quando a última página chega
    Então deve sair um evento "paginacao.concluida" com 3 páginas, 2500 declarados, os registros recebidos e os identificadores de cada página

  # RN46
  Cenário: Endpoint sem total declarado
    Dado um endpoint cujo contrato não declara "meta.totalRecords"
    Quando a paginação termina
    Então o evento "paginacao.concluida" deve sair sem o total declarado

  # RN46
  Cenário: Paginação encerrada antes do fim não emite o resumo
    Dado que a paginação terminou com "paginacao_recusada"
    Então não deve sair evento "paginacao.concluida"
