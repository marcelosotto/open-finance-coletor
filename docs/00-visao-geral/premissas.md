# Premissas do Projeto

Premissas valem para **toda** a documentação e para todo o desenvolvimento. Qualquer exceção precisa estar escrita e justificada.

**Situação:** rascunho, pendente de aprovação.

<a id="aprovacao"></a>**Quem aprova:** o staff de engenharia aprova as premissas técnicas, os casos de uso e as ADRs. Conformidade e jurídico aprovam o que é regulatório e o tratamento de dado pessoal. A aprovação é por papel.

## <a id="pr01"></a>PR01 — O padrão é seguir as regras do Open Finance
Nomes de campos, códigos, status, eventos, limites, prazos e validações vêm da documentação pública e vigente do Open Finance Brasil e do Banco Central, nunca da POC nem de suposição. Toda regra derivada da regulação cita a fonte em [referências](referencias.md). A [ordem das fontes](referencias.md#ordem-das-fontes) resolve conflitos.

## <a id="pr02"></a>PR02 — O Coletor registra; não julga
O Coletor mede e envia o que trafegou, como trafegou. Ele não corrige, não valida a qualidade e não calcula métricas regulatórias: quem avalia é o Validador MQD e quem confere as métricas é o Validador PCM. Dado inválido também é enviado, porque é justamente o que os Validadores precisam ver.

## <a id="pr03"></a>PR03 — Desviar da regra oficial exige ADR
Quando o Coletor precisar se afastar da regra oficial, como coletar abaixo da cota para guardar reserva, isso é uma decisão explícita, registrada em ADR com o motivo. Sem ADR, vale a regra oficial.

## <a id="pr04"></a>PR04 — No caminho da chamada, com meta
O Coletor é o gateway de medição na frente do proxy do fornecedor ([ADR-010](../05-adr/ADR-010-gateway-de-medicao.md)). No caminho da chamada, ele só repassa, copia e enfileira, e acrescenta no máximo 10 ms no p99. O resto roda em segundo plano. Uma falha da medição nunca muda nem derruba a chamada repassada. Se um ingestor estiver fora, a chamada segue, e a perda é contada e alertada.

## <a id="pr05"></a>PR05 — O contrato de envio é a única interface
O Validador MQD e o Validador PCM só conhecem o [contrato de envio](../01-requisitos/contrato-de-envio.md). Nenhum módulo lê o armazenamento interno do Coletor. A base de transações é lida só pelo time de engenharia de Open Finance ([ADR-004](../05-adr/ADR-004-base-de-transacoes-para-engenharia.md)). Toda mudança entra primeiro no contrato, com versão.

## <a id="pr06"></a>PR06 — Privacidade por desenho
O documento do cliente nunca sai da biblioteca em claro: vira um pseudônimo, calculado com HMAC e a chave única da plataforma, igual nas duas pontas. O corpo vai só ao Validador MQD e só nas respostas que passam no filtro dele. O tratamento do corpo no log do ingestor depende do jurídico ([Q03](../07-gerenciamento/perguntas.md#q03)).

## <a id="pr07"></a>PR07 — A instituição chamada é quem diz o limite
A cota e o limite de tráfego seguem a tabela oficial de endpoints. O Coletor reage ao que a transmissora responde (429, 423, 529, `Retry-After`) e nunca tenta contornar um limite.

## <a id="pr08"></a>PR08 — Testes contra o Simulator
Em desenvolvimento e homologação, as transmissoras são as instituições do Simulator. A medição fica na biblioteca, nunca no Simulator. O Coletor roda em produção, com dado real, e não muda de código entre o Simulator e produção: troca só o endereço e as credenciais.
