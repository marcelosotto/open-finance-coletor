# Glossário

Relacionados: [regras de negócio](regras-de-negocio.md) · [modelo de domínio](../03-design/classes/modelo-de-dominio.md) · [contrato de envio](contrato-de-envio.md)

| Termo | Definição |
|---|---|
| **Coletor** | Este sistema: o gateway de medição e a coleta ativa. Mede o tráfego Open Finance da instituição e o envia aos Validadores. |
| **Instituição** | A dona da plataforma. Nos exemplos, **Instituição A**. |
| **Transmissora** | Instituição que entrega os dados do cliente. |
| **Receptora** | Instituição que consome os dados do cliente. |
| **Papel** (`role`) | Papel da instituição numa chamada, nos termos da PCM oficial: `CLIENT` (receptora) ou `SERVER` (transmissora). |
| **Contraparte** | A outra instituição da chamada, identificada pelo `organisationId` do Diretório. |
| **Captura de tráfego** | Registro passivo de uma chamada Open Finance que outro sistema fez ou recebeu. |
| **Gateway de medição** | O ponto único por onde os sistemas da instituição chamam o Open Finance. Recebe a chamada no formato do proxy do fornecedor, repassa ao proxy, devolve a resposta e mede no meio ([ADR-010](../05-adr/ADR-010-gateway-de-medicao.md)). Substitui a biblioteca de captura do [ADR-003](../05-adr/ADR-003-captura-por-biblioteca.md). |
| **Proxy do fornecedor** | O endereço único do fornecedor de Open Finance por onde a instituição chega aos bancos. Recebe `{consentId}/{rota}` e descobre o banco pelo consentimento. No ambiente local, o Simulator faz esse papel. |
| **Registro de captura** | Os dados de uma chamada que o gateway copia antes de montar os eventos. |
| **Coleta ativa** | Chamadas que o próprio Coletor faz às transmissoras para buscar dados dos consentimentos. |
| **Fluxo** | Uma linha de coleta de um recurso: transações, faturas ou pagamentos. `/transactions` e `/transactions-current` são o mesmo fluxo. |
| **Data coberta** | Até que dia o fluxo já foi coletado com sucesso. |
| **Claim** | Pegar para si um lote de fluxos vencidos. |
| **Lease** | Posse temporária de um fluxo por uma instância, renovada enquanto ela trabalha. |
| **Quarentena** | Fluxo retirado da fila depois de falhas seguidas, até a reativação. |
| **Bloqueado** | Fluxo retirado da fila por consentimento ou recurso sem validade. |
| **Catálogo** | Endpoints, versões, famílias e classes, saídos das specs oficiais fixadas por commit. |
| **Template** | O caminho do endpoint na spec, com os parâmetros entre chaves. |
| **Família** | Conjunto de endpoints de um mesmo produto, como Contas, Cartão de Crédito ou Empréstimo. É a seção da [tabela oficial](../00-visao-geral/referencias.md#f02). |
| **Grupo** | Agrupamento das famílias no portal oficial: Consentimento, Recursos, Dados Cadastrais, Contas, Cartão de Crédito, Operações de Crédito (Empréstimo, Financiamento, Adiantamento a Depositantes e Direitos Creditórios Descontados), Investimentos (Renda Fixa Bancária, Renda Fixa Crédito, Renda Variável, Tesouro Direto e Fundos) e Câmbio. Vem do [catálogo](regras-de-negocio.md#rn90). |
| **Evento** | A unidade do contrato de envio: `chamada.capturada`, `resposta.capturada` ou `paginacao.concluida`. |
| **Buffer de envio** | Onde o evento espera o envio, com uma fila por destino: em memória nos sistemas da instituição, durável na coleta ativa. |
| **Ingestor** | A entrada de cada Validador. Recebe os lotes do Coletor ([ADR-001](../05-adr/ADR-001-um-ingestor-por-modulo.md)). |
| **Base de transações** | Registros das páginas da coleta ativa, com pseudônimo, só para análise do time de engenharia de Open Finance. |
| **Pseudônimo** | HMAC-SHA256 do documento do cliente, com a chave única da plataforma, guardada no cofre e versionada. |
| **Pseudônimo da conta** (`accountHash`) | HMAC-SHA256 da conta da família Contas, normalizada, com a mesma chave do pseudônimo do cliente ([RN76](regras-de-negocio.md#rn76)). |
| **Componente de pseudônimo** | Pacote do Coletor com a normalização, o HMAC e a leitura da chave. Usado pelo Coletor e pelo BFF ([ADR-009](../05-adr/ADR-009-componente-de-pseudonimo.md)). |
| **BFF do back-office** | A porta única das telas do back-office, no portal interno da instituição, para as APIs dos módulos. Chama a API de operação do Coletor ([API de operação](api-de-operacao.md)). |
| **MQD oficial** | Motor de Qualidade de Dados do Open Finance Brasil. |
| **Validador MQD** | Módulo da plataforma que valida as respostas contra as regras do MQD oficial. Só valida e avisa. |
| **PCM oficial** | Plataforma de Coleta de Métricas do Open Finance Brasil, que recebe o reporte de cada chamada. |
| **Validador PCM** | Módulo da plataforma que confere as métricas e compara a medição do Coletor com o que o fornecedor de Open Finance reporta. |
| **Fornecedor de Open Finance** | Opera o proxy por onde passam as chamadas da instituição e envia os reportes à PCM oficial. |
| **TPM** | Transações por minuto: limite de tráfego por endpoint e origem. Resposta 429. |
| **TPS** | Transações por segundo: capacidade da transmissora. Resposta 529. |
| **Limite operacional** | Teto mensal por endpoint, objeto, cliente e receptora. Resposta 423. |
| **QCA** | Quantidade de consentimentos ativos entre receptora e transmissora. Define o TPM da alta frequência. |
| **Classe de frequência** | Alta, média-alta, média ou baixa. Define TPM, limite operacional e SLA. |
| **`pagination-key`** | Identificador da transmissora que faz as páginas seguintes não contarem na cota. Vale até 60 minutos. |
| **`x-fapi-interaction-id`** | Identificador de correlação da chamada, enviado pela receptora e devolvido pela transmissora. |
| **Simulator** | O módulo que simula as transmissoras em desenvolvimento e homologação. |
