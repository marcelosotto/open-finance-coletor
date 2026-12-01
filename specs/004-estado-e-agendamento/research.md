# Research: Estado e agendamento

**Spec**: [spec.md](spec.md) | **Plano**: [plan.md](plan.md)

Cada decisão traz o motivo e as alternativas. Nenhum ponto ficou como "NEEDS CLARIFICATION".

## R1. Onde fica cada parte

- **Decisão:**
  - **`Dominio`:** regras puras, sem banco nem relógio do sistema. Ficam aqui a versão mais nova, a leitura do objeto de consentimento, o plano de fluxos, a elegibilidade do claim e o próximo vencimento. Namespaces `OpenFinance.Coletor.Dominio.Consentimentos`, `.Fluxos` e `.Agendamento`.
  - **`Coleta`:** os serviços de segundo plano e as interfaces que eles usam: consumo de eventos, conferência, aplicação de Recursos, configuração de fluxos e agendador.
  - **`Infra`:** as implementações com MongoDB, Kafka e HTTP, e o registro de consentimentos do gateway lendo o MongoDB.
  - **`Host`:** liga tudo no papel `coleta`.
- **Motivo:** segue as fronteiras do C4 já testadas em `FronteirasTests`. O domínio continua 100% coberto por testes de unidade, e a `Captura` continua sem banco.
- **Alternativas:** tudo na `Coleta` foi descartado, porque misturaria regra com MongoDB e baixaria a cobertura do domínio. Um projeto novo também foi descartado: os projetos `Coleta` e `Dominio` já existem vazios para isso.

## R2. Cliente Kafka

- **Decisão:** `Confluent.Kafka` (2.x) na `Infra` e na ferramenta de eventos, e `Testcontainers.Redpanda` nos testes de integração.
- **Motivo:**
  - o Kafka está na constituição, mas o Coletor ainda não tinha cliente;
  - o `Confluent.Kafka` é o cliente oficial, mantido e compatível com o Redpanda;
  - o Testcontainers do Redpanda é o mesmo broker do compose.
- **Leitura:** `EnableAutoCommit=true` com `EnableAutoOffsetStore=false`. O offset só é guardado com `StoreOffset` depois da gravação no MongoDB (FR-001). Um evento que falha na gravação não avança o offset: o consumo tenta de novo com espera crescente e alerta.
- **Grupo:** `coletor-consentimentos`, configurável. Com várias instâncias, o Kafka divide as partições, e a chave `consentId` mantém a ordem de cada consentimento.
- **Alternativas:** um cliente HTTP do Redpanda (Pandaproxy) foi descartado, porque não existe no Kafka da plataforma. `KafkaFlow` e `MassTransit` foram descartados: são camadas a mais sem necessidade (princípio IX).

## R3. Versão mais nova sem corrida

- **Decisão:** gravação condicional por `consentId`. A atualização usa o filtro `{ _id, atualizadoEm: { $lt: novo } }`, com `upsert: true`.
  - Se o consentimento já existe com versão igual ou mais nova, o filtro não acha nada, e o upsert tenta inserir um `_id` repetido. O erro de chave duplicada vira "nada muda" (FR-003).
  - A comparação fica no MongoDB, então dois eventos simultâneos do mesmo consentimento nunca se sobrepõem.
- **Alternativas:** ler, comparar e gravar sem condição tem corrida entre instâncias. Uma transação também resolve, mas custa mais para o mesmo resultado.

## R4. Fluxos: um documento por recurso × fluxo

- **Decisão:**
  - **Identificador:** o `_id` é `transmissora:familia:resourceId:fluxo`, como no [modelo de dados](../../docs/04-dados/modelo-de-dados.md). O fluxo `recursos` usa `transmissora:recursos:consentId:recursos`.
  - **Criação:** por upsert com `$setOnInsert`, o que torna o fluxo único sem índice a mais (FR-014).
  - **O que o fluxo copia:** o estado do consentimento, a expiração e o status do recurso. Assim o claim decide só com o índice dos fluxos, sem juntar coleções.
  - **Mudança no consentimento:** um `updateMany` por `consentId` atualiza os fluxos dele. A revogação grava `estado: bloqueado` com o motivo.
- **Elegibilidade:** um fluxo entra no claim quando:
  - `estado = ativo`;
  - `consentimentoAutorizado = true`;
  - `recursoDisponivel = true`;
  - `expiraEm` está no futuro ou ausente;
  - `proximoVencimento <= agora`;
  - não há lease válido.

  A expiração entra no filtro do claim, por isso um consentimento vencido sai da fila sem esperar a conferência (US5, cenário 3).
