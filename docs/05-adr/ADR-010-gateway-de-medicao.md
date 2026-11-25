# ADR-010: O Coletor como gateway de medição na frente do proxy do fornecedor

**Status:** Proposto. A decisão é do usuário, de 24/11/2026, e a ADR aguarda a aprovação do staff de engenharia e do time de segurança. Substitui em parte o [ADR-003](ADR-003-captura-por-biblioteca.md): a captura do lado `CLIENT` deixa de ser uma biblioteca nos sistemas.
**Data:** 2026-11-24

## Contexto
- Os sistemas da instituição não chamam os bancos diretamente. Eles chamam o **proxy do fornecedor de Open Finance** por um endereço único, no formato `{prefixo}/{consentId}/{rota do Open Finance}`, com o token em `Authorization`. O fornecedor descobre o banco pelo consentimento e repassa a chamada.
- O [ADR-003](ADR-003-captura-por-biblioteca.md) punha uma biblioteca dentro de cada sistema para medir as chamadas. Isso exige instalar e atualizar o pacote em cada sistema, e cada sistema teria de informar o banco e o cliente em cada chamada (o contexto da captura).
- O objetivo é medir num ponto único, do mesmo jeito para todos, e testar exatamente o proxy do fornecedor.

## Decisão
- **O Coletor é um gateway de medição.** Os sistemas da instituição passam a chamar o Coletor, no mesmo formato que chamam o proxy hoje. O Coletor repassa cada chamada ao proxy do fornecedor e devolve a resposta, medindo no meio.
- **Formato:** `{endereço do gateway}/{consentId}/{rota do Open Finance}`. O token vai em `Authorization` e é repassado ao proxy, sem ser guardado nem logado ([RN73](../01-requisitos/regras-de-negocio.md#rn73)).
- **Medição:** o mesmo pipeline que a spec 003 desenhava para a biblioteca (retirada de credenciais, identificação no catálogo, pseudônimo, filtro do MQD, montagem dos eventos e envio da spec 002) roda dentro do Coletor. No caminho da chamada, o gateway só repassa, copia e enfileira; o resto roda em segundo plano.
- **Banco e cliente pelo consentimento:** o `serverOrgId`, o `documentHash` e o `accountHash` saem do `consentId` da URL, por uma consulta ao registro de consentimentos do Coletor ([UC03](../01-requisitos/casos-de-uso/README.md#uc03), spec 004). O `clientOrgId` e o `clientSSId` são da própria instituição e ficam na configuração.
- **No ambiente local**, o Simulator faz o papel do proxy do fornecedor, com o mesmo formato. Trocar um pelo outro é trocar a URL configurada.
- **A coleta ativa** também passa pelo proxy do fornecedor (no local, pelo Simulator). O Coletor não precisa conhecer a URL, o certificado nem o cadastro de cada banco. O `links.next` de uma paginação aponta para o endereço do banco: o Coletor repassa ao proxy o mesmo caminho, a partir de `/open-banking/`, e a mesma consulta, sem mudar nada, como manda a [RN41](../01-requisitos/regras-de-negocio.md#rn41) (spec 005).
- **Meta de atraso:** o gateway acrescenta no máximo **10 ms no p99** da chamada ([RNF01](../01-requisitos/requisitos.md#rnf01)). Ele roda em várias instâncias, sem estado no caminho da chamada.
- **Buffer:** a medição do tráfego usa o buffer em memória da spec 002, para o caminho da chamada nunca esperar uma gravação. A queda de uma instância perde as medições que estavam no buffer, contadas como risco ([R14](../07-gerenciamento/riscos.md)).
- **Lado `SERVER`:** as chamadas que outras participantes fazem às APIs da instituição não passam pelo gateway. Elas ficam fora da primeira versão, porque o fornecedor já as reporta à PCM ([Q19](../07-gerenciamento/perguntas.md#q19)).

## Alternativas consideradas
- **Biblioteca nos sistemas ([ADR-003](ADR-003-captura-por-biblioteca.md)):** nunca fica no caminho da chamada e cobre o lado `SERVER`, mas precisa ser instalada e atualizada em cada sistema, e cada sistema teria de informar o contexto da captura.
- **Gateway com saída de emergência:** os sistemas chamariam o proxy direto se o Coletor não respondesse. Reduz o risco de derrubar o produto, mas as chamadas da emergência não seriam medidas, e a medição deixaria de ser completa.
- **Medir no próprio proxy do fornecedor:** o proxy é do fornecedor, e o Coletor não tem acesso a ele.

## Consequências
- **O Coletor fica no caminho crítico.** Se ele cair, ficar lento ou for atualizado sem cuidado, os produtos param ou ficam lentos. Isso exige alta disponibilidade (várias instâncias atrás de um balanceador), capacidade para o pico da instituição com folga ([RNF02](../01-requisitos/requisitos.md#rnf02)), atualização sem parada e a meta de atraso. O princípio IV da constituição muda (versão 2.0.0).
- **Os tokens passam pelo Coletor.** Ele nunca os guarda nem os loga, mas o time de segurança precisa avaliar esse trânsito.
- **Os sistemas quase não mudam:** trocam o endereço do proxy pelo do Coletor. Não instalam biblioteca nem passam contexto.
- **A captura depende do registro de consentimentos:** um consentimento desconhecido deixa o evento sem o banco, e o registro vai para o descarte como `contexto_incompleto` ([RN03a](../01-requisitos/regras-de-negocio.md#rn03a)).
- **A contagem de cota dos produtos fica simples:** as chamadas dos produtos passam pelo Coletor, que conta as respostas 2XX ele mesmo ([RN35](../01-requisitos/regras-de-negocio.md#rn35), spec 005).
- **O envelope da resposta do proxy** ainda precisa ser confirmado com o fornecedor ([Q18](../07-gerenciamento/perguntas.md#q18)). A primeira versão supõe que a resposta passa como o banco mandou.
- **Documentos a revisar** numa próxima passada, que ainda descrevem a biblioteca nos sistemas: [C1](../02-arquitetura/c4/C1-contexto.md), [C3](../02-arquitetura/c4/C3-componentes.md), as sequências de [captura](../03-design/sequencia/01-captura-de-chamada.md) e de [coleta](../03-design/sequencia/02-ciclo-de-coleta.md), a [estratégia de testes](../06-testes/estrategia-de-testes.md), o [termo de abertura](../00-visao-geral/termo-de-abertura.md), as [personas](../00-visao-geral/personas.md), o [confronto com a POC](../01-requisitos/confronto-com-a-poc.md) e a [API de operação](../01-requisitos/api-de-operacao.md). Onde eles divergirem desta ADR, vale esta ADR.
