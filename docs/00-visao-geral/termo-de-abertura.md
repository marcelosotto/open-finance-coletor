# Termo de Abertura do Projeto

## Problema
Hoje, a instituição descobre uma não conformidade no Open Finance cerca de um mês depois. A não conformidade pode ser uma resposta fora do schema, uma métrica reportada errada, um limite estourado ou um endpoint lento. Nesse mês, o problema já se repetiu milhões de vezes, nas duas pontas:
- no que a instituição **recebe** das outras participantes;
- no que ela **entrega** a elas.

Falta medir **tudo o que trafega** no Open Finance da instituição, com o detalhe de que o Validador MQD e o Validador PCM precisam, a tempo de corrigir antes do regulador.

## Objetivo
Ser **quem captura e envia** os dados de tráfego Open Finance da instituição. O Coletor faz três coisas:
- **captura** cada chamada Open Finance, nas duas pontas, com uma biblioteca nos sistemas que chamam e nas APIs que respondem;
- **coleta ativamente** os dados transacionais dos consentimentos vigentes, respeitando os limites oficiais e a prioridade dos produtos na cota;
- **envia** esses dados, num [contrato de envio](../01-requisitos/contrato-de-envio.md) versionado, ao ingestor do **Validador MQD** (a qualidade das respostas) e ao do **Validador PCM** (as métricas de cada chamada).

O Coletor não julga a qualidade nem calcula as métricas regulatórias. Ele mede com fidelidade e envia ([PR02](premissas.md#pr02)).

## Plataforma
| Módulo | Papel | Relação com o Coletor |
|---|---|---|
| **Simulator** | Simula as instituições transmissoras nos ambientes de teste | É a transmissora do Coletor em desenvolvimento e homologação. Não mede nada |
| **Coletor** | Este projeto: biblioteca de captura e coleta ativa | Produtor |
| **Validador MQD** | Valida as respostas contra as regras do MQD oficial, só valida e avisa | Tem o próprio ingestor. Recebe `resposta.capturada` e `paginacao.concluida` |
| **Validador PCM** | Confere as métricas e compara a medição com o que o fornecedor de Open Finance reporta à PCM oficial | Tem o próprio ingestor. Recebe `chamada.capturada`, sem corpo |

Todos aparecem no back-office da plataforma, dentro do portal interno da instituição, cada um com o seu menu. As telas falam com um BFF único, que chama a API de cada módulo.

## Stakeholders
| Papel | Descrição |
|---|---|
| Engenharia de plataforma | Desenha, constrói e opera o Coletor |
| Times do Validador MQD e do Validador PCM | Recebem o contrato de envio |
| Time de engenharia de Open Finance | Analisa a base de transações |
| Operação Open Finance | Acompanha a saúde da coleta, a fila e a quarentena |
| Times que chamam ou expõem as APIs Open Finance | Instalam a biblioteca de captura nos seus sistemas |
| Staff de engenharia | Aprova as premissas técnicas, os casos de uso e as ADRs |
| Conformidade e jurídico | Aprovam o que é regulatório e o tratamento de dado pessoal: corpo, retenção e base de transações |

## Escopo inicial
- **Captura do tráfego**, como receptora e como transmissora, pela biblioteca de captura: handler no `CLIENT` e middleware no `SERVER` ([ADR-003](../05-adr/ADR-003-captura-por-biblioteca.md)).
- **Coleta ativa** das famílias configuradas, de transações, faturas, pagamentos dos contratos de crédito, eventos de câmbio e transações de investimento, com agendamento, lease, cota mensal, limite de tráfego e paginação oficiais.
- **Catálogo de endpoints** a partir das specs oficiais fixadas por commit, embutido na biblioteca.
- **Pseudonimização** do cliente com a chave única da plataforma, calculada só na biblioteca.
- **Envio** em lote a cada ingestor, com idempotência, retry e backpressure ([ADR-001](../05-adr/ADR-001-um-ingestor-por-modulo.md)).
- **Base de transações** da coleta ativa, só para análise da engenharia ([ADR-004](../05-adr/ADR-004-base-de-transacoes-para-engenharia.md)).
- **Saúde** da coleta: fila, atraso, erros, quarentena e reativação com auditoria, no menu Coletor do back-office.
- **Execução 100% local** com `docker compose` ([ADR-002](../05-adr/ADR-002-stack-e-execucao-local.md)).

## Fora de escopo
- **Validar a qualidade dos dados** (é o Validador MQD) e **conferir as métricas** (é o Validador PCM).
- **Enviar ao MQD oficial ou à PCM oficial:** o envio ao MQD oficial continua no sistema atual, e o reporte à PCM oficial é do fornecedor de Open Finance.
- **Distribuir a base de transações a produtos.**
- **Iniciação de pagamentos, Pix, portabilidade, Open Insurance e dados abertos** nesta versão.
- **Gerir consentimentos ou tokens:** o Coletor recebe os eventos do sistema de consentimentos e pede o token ao sistema que os guarda.
- **Corrigir dados das transmissoras:** o Coletor envia o que veio, como veio.

## Premissas e restrições
Ver [Premissas do projeto](premissas.md). As regras oficiais citadas foram lidas nas fontes listadas em [referências](referencias.md). A interpretação passa pela aprovação descrita em [premissas](premissas.md#aprovacao).
