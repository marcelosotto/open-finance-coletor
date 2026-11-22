# Termo de Abertura do Projeto

## Problema
Hoje, a instituição descobre uma não conformidade no Open Finance quando o Banco Central avisa, cerca de um mês depois. A não conformidade pode ser uma resposta fora do schema, uma métrica reportada errada, um limite estourado ou um endpoint lento. Nesse mês, o problema já se repetiu milhões de vezes, nas duas pontas: no que a instituição **recebe** das outras participantes e no que ela **entrega** a elas.

Falta um lugar que veja **tudo o que trafega** no Open Finance da instituição, com o detalhe que o Motor de Qualidade de Dados (MQD) e a Plataforma de Coleta de Métricas (PCM) precisam, a tempo de corrigir antes do regulador.

## Objetivo
Ser o **produtor único** dos dados de tráfego Open Finance da instituição. O Coletor:
- **captura** cada chamada Open Finance, nas duas pontas: quando a instituição é receptora e quando é transmissora;
- **coleta ativamente** os dados transacionais dos consentimentos vigentes, respeitando os limites oficiais;
- **entrega** esses dados num [contrato de saída](../01-requisitos/contrato-de-saida.md) versionado, consumido pelo **MQD** (a qualidade das respostas) e pelo **PCM** (as métricas de cada chamada).

O Coletor não julga a qualidade nem calcula as métricas regulatórias: ele registra com fidelidade e entrega ([PR02](premissas.md#pr02)).

## Plataforma
| Módulo | Papel | Relação com o Coletor |
|---|---|---|
| **Simulator** | Simula as instituições transmissoras nos ambientes de teste | Fonte de dados do Coletor em desenvolvimento e homologação |
| **Coletor** | Este projeto | Produtor |
| **MQD** | Valida as respostas contra as regras do MQD oficial | Consumidor de `resposta.capturada` e `paginacao.concluida` |
| **PCM** | Prepara e confere as métricas do PCM oficial | Consumidor de `chamada.capturada` |

## Stakeholders
| Papel | Descrição |
|---|---|
| Engenharia de plataforma | Desenha, constrói e opera o Coletor |
| Times do MQD e do PCM | Consomem o contrato de saída |
| Operação Open Finance | Acompanha a saúde da coleta, a fila e a quarentena |
| Conformidade e privacidade | Aprova o tratamento de dado pessoal, a retenção e a pseudonimização |
| Times que chamam ou expõem as APIs Open Finance | Integram a captura de tráfego nos seus sistemas ou gateways |
| Revisores | Negócio, conformidade e arquitetura, que aprovam as regras |

## Escopo inicial
- **Captura de tráfego** das chamadas Open Finance, como receptora e como transmissora, por adaptadores (biblioteca e exportador de gateway) que falam com uma única API de captura ([Q02](../07-gerenciamento/perguntas.md#q02)).
- **Coleta ativa** de transações, faturas e pagamentos, com agendamento, lease, cota mensal, limite de tráfego e paginação oficiais.
- **Catálogo de endpoints** a partir das specs oficiais, fixadas por commit, para identificar template, versão, família e classe de frequência.
- **Pseudonimização** do cliente com uma só função, comum às duas pontas.
- **Entrega** em lote para a API de ingestão, com idempotência, retry e backpressure ([ADR-001](../05-adr/ADR-001-entrega-por-api-de-ingestao.md)).
- **Saúde** da coleta: fila, atraso, erros, quarentena e reativação com auditoria.

## Fora de escopo
- **Validar a qualidade dos dados** (é o MQD) e **calcular ou enviar as métricas oficiais** (é o PCM).
- **Iniciação de pagamentos, Pix, portabilidade, Open Insurance e dados abertos** nesta versão.
- **Gerir consentimentos:** o Coletor lê os consentimentos de quem os gere ([Q06](../07-gerenciamento/perguntas.md#q06)).
- **Corrigir dados das transmissoras:** o Coletor guarda o que veio, como veio.

## Premissas e restrições
Ver [Premissas do projeto](premissas.md). As regras oficiais citadas foram lidas nas fontes listadas em [referências](referencias.md), e a interpretação ainda precisa de revisão humana.
