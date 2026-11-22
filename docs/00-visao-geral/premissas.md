# Premissas do Projeto

Premissas valem para **toda** a documentação e para todo o desenvolvimento. Qualquer exceção precisa estar escrita e justificada.

**Situação:** rascunho, pendente de revisão.

## <a id="pr01"></a>PR01 — O padrão é seguir as regras do Open Finance
Nomes de campos, códigos, status, eventos, limites, prazos e validações vêm da documentação pública e vigente do Open Finance Brasil e do Banco Central, nunca da POC nem de suposição. Toda regra derivada da regulação cita a fonte em [referências](referencias.md). A [ordem das fontes](referencias.md#ordem-das-fontes) resolve conflitos.

## <a id="pr02"></a>PR02 — O Coletor registra; não julga
O Coletor guarda e entrega o que trafegou, como trafegou. Ele não corrige, não valida a qualidade e não calcula métricas regulatórias: quem avalia é o MQD e quem reporta é o PCM. Dado inválido também é entregue, porque é justamente o que os consumidores precisam ver.

## <a id="pr03"></a>PR03 — Desviar da regra oficial exige ADR
Quando o Coletor precisar se afastar da regra oficial, como coletar abaixo da cota para guardar reserva, isso é uma decisão explícita, registrada em ADR com o motivo. Sem ADR, vale a regra oficial.

## <a id="pr04"></a>PR04 — Nunca no caminho crítico
A captura de tráfego nunca atrasa nem derruba a chamada Open Finance que ela observa. Se o Coletor estiver fora, a chamada segue, e a perda é contada e alertada, nunca silenciosa.

## <a id="pr05"></a>PR05 — O contrato de saída é a única interface
MQD e PCM só conhecem o [contrato de saída](../01-requisitos/contrato-de-saida.md). Nenhum consumidor lê o armazenamento interno do Coletor. Toda mudança entra primeiro no contrato, com versão.

## <a id="pr06"></a>PR06 — Privacidade por desenho
O documento do cliente nunca sai do Coletor em claro: vira um pseudônimo, calculado com HMAC e uma chave de cofre, igual nas duas pontas. O tratamento do corpo das respostas, que tem dado pessoal, segue a decisão de [Q03](../07-gerenciamento/perguntas.md#q03).

## <a id="pr07"></a>PR07 — A instituição chamada é quem diz o limite
A cota e o limite de tráfego seguem a tabela oficial de endpoints. O Coletor reage ao que a transmissora responde (429, 423, 529, `Retry-After`) e nunca tenta contornar um limite.

## <a id="pr08"></a>PR08 — Testes contra o Simulator
Em desenvolvimento e homologação, as transmissoras são as instituições do Simulator. O Coletor não muda de código entre o Simulator e produção: troca só o endereço e as credenciais.
