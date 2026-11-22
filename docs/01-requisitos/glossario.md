# Glossário

Relacionados: [regras de negócio](regras-de-negocio.md) · [modelo de domínio](../03-design/classes/modelo-de-dominio.md) · [contrato de saída](contrato-de-saida.md)

| Termo | Definição |
|---|---|
| **Coletor** | Este sistema. Produz os dados de tráfego Open Finance da instituição. |
| **Instituição** | A dona da plataforma. Nos exemplos, **Instituição A**. |
| **Transmissora** | Instituição que entrega os dados do cliente. |
| **Receptora** | Instituição que consome os dados do cliente. |
| **Papel** | Se a instituição foi `receptora` ou `transmissora` numa chamada. |
| **Contraparte** | A outra instituição da chamada, identificada pelo `organisationId` do Diretório. |
| **Captura de tráfego** | Registro passivo de uma chamada Open Finance que outro sistema fez ou recebeu. |
| **Adaptador** | Peça que captura a chamada onde ela acontece (biblioteca ou exportador do gateway) e a envia para a API de captura. |
| **Registro de captura** | O que o adaptador envia: uma chamada com seus dados brutos. |
| **Coleta ativa** | Chamadas que o próprio Coletor faz às transmissoras para buscar dados dos consentimentos. |
| **Fluxo** | Uma linha de coleta de um recurso: transações, faturas ou pagamentos. `/transactions` e `/transactions-current` são o mesmo fluxo. |
| **Data coberta** | Até que dia o fluxo já foi coletado com sucesso. |
| **Claim** | Pegar para si um lote de fluxos vencidos. |
| **Lease** | Posse temporária de um fluxo por uma instância, renovada enquanto ela trabalha. |
| **Quarentena** | Fluxo retirado da fila depois de falhas seguidas, até a reativação. |
| **Bloqueado** | Fluxo retirado da fila por consentimento ou recurso sem validade. |
| **Catálogo** | Endpoints, versões, famílias e classes, saídos das specs oficiais fixadas por commit. |
| **Template** | O caminho do endpoint na spec, com os parâmetros entre chaves. |
| **Evento** | A unidade do contrato de saída: `chamada.capturada`, `resposta.capturada` ou `paginacao.concluida`. |
| **Caixa de saída** | Armazenamento durável dos eventos ainda não aceitos pela ingestão. |
| **API de ingestão** | O endpoint único que recebe os eventos e os distribui para MQD e PCM ([ADR-001](../05-adr/ADR-001-entrega-por-api-de-ingestao.md)). |
| **Pseudônimo** | HMAC-SHA256 do documento do cliente, com chave de cofre versionada. |
| **MQD** | Motor de Qualidade de Dados: valida as respostas das APIs contra as regras do MQD oficial. |
| **PCM** | Plataforma de Coleta de Métricas: o reporte oficial das métricas de cada chamada. Aqui, o módulo que o prepara. |
| **TPM** | Transações por minuto: limite de tráfego por endpoint e origem. Resposta 429. |
| **TPS** | Transações por segundo: capacidade da transmissora. Resposta 529. |
| **Limite operacional** | Teto mensal por endpoint, objeto, cliente e receptora. Resposta 423. |
| **QCA** | Quantidade de consentimentos ativos entre receptora e transmissora. Define o TPM da alta frequência. |
| **Classe de frequência** | Alta, média-alta, média ou baixa. Define TPM, limite operacional e SLA. |
| **`pagination-key`** | Identificador da transmissora que faz as páginas seguintes não contarem na cota. Vale até 60 minutos. |
| **`x-fapi-interaction-id`** | Identificador de correlação da chamada, enviado pela receptora e devolvido pela transmissora. |
| **Simulator** | O módulo que simula as transmissoras em desenvolvimento e homologação. |