- **Alternativas:** ler o consentimento a cada claim custaria uma consulta por fluxo. Um campo único `elegivel` esconderia o motivo de o fluxo estar fora da fila.

## R5. Claim atômico com teto

- **Decisão:** até N chamadas `findOneAndUpdate` em sequência, cada uma atômica:
  - **filtro:** o da elegibilidade com `transmissora`;
  - **ordem:** `proximoVencimento` ascendente;
  - **atualização:** `$set` com `leaseDono` e `leaseAte`, e `$inc` com `leaseNumero`.

  O claim para quando uma chamada volta vazia ou quando chega a N. O índice `{ transmissora: 1, proximoVencimento: 1 }` atende o filtro.
- **Motivo:** o MongoDB não tem um `updateMany` com limite. Cada `findOneAndUpdate` é atômico no documento, então dois claims simultâneos nunca pegam o mesmo fluxo (FR-016, SC-001). Com N = 50 por transmissora a cada ciclo, o custo é baixo.
- **Alternativas:**
  - marcar com `updateMany` e um token de claim pega fluxos demais, sem teto;
  - transações não trazem nada a mais aqui.

## R6. Lease, renovação e cerca

- **Decisão:**
  - **Lease:** `leaseDono` é a identificação da instância (host e processo, ou `Coletor:Instancia`), `leaseAte` é agora + 2 min, e `leaseNumero` cresce a cada claim.
  - **Renovação:** a cada 30 s, para todos os fluxos que a instância trabalha, com o filtro `{ _id, leaseDono, leaseNumero }`.
  - **Gravação do resultado:** usa o mesmo filtro, libera o lease (`leaseAte` nulo) e marca o `proximoVencimento`. Ela nunca muda o `estado`, então um bloqueio feito no meio continua valendo (FR-013).
  - **Recusa:** uma gravação com o filtro sem casamento é recusada e contada (FR-018).
- **Motivo:** o número de lease é a cerca contra a instância que voltou depois de perder o lease (RN21). Só `leaseDono` não basta, porque a mesma instância pode ter pegado o fluxo de novo.
- **Alternativas:** usar só `leaseAte` como cerca depende do relógio das instâncias.

## R7. Laços por transmissora

- **Decisão:**
  - **Supervisor:** a cada 30 s, faz um `distinct("transmissora")` nos fluxos ativos e abre um laço para cada transmissora nova, sem reiniciar (FR-015).
  - **Laço:** faz o claim, executa os fluxos pegos com concorrência limitada (padrão 4 por transmissora), renova os leases e grava os resultados. Sem fluxo vencido, espera 5 s.
  - **Execução:** chama `IExecucaoDeFluxo`. Sem implementação registrada, o agendador não sobe (FR-021). Os testes registram uma execução falsa.
- **Motivo:** um laço por transmissora isola a lenta (RN22, SC-005). A concorrência dentro do laço ainda não importa, porque a cota e o TPM entram na spec 005.
- **Alternativas:** um laço só com uma fila por transmissora foi descartado, porque teria o mesmo efeito com mais código. Um `Channel` por transmissora fica para a spec 005, se a carga pedir.
- **Revisão de 01/12/2026, laço contínuo:** o laço pegava até o teto por claim (50) e só pedia o claim seguinte quando todos terminavam. Com fluxos de dezenas de páginas misturados a fluxos de uma, as vagas ficavam paradas esperando o mais longo, e os fluxos pegos e ainda parados seguravam o lease. Numa massa grande, o banco usava cerca de 60% das vagas. Agora o laço mantém as vagas cheias: pede só as vagas livres, até o teto por claim, e pede de novo assim que uma execução termina. A renovação passa a valer para o laço inteiro. O `CicloAsync` (um claim executado até o fim) continua, usado pelos testes que conferem um ciclo isolado.

## R8. Conferência numa só instância

