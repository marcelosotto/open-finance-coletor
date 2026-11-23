# language: pt
# Casos de uso: UC10, UC12 — ../casos-de-uso/README.md
# Regras (RNxx): ../regras-de-negocio.md
Funcionalidade: Acompanhar a saúde da coleta e da entrega
  Como operador Open Finance
  Quero ver em um minuto se tudo está em dia
  Para agir antes de o atraso virar não conformidade

  # RN80
  Esquema do Cenário: Instância sem sinal de vida conta como parada
    Dado que a instância mandou o último sinal há <tempo>
    Então ela deve estar <situacao>

    Exemplos:
      | tempo  | situacao |
      | 30 s   | ativa    |
      | 3 min  | parada   |

  # RN80
  Cenário: Desligamento normal conta como parada
    Quando a instância é desligada de forma normal
    Então ela deve estar parada logo em seguida

  # RN81
  Cenário: A saúde mostra cada transmissora e o buffer
    Quando Otávio abre o menu Coletor no back-office comum
    Então deve ver, por transmissora, vencidos, o mais antigo, coletas da última hora, 429, 423, 529, taxa de erro, quarentena e bloqueados
    E deve ver o tamanho do buffer durável, a idade do evento mais antigo e os descartes por motivo e por sistema

  # RN82
  Esquema do Cenário: O semáforo segue os limites
    Dado <situacao>
    Então o semáforo deve ficar "<cor>"

    Exemplos:
      | situacao                                          | cor      |
      | nenhuma instância ativa                           | vermelho |
      | o Banco Lento com 2 h de atraso                   | vermelho |
      | um descarte na última hora                        | vermelho |
      | o Banco Instável com 20 min de atraso             | amarelo  |
      | taxa de erro de 7% na última hora                 | amarelo  |
      | todas as transmissoras em dia e sem descartes     | verde    |

  # RN82
  Cenário: O motivo nomeia o pior caso
    Dado que o Banco Lento tem 2 h de atraso e o Banco Instável tem 1 h 10 min
    Então o motivo deve citar o Banco Lento e mais 1 transmissora

  # RN83
  Cenário: Só uma instância grava a foto do minuto
    Dado 3 instâncias ativas
    Quando vira o minuto
    Então deve existir uma só foto daquele minuto

  # RN84
  Cenário: Mudança de configuração fica no histórico
    Quando Otávio muda a periodicidade do fluxo de faturas
    Então o histórico deve ter usuário, data, motivo, antes e depois
