# Feature Specification: Carga de ponta a ponta com o Simulator

**Feature Branch**: `010-carga-de-ponta-a-ponta`

**Created**: 2026-11-28

**Status**: Draft

**Input**: User description: "Teste de carga alta, de ponta a ponta, entre o Coletor e o Simulator, com k6: ambiente de carga com o Simulator num mundo virtual grande e semente fixa, o gateway do Coletor apontando para o proxy do Simulator (/proxy/{consentId}/{rota}); script k6 batendo no gateway com volume alto; metas medidas de vazão, p99 acrescentado pelo gateway, TPM e cota respeitados e coleta acompanhando o volume, com um relatório dos números; roda por comando documentado no quickstart, fora do CI. Nome curto: carga-de-ponta-a-ponta"

**Origem em `docs/`**:
- **Estratégia de testes:** a linha "Carga" de [estrategia-de-testes.md](../../docs/06-testes/estrategia-de-testes.md) prevê k6 e "o Coletor contra o Simulator". Até aqui, as cargas mediam peças isoladas contra dublês: a coleta (spec 005, 600 mil consentimentos), o gateway contra o proxy falso (spec 003) e o envio (spec 002).
- **Requisitos medidos:** [RNF01](../../docs/01-requisitos/requisitos.md#rnf01) (até 10 ms a mais no p99), [RNF02](../../docs/01-requisitos/requisitos.md#rnf02) (volume), [RNF03](../../docs/01-requisitos/requisitos.md#rnf03) (99% dos eventos no ingestor em até 60 s), [RNF05](../../docs/01-requisitos/requisitos.md#rnf05) (perda visível) e [RNF06](../../docs/01-requisitos/requisitos.md#rnf06) (TPM e cota compartilhados).
- **Regras:** [RN30](../../docs/01-requisitos/regras-de-negocio.md#rn30) a [RN32](../../docs/01-requisitos/regras-de-negocio.md#rn32) (TPM), [RN35](../../docs/01-requisitos/regras-de-negocio.md#rn35) (os produtos gastam a mesma cota e vêm primeiro), [RN37](../../docs/01-requisitos/regras-de-negocio.md#rn37) (423) e [RN81](../../docs/01-requisitos/regras-de-negocio.md#rn81) (o que a saúde mostra).
- **Contratos:** [contrato de consentimentos](../../docs/01-requisitos/contrato-de-consentimentos.md) (evento no tópico `consentimentos`) e a [API de operação](../../openapi/coletor-operacao.yaml) (`GET /api/v1/saude`).
- **Dependências:** o gateway (spec 003), a base de consentimentos (spec 004), a coleta (spec 005), a saúde (spec 007) e a API de operação (spec 008). Do Simulator, o mundo virtual com semente e o formato `/proxy/{consentId}/{rota}`, usados só pelas APIs de administração (o repositório do Simulator é só leitura).

## Clarifications

### Session 2026-11-28

Resolvidas pela documentação e pelo que o Simulator já oferece, sem pergunta nova ao usuário:

- Q: Em que repositório fica a carga? → A: no do Coletor. Quem é medido é o Coletor; o Simulator entra como está, pelas APIs de administração. O roteiro fica em `tools/carga/`, ao lado das ferramentas de carga das specs 002 e 003.
- Q: Como os consentimentos do mundo virtual chegam ao Coletor? → A: pelo evento do contrato de consentimentos, no tópico `consentimentos`. A lista do Simulator (`/admin/proxy/consentimentos`) só traz a massa gravada, não o mundo virtual; já o item por `consentId` e o proxy atendem os dois. A preparação lê os `consentId` do mundo virtual, pega o objeto de cada um pelo item e publica os eventos, como o sistema de consentimentos faria.
- Q: Qual o volume-alvo? → A: a [RNF02](../../docs/01-requisitos/requisitos.md#rnf02) diz que o número de referência ainda não existe, e o ponto de partida é 20 mil chamadas por segundo, o pico da POC. Uma máquina de desenvolvimento com todo o ambiente em contêineres não chega perto disso. A carga é por **ritmo configurável**, e o padrão é 150 chamadas por segundo em cada caminho (direto e pelo gateway), durante 5 minutos. O padrão saiu da medida: nesta máquina, o Simulator atende umas 370 chamadas por segundo no total antes de enfileirar (p50 de 2 s a 500 por segundo em cada caminho), e acima disso o que se mede é a fila do Simulator, não o gateway. O relatório diz o ritmo pedido, o alcançado e se as metas passaram. Achar o teto da máquina é rodar de novo com um ritmo maior. O número de produção continua pendente ([R01](../../docs/07-gerenciamento/riscos.md)).
- Q: Como medir o p99 acrescentado pelo gateway? → A: como na spec 003: a mesma chamada, no mesmo ritmo e ao mesmo tempo, direto no proxy do Simulator e pelo gateway. O acréscimo é a diferença dos dois p99.
- Q: Contra que bancos a carga roda? → A: contra bancos fictícios de carga que a preparação cria no Simulator ("Banco Carga Norte" e "Banco Carga Sul"), com latência baixa e estável, sem erro sorteado, TPM e capacidade altos e o limite operacional mensal ligado como o oficial. Latência baixa deixa o p99 sensível aos 10 ms do gateway; TPM e capacidade altos evitam que o tráfego dos produtos, que é o volume da carga, seja cortado com 429 e 529 antes de medir o gateway. Os bancos do Simulator que já existem não mudam.
- Q: Como saber que o TPM foi respeitado, se o Simulator está com TPM alto? → A: pelo ritmo da própria coleta. O Coletor conta só o próprio consumo no TPM e usa 90% do teto oficial ([RN32](../../docs/01-requisitos/regras-de-negocio.md#rn32), [ADR-007](../../docs/05-adr/ADR-007-tpm-e-cota.md)). O ingestor falso do PCM passa a contar os eventos por origem, transmissora, endpoint e minuto cheio, e o relatório confere que nenhum minuto da origem `coleta` passou de 90% do TPM oficial do endpoint. As respostas 429 recebidas pela coleta aparecem no relatório como informação.
- Q: E a cota? → A: pela saúde do Coletor no fim: nenhuma resposta 423 na coleta, em nenhuma transmissora. O limite operacional do Simulator fica ligado, e o gateway soma as respostas 2XX dos produtos ao consumo ([RN35](../../docs/01-requisitos/regras-de-negocio.md#rn35)); zero 423 quer dizer que a coleta parou antes do limite, contando os produtos.
- Q: Os dois caminhos usam os mesmos consentimentos? → A: não. O caminho direto não passa pelo gateway, então o Coletor não veria esse consumo de cota. A lista se divide: metade vai para o gateway e para a base do Coletor; a outra metade vai só para o caminho direto e não entra na base. As rotas e os bancos são os mesmos nos dois.
- Q: O que é "a coleta acompanha o volume"? → A: durante a carga a coleta continua: cada transmissora com consentimentos tem coletas na última hora, nenhuma fica vermelha por atraso, e o envio não acumula (o evento mais antigo do buffer tem até 60 s, a [RNF03](../../docs/01-requisitos/requisitos.md#rnf03)).
- Q: Roda no CI? → A: não. Roda na máquina, por comando, quando alguém quer medir. O CI e os portões não mudam.
- Q: Muda alguma coisa no Coletor? → A: não no código do serviço. Muda o endereço do proxy do gateway, só no ambiente de carga, e entram dois comandos novos na ferramenta.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Subir o ambiente de carga com um mundo grande e repetível (Priority: P1) 🎯 MVP

Como engenharia, quero subir, com um comando, o Coletor e o Simulator com um mundo virtual grande e semente fixa, com o gateway passando pelo proxy do Simulator e os consentimentos já na base do Coletor, para medir sempre contra o mesmo mundo.

**Why this priority**: sem o ambiente, nenhuma medida existe. Sozinho, ele já prova que o gateway funciona com o Simulator no lugar do proxy falso.

**Independent Test**: depois da preparação, uma chamada pelo gateway com um `consentId` do mundo virtual volta com a resposta do banco simulado, e o ingestor do PCM recebe um `chamada.capturada` com o `serverOrgId` e o `documentHash` daquele cliente. Rodar a preparação de novo, com a mesma semente, dá a mesma lista de consentimentos.

**Acceptance Scenarios**:

1. **Given** o ambiente de carga no ar, **When** a preparação roda com total e semente, **Then** o Simulator fica com aquele mundo virtual, a base do Coletor recebe os consentimentos escolhidos e a lista deles fica gravada para a carga.
2. **Given** a mesma semente e o mesmo total, **When** a preparação roda de novo, **Then** a lista de consentimentos é a mesma, na mesma ordem.
3. **Given** um `consentId` da lista, **When** a chamada passa pelo gateway, **Then** a resposta é a do banco simulado, e a captura leva o contexto do consentimento, sem descarte `contexto_incompleto`.
4. **Given** o Simulator fora do ar, **When** a preparação roda, **Then** ela para com uma mensagem clara e não publica nada pela metade sem dizer quantos foram.

---

### User Story 2 - Bater no gateway com volume alto e medir (Priority: P1)

Como engenharia, quero gerar tráfego num ritmo escolhido, pelo gateway e direto no proxy ao mesmo tempo, com consentimentos variados do mundo virtual, para medir a vazão e o atraso que o gateway acrescenta.

**Why this priority**: é a medida principal pedida (RNF01 e RNF02 contra o Simulator de verdade).

**Independent Test**: com o ritmo padrão, a carga roda o tempo pedido e grava um resumo com chamadas, erros, ritmo alcançado e p50, p95 e p99 de cada caminho.

**Acceptance Scenarios**:

1. **Given** a lista de consentimentos, **When** a carga roda com ritmo e duração, **Then** cada caminho recebe o ritmo pedido, com consentimentos e rotas variados.
2. **When** a carga termina, **Then** o resumo traz, por caminho, chamadas, erros, ritmo alcançado e os percentis.
3. **Given** a máquina sem fôlego para o ritmo pedido, **Then** o resumo mostra o ritmo alcançado menor que o pedido e as chamadas que não saíram, em vez de esconder.

---

### User Story 3 - Relatório com as metas (Priority: P1)

Como engenharia, quero um relatório que junte o que a carga mediu com o que o Coletor viu na saúde, e diga meta por meta se passou, para decidir sem abrir painel nenhum.

**Why this priority**: sem o relatório, os números ficam espalhados e ninguém sabe se passou.

**Independent Test**: com um resumo da carga e duas leituras da saúde (antes e depois), o relatório sai em Markdown com uma tabela de metas (vazão, p99 acrescentado, erros, TPM, cota, coleta, envio e perda visível), cada uma com o valor, o limite e "passou" ou "não passou", e o comando termina com erro quando uma meta não passa.

**Acceptance Scenarios**:

1. **Given** o acréscimo no p99 de 6 ms, **Then** a linha "p99 acrescentado" mostra 6 ms, limite 10 ms, passou.
2. **Given** um minuto em que a coleta mandou ao Banco Carga Norte mais de 90% do TPM oficial de um endpoint, **Then** a linha "TPM respeitado" não passa e cita a transmissora, o endpoint e o minuto.
3. **Given** a saúde fora do ar no fim, **Then** o relatório sai com as metas da carga e marca as da saúde como "sem leitura", e o comando termina com erro.
4. **Given** o ritmo alcançado abaixo de 95% do pedido, **Then** a linha "vazão" não passa.

### Edge Cases

- Mundo virtual já definido com outra semente: a preparação troca, confirmando, e avisa que os ajustes do mundo antigo se perdem.
- Consentimento do mundo virtual que não está `AUTHORISED`: entra na base como veio; a carga usa só os autorizados.
- O Coletor recebe o mesmo evento duas vezes (preparação repetida): vale a versão mais nova, sem fluxo em dobro ([RN18a](../../docs/01-requisitos/regras-de-negocio.md#rn18a)).
- Rota que o consentimento não permite: a resposta do banco (403) conta como resposta, não como erro da carga; o erro da carga é a falha de rede, o 5XX e o timeout.
- A carga roda junto com outro ambiente na máquina: as portas do ambiente de carga são próprias e podem ser trocadas por variável.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: O ambiente de carga MUST subir o Coletor (papéis `gateway`, `coleta` e `operacao`), o Simulator, os ingestores falsos e as bases com um comando, com o gateway apontando para o proxy do Simulator no formato `/proxy/{consentId}/{rota}`.
- **FR-002**: A preparação MUST criar, se faltarem, os bancos fictícios de carga no Simulator e ajustar neles latência baixa, nenhum erro sorteado, TPM e capacidade altos e o limite operacional ligado, e MUST definir o mundo virtual com o total e a semente pedidos, só nesses bancos, pelas APIs de administração.
- **FR-003**: A preparação MUST escolher os primeiros N consentimentos do mundo virtual, ler o objeto de cada um no formato do contrato de consentimentos e dividir os autorizados em dois grupos alternados: o do gateway, publicado como um evento `consentimento.criado` por consentimento no tópico `consentimentos`, e o direto, que não vai ao Coletor.
- **FR-004**: A preparação MUST gravar as duas listas, na ordem do mundo virtual, para a carga usar.
- **FR-004a**: O ingestor falso MUST contar os eventos aceitos por origem, transmissora, endpoint e minuto cheio, e mostrar a contagem numa rota própria, sem guardar dado de cliente na contagem.
- **FR-005**: Com a mesma semente e o mesmo total, a preparação MUST produzir a mesma lista.
- **FR-006**: A carga MUST mandar o mesmo ritmo, ao mesmo tempo, direto no proxy do Simulator (com a lista direta) e pelo gateway (com a lista do gateway), escolhendo consentimento e rota de forma variada, com ritmo e duração configuráveis (padrão 150 por segundo em cada caminho, 5 minutos).
- **FR-007**: A carga MUST gravar um resumo legível por máquina com, por caminho: chamadas, erros (rede, 5XX e timeout), ritmo pedido e alcançado, chamadas que não saíram e os percentis p50, p95 e p99.
- **FR-008**: O relatório MUST juntar o resumo da carga com a saúde do Coletor lida antes e depois da carga pela API de operação.
- **FR-009**: O relatório MUST avaliar estas metas, cada uma com valor, limite e resultado:
  - vazão: ritmo alcançado pelo gateway de pelo menos 95% do pedido;
  - p99 acrescentado pelo gateway até 10 ms ([RNF01](../../docs/01-requisitos/requisitos.md#rnf01));
  - o gateway não acrescenta erro: a taxa de erro pelo gateway fica até 0,5 ponto percentual acima da taxa direta;
  - TPM: nenhum minuto cheio da coleta passa de 90% do TPM oficial, por transmissora × endpoint, contado no ingestor do PCM;
  - cota: nenhuma resposta 423 na coleta, em nenhuma transmissora;
  - coleta acompanha: toda transmissora com consentimentos tem coletas na última hora, e nenhuma está vermelha;
  - envio em dia: o evento mais antigo do buffer tem até 60 s ([RNF03](../../docs/01-requisitos/requisitos.md#rnf03));
  - perda visível: as chamadas capturadas mais os descartes contados cobrem as chamadas feitas pelo gateway ([RNF05](../../docs/01-requisitos/requisitos.md#rnf05)).
- **FR-010**: O relatório MUST sair em Markdown, com a data, a semente, o total do mundo, o número de consentimentos, o ritmo e a duração, e o comando MUST terminar com erro quando alguma meta não passa ou não tem leitura.
- **FR-011**: O roteiro MUST estar no quickstart desta spec e rodar fora do CI; os portões e o CI não mudam.
- **FR-012**: Nada do ambiente de carga MUST usar dado real: só o mundo virtual, identificadores e chaves fictícios do ambiente local.

### Key Entities

- **Mundo de carga**: os bancos de carga, o total e a semente do mundo virtual, e quantos consentimentos foram para cada caminho.
- **Contagem por minuto**: no ingestor falso, eventos por origem, transmissora, endpoint e minuto cheio.
- **Lista de consentimentos da carga**: os `consentId` autorizados, na ordem do mundo virtual, com o banco de cada um.
- **Resumo da carga**: por caminho (direto e gateway), as contagens, o ritmo e os percentis.
- **Leitura da saúde**: a saúde do Coletor antes e depois, como a API de operação devolve.
- **Relatório**: a tabela de metas com valor, limite e resultado, mais o contexto da rodada.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Do ambiente parado ao relatório pronto, a engenharia roda no máximo 4 comandos, todos no quickstart.
- **SC-002**: Duas preparações com a mesma semente e o mesmo total produzem listas iguais, item por item.
- **SC-003**: No ritmo padrão, o relatório mostra o acréscimo do gateway no p99 e diz se fica em até 10 ms.
- **SC-004**: Toda meta do relatório tem valor, limite e resultado; nenhuma fica em branco.
- **SC-005**: Uma meta que não passa faz o comando terminar com erro, para a carga poder entrar num roteiro automático depois.

## Assumptions

- A máquina de desenvolvimento não alcança a referência de 20 mil por segundo da [RNF02](../../docs/01-requisitos/requisitos.md#rnf02); o padrão de 150 por segundo em cada caminho mede o desenho, não a capacidade de produção. O teto local é o do Simulator, não o do Coletor. O número de produção segue pendente ([R01](../../docs/07-gerenciamento/riscos.md)).
- O gerador de carga é o k6, como prevê a estratégia de testes, rodando num contêiner na mesma rede do compose; não precisa instalar nada na máquina.
- O mundo virtual padrão tem 1 milhão de clientes e semente 42; a preparação leva 20 mil consentimentos ao Coletor. Os dois números são opções.
- As rotas da carga são as de leitura de Contas e de Recursos, que o mundo virtual atende e que entram no catálogo.
- O Simulator não muda de código: a preparação usa só as APIs de administração de instituições (criar e ajustar os bancos de carga), do mundo virtual (`PUT /admin/massa/mundo-virtual` e `GET /admin/massa/mundo-virtual/itens`) e o item `GET /admin/proxy/consentimentos/{consentId}`.
- A contagem por minuto vem do ingestor falso, que só existe no ambiente local; em produção, o mesmo número sai das métricas do Coletor.
- A saúde lê a última hora; o relatório lê antes e depois para separar o que veio da carga.