- **Decisão:**
  - **Trava:** a conferência pega a trava `conferencia-de-consentimentos` na coleção `travas`, com lease de 2 min renovado a cada 30 s, no mesmo padrão dos fluxos.
  - **Registro:** cada rodada vira um documento em `conferencias`, com `tipo` (`mudancas` ou `inteira`), `inicio`, `fim`, `resultado`, `atualizadoDesde`, `lidos`, `paginas` e `ausentes`.
  - **Marca de tempo:** o `atualizadoDesde` da rodada seguinte é o `inicio` da última rodada com `resultado = ok`, menos a folga (FR-005, FR-006).
  - **Agenda:** com a trava, a instância decide o que rodar:
    - lista inteira se a base estiver vazia, se a última inteira com sucesso for de antes das 03:00 de hoje (horário configurável), ou se houver pedido de leitura inteira pendente;
    - do que mudou se a última rodada com sucesso tiver mais de 1 hora;
    - nada, nos outros casos.

    A decisão é uma função pura do domínio.
  - **Troca de chave:** grava um pedido de leitura inteira em `travas` (FR-007), e a instância com a trava atende.
  - **Vencidos:** no fim de cada rodada com sucesso, um `updateMany` bloqueia, com o motivo `consentimento_vencido`, os fluxos `ativo` e `desligado` com `expiraEm` anterior ao início da rodada (FR-013).
  - **Sem filtro:** com `Coletor:Consentimentos:Conferencia:SemFiltro = true`, a rodada de hora em hora lê a lista inteira. É o caminho se a fonte real não aceitar `atualizadoDesde` ([Q20](../../docs/07-gerenciamento/perguntas.md#q20)).
  - **Ausência:** na lista inteira, os `consentId` ativos que não vieram são calculados pelo `conferidoEm` anterior ao início da rodada. Cada ausente é contado e logado com o `consentId`, sem mudar fluxo (FR-006).
- **Alternativas:** um `cron` externo foi descartado, porque o Coletor precisa rodar sozinho no `docker compose` (princípio VIII). Uma trava no Redis traria uma segunda fonte de estado para o mesmo fim.

## R9. Leitura da lista

- **Decisão:**
  - **Interface:** `IListaDeConsentimentos`, implementada por um `HttpClient` tipado que lê `Coletor:Consentimentos:Lista:Url`.
  - **Paginação:** a primeira página leva `tamanho` (padrão 500) e, na rodada do que mudou, `atualizadoDesde`. As seguintes seguem o `links.next` como veio; um `next` relativo vale a partir do endereço da lista.
  - **Falha:** um status diferente de 200 ou um JSON fora do contrato encerra a rodada com `resultado = falha`.
  - **Autenticação:** em produção, fica atrás de um `DelegatingHandler` que só entra quando a [Q20](../../docs/07-gerenciamento/perguntas.md#q20) responder.
- **Alternativas:** baixar todas as páginas e processar no fim foi descartado: com 600 mil consentimentos, isso estoura a memória. Cada página é gravada ao chegar.

## R10. Aplicar o resultado de Recursos e mudar a configuração

- **Decisão:**
  - **Plano de fluxos:** `PlanoDeFluxos.Calcular(consentimento, recursos, configuracao)` devolve os fluxos que devem existir. A aplicação faz upsert dos que faltam, atualiza `recursoDisponivel` dos existentes e passa a `recursoDisponivel = false` os que sumiram do resultado (FR-011). Nada é apagado.
  - **Recursos:** ficam no documento do consentimento (`recursos[]`), para a configuração nova achar os recursos já conhecidos.
  - **Configuração:** fica na seção `Coletor:Fluxos`, lida por `IOptionsMonitor`. A cada 30 s, o reconciliador compara a configuração com a última aplicada:
    - **fluxo desligado:** `updateMany` para `estado: desligado` nos fluxos `ativo` dele;
    - **fluxo ligado:** percorre os consentimentos com recursos da família e faz upsert, em lotes de 1.000. Começa no ciclo de 30 s e termina em até 10 min para 600 mil consentimentos (SC-007);
    - **fluxo `recursos`:** fica fora da configuração, porque existe sempre (FR-010);
    - **periodicidade mudada:** vale no próximo vencimento de cada fluxo.
- **Motivo:** a configuração pelo `IOptionsMonitor` já é o padrão do filtro do MQD (spec 003, R9). A API de operação com `ETag` é da spec 008.
- **Alternativas:** guardar a configuração no MongoDB já agora foi descartado: isso é da spec 008, com o histórico.

## R11. Registro de consentimentos do gateway

- **Decisão:**
  - **Implementação nova:** `RegistroDeConsentimentosMongo`, na `Infra`, que implementa `IRegistroDeConsentimentos` da `Captura` lendo `consentimentos` por `_id`. A projeção traz só `serverOrgId`, `endpointUriPrefix`, `documentHash`, `versaoDaChave` e as contas.
  - **Cache:** continua o `RegistroComCache` de 5 min.
  - **Composição:** no papel `gateway`, a opção `Coletor:Gateway:FonteDosConsentimentos` vale `base` por padrão, e o host registra o MongoDB. Com `arquivo`, vale o arquivo de teste da spec 003, que fica só para os testes dela.
- **Troca de chave:** o serviço `AvisoDaTrocaDaChave` confere a cada 30 s se a base tem pseudônimos de uma versão que não é a ativa, o que pega a troca sem reiniciar e a que vem com o processo novo, e pede a lista inteira. A gravação regrava a mesma versão do consentimento quando a versão da chave muda. Os documentos guardam a versão do pseudônimo. Até a leitura inteira terminar, o gateway devolve a versão antiga, que continua `so-busca` (RN77). O `RegistroComCache` já consulta de novo quando a versão muda.
- **Alternativas:** o gateway ler direto da fonte de consentimentos foi descartado: isso põe o sistema de consentimentos no caminho da medição.

## R12. Pseudônimo na chegada

- **Decisão:** o leitor de consentimentos chama o `Pseudonimizador` do projeto `Pseudonimo` antes de gravar. Ele recebe o objeto já lido e devolve o registro sem documento nem conta em claro. O JSON bruto não é guardado nem logado: o log do descarte traz só o `consentId` e o motivo.
- **Motivo:** o princípio VI e a RN71. O mesmo caminho serve ao evento e à lista.

## R13. Ferramenta de eventos e ambiente local

- **Decisão:**
  - **Ferramenta:** o comando `consentimentos publicar` na `Ferramentas`, que lê um arquivo JSON de eventos e publica no tópico com a chave `consentId`. O comando `consentimentos exemplo` gera eventos fictícios de Mariana, João e do Banco Lento.
  - **Compose:**
    - o Redpanda ganha o tópico `consentimentos`, criado por um serviço de uma vez só com `rpk topic create`;
    - o Simulator entra no perfil `simulator`, construído de `${COLETOR_SIMULATOR_DIR:-../open-finance-simulator}`, com o MongoDB e o Redis do compose em banco separado e o nome da receptora fictício;
    - o Coletor aponta a lista para `http://simulator:8081/admin/proxy/consentimentos`.
- **Testes:** os testes de integração e de aceitação não dependem do Simulator. Eles usam uma lista falsa em memória (`ListaFalsa`, em `tests/Compartilhado`), que segue o contrato com paginação, `links.next` relativo, `atualizadoDesde` e falha provocada. O Simulator fica no quickstart.
- **Motivo:** o CI não tem o repositório do Simulator, e a constituição não deixa teste pulado em silêncio (princípio VIII).

## R14. Métricas

- **Decisão:** um medidor `OpenFinance.Coletor.Coleta`, com os nomes no padrão `coletor.*` das specs 002 e 003:
  - `coletor.consentimentos.versoes{resultado, origem}`, em que `resultado` é `gravado`, `sem_mudanca` ou `evento_invalido`, e `origem` é `evento` ou `lista`;
  - `coletor.consentimentos.conferencia.duracao{tipo}` e `coletor.consentimentos.conferencia.falhas{tipo}`;
  - `coletor.consentimentos.ausentes` e `coletor.consentimentos.consumo.falhas`;
  - nas histórias seguintes: `coletor.consentimentos.por_estado`, `coletor.fluxos.vencidos{transmissora}`, `coletor.fluxos.claims{transmissora}`, `coletor.leases.renovados`, `coletor.leases.vencidos` e `coletor.gravacoes.recusadas`.

  Os alertas saem das métricas e dos logs com nome próprio, como nas specs 002 e 003. A tabela fica em `docs/08-operacao/README.md`.
- **Alternativas:** nenhuma: segue o padrão já usado.

## R15. Cenários Gherkin

- **Decisão:**
  - `agendamento-e-lease.feature` entra no projeto de aceitação.
  - Os cenários das regras RN10, RN13 a RN17 e RN19 ganham `@spec-005`, já filtrado no CI.
  - Os cenários de RN11, RN12, RN18, RN18a e RN20 a RN23 rodam contra o MongoDB do Testcontainers, com a lista falsa, o Redpanda do Testcontainers e uma execução falsa.
  - O cenário de RN22 usa uma execução que demora 10 s no Banco Lento, com o relógio real e um teto de 15 s.
