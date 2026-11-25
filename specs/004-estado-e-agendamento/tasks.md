---

description: "Lista de tarefas da spec 004: estado e agendamento"
---

# Tasks: Estado e agendamento

**Input**: os documentos em `specs/004-estado-e-agendamento/`: [plan.md](plan.md), [spec.md](spec.md), [research.md](research.md), [data-model.md](data-model.md), [contracts/](contracts/) e [quickstart.md](quickstart.md).

**Tests**: obrigatórios (princípio VII), com 100% de cobertura no domínio e 80% no total. Os cenários de [agendamento-e-lease.feature](../../docs/01-requisitos/gherkin/agendamento-e-lease.feature) rodam no CI, exceto os marcados `@spec-005`. Em cada história, os testes vêm antes do código e falham antes dele.

**Organization**: as tarefas estão agrupadas por história, para cada uma ser implementada e testada sozinha.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: pode rodar em paralelo (arquivos diferentes, sem dependência aberta).
- **[Story]**: a história da [spec](spec.md): US1 a US5.
- Caminhos relativos à raiz do repositório.

## Regras que valem para todas as tarefas

- **Anonimato (princípio X):** nada de nome real de instituição nem do fornecedor de Open Finance. Os bancos são fictícios (Banco Estável, Banco Lento), os clientes também (Mariana, João, Carla), e as URLs usam `srv.exemplo` ou `bancoestavel.exemplo`.
- **Tempo:** hora e espera só por `TimeProvider`. Nos testes de unidade, `FakeTimeProvider`. Os testes de integração usam o relógio real só onde a meta é de tempo (SC-002, SC-005), com folga.
- **Cobertura de 100% no domínio:** os laços do domínio usam índice, e o código gerado leva `[ExcludeFromCodeCoverage]`, como nas specs 002 e 003.
- **Privacidade:** nenhum documento, conta ou JSON bruto de consentimento em log, trace, exceção ou MongoDB. O log de descarte traz só o `consentId` e o motivo.
- **Visibilidade:** tipos `internal` por padrão. A fronteira pública é a de [contracts/](contracts/).
- **MongoDB:** toda gravação com `writeConcern: majority`.

---

## Phase 1: Setup (Shared Infrastructure)

- [X] T001 Acrescentar `Confluent.Kafka` e `Testcontainers.Redpanda` a `Directory.Packages.props`. Referenciar `Confluent.Kafka` em `src/OpenFinance.Coletor.Infra/OpenFinance.Coletor.Infra.csproj` e em `tools/OpenFinance.Coletor.Ferramentas/OpenFinance.Coletor.Ferramentas.csproj`, e `Testcontainers.Redpanda` em `tests/OpenFinance.Coletor.Testes.Integracao` e `tests/OpenFinance.Coletor.Testes.Aceitacao` ([R2](research.md#r2-cliente-kafka))
- [X] T002 [P] Referências de projeto ([R1](research.md#r1-onde-fica-cada-parte)):
  - `src/OpenFinance.Coletor.Coleta/OpenFinance.Coletor.Coleta.csproj` ganha `Microsoft.Extensions.Hosting.Abstractions`, `Microsoft.Extensions.Options` e `System.Diagnostics.DiagnosticSource`, sem MongoDB nem Kafka;
  - `src/OpenFinance.Coletor.Infra/OpenFinance.Coletor.Infra.csproj` passa a referenciar `Coleta` e `Pseudonimo`;
  - `src/OpenFinance.Coletor.Host/OpenFinance.Coletor.Host.csproj` passa a referenciar `Coleta`.
- [X] T003 [P] Ligar `docs/01-requisitos/gherkin/agendamento-e-lease.feature` em `tests/OpenFinance.Coletor.Testes.Aceitacao/OpenFinance.Coletor.Testes.Aceitacao.csproj` (`Link="Features\agendamento-e-lease.feature"`). Os projetos de teste de unidade, de integração e de aceitação passam a referenciar `Coleta`
- [X] T004 [P] Em `docker-compose.yml`:
  - um serviço `topico-consentimentos`, de uma vez só, com `rpk topic create consentimentos -p 3` contra o `redpanda`;
  - um serviço `simulator`, no perfil `simulator`, com `build.context: ${COLETOR_SIMULATOR_DIR:-../open-finance-simulator}`, o MongoDB e o Redis do compose em banco próprio e a variável da receptora padrão com o nome fictício `Instituicao A`;
  - no serviço `coletor`: `Coletor__Kafka__Servidores=redpanda:9092`, `Coletor__Consentimentos__Lista__Url=http://simulator:8081/admin/proxy/consentimentos` e a dependência de `topico-consentimentos`.

  O cabeçalho do arquivo ganha a explicação do perfil `simulator` ([R13](research.md#r13-ferramenta-de-eventos-e-ambiente-local)).
- [X] T005 Nenhum cenário usa mais `@spec-004`. Tirar o gancho `BeforeScenario("spec-004")` de `tests/OpenFinance.Coletor.Testes.Aceitacao/Passos/ContextoDoEnvio.cs` e a tag `spec-004` da lista de tags adiadas no `.github/workflows/ci.yml`
- [X] T006 Conferir `dotnet build OpenFinance.Coletor.slnx -warnaserror` sem aviso

**Checkpoint**: a solução compila com as dependências novas.

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: o objeto de consentimento, as interfaces da coleta, as coleções, a lista falsa e a execução falsa, que todas as histórias usam.

**⚠️ CRITICAL**: nenhuma história começa antes desta fase.

- [X] T007 [P] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Dominio/Consentimentos/LeituraDoConsentimentoTests.cs`:
  - o objeto do contrato completo é lido;
  - faltar cada campo obrigatório dá `evento_invalido`;
  - `estado` fora dos três oficiais dá `evento_invalido`;
  - `REJECTED` sem `rejection` dá `evento_invalido`;
  - `serverOrgId` que não é UUID e `endpointUriPrefix` relativo dão `evento_invalido`;
  - campos desconhecidos (`banco`, `usuarioLogado`) são ignorados;
  - o `tipo` do evento fora dos três dá `evento_invalido`;
  - `AUTHORISED` mais novo depois de um `REJECTED` gravado dá `evento_invalido` (caso de borda da spec).
- [X] T008 [P] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Dominio/Consentimentos/VersaoMaisNovaTests.cs`: a versão mais nova substitui; a igual e a mais antiga não mudam nada; sem versão gravada, grava
- [X] T009 Implementar `Consentimento`, `Rejeicao`, `ContaDoConsentimento`, `LeituraDoConsentimento` e `VersaoMaisNova` em `src/OpenFinance.Coletor.Dominio/Consentimentos/`. A leitura recebe o pseudonimizador como função (`Func<string, string, (string Hash, string Versao)?>`), para o domínio não depender do `Pseudonimo` ([data-model](data-model.md#consentimentos))
- [X] T010 [P] Criar as interfaces e os tipos de [interfaces-da-coleta.md](contracts/interfaces-da-coleta.md) em `src/OpenFinance.Coletor.Coleta/Consentimentos/Interfaces.cs`, `src/OpenFinance.Coletor.Coleta/Fluxos/Interfaces.cs` e `src/OpenFinance.Coletor.Coleta/Agendamento/Interfaces.cs`, com `OpcoesDaColeta` e a validação dos padrões
- [X] T011 [P] Criar `MetricasDaColeta` em `src/OpenFinance.Coletor.Coleta/MetricasDaColeta.cs`, com o medidor `OpenFinance.Coletor.Coleta` e os instrumentos de [R14](research.md#r14-métricas). Acrescentar as linhas novas à tabela de métricas de `docs/08-operacao/README.md`
- [X] T012 [P] Escrever `tests/OpenFinance.Coletor.Testes.Integracao/Coleta/IndicesTests.cs` contra o MongoDB do Testcontainers: a criação dos índices de [data-model.md](data-model.md) é idempotente, e o TTL de `conferencias` é de 30 dias
- [X] T013 Implementar `Indices` em `src/OpenFinance.Coletor.Infra/Coleta/Indices.cs`, chamado na subida do papel `coleta`
- [X] T014 [P] Criar `tests/Compartilhado/Coleta/ListaFalsa.cs`, um servidor HTTP em memória que segue o [contrato de consentimentos](../../docs/01-requisitos/contrato-de-consentimentos.md#lista):
  - paginação, `links.next` relativo, `atualizadoDesde` e 400 para `tamanho` fora da faixa;
  - falha provocada numa página;
  - a lista dos pedidos recebidos.

  Criar também `tests/Compartilhado/Coleta/ExecucaoFalsa.cs`, que registra quem executou cada fluxo, com atraso por transmissora, e `tests/Compartilhado/Coleta/Consentimentos.cs`, com os objetos fictícios de Mariana, João e Carla, com documento e conta fictícios válidos.
- [X] T015 Acrescentar a `tests/OpenFinance.Coletor.Testes.Arquitetura/FronteirasTests.cs`: a `Coleta` não referencia `MongoDB`, `Confluent.Kafka` nem `Microsoft.AspNetCore`, e o `Dominio` não referencia `Confluent.Kafka` nem `Pseudonimo`

**Checkpoint**: o domínio do consentimento está a 100%, as interfaces compilam, os índices são criados, e a lista falsa e a execução falsa estão prontas.

---

## Phase 3: User Story 1 - O Coletor mantém a base de consentimentos da instituição (Priority: P1) 🎯 MVP

**Goal**: a base de consentimentos vem dos eventos, e a conferência confere de hora em hora o que mudou e uma vez por dia a lista inteira.

**Independent Test**: publicar eventos no Redpanda do Testcontainers, pular alguns e rodar a conferência contra a lista falsa, conferindo a base no fim.

### Tests for User Story 1 ⚠️

- [X] T016 [P] [US1] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Dominio/Consentimentos/AgendaDaConferenciaTests.cs`, com o `FakeTimeProvider`:
  - base vazia → lista inteira;
  - pedido de troca de chave → lista inteira;
  - passou das 03:00 de `America/Sao_Paulo` sem lista inteira hoje → lista inteira;
  - última rodada com sucesso há mais de 1 hora → do que mudou, com `atualizadoDesde = inicio - 10 min`;
  - rodada com falha não conta;
  - antes de 1 hora → nada;
  - intervalo, folga e horário configurados.
- [X] T017 [P] [US1] Escrever `tests/OpenFinance.Coletor.Testes.Integracao/Coleta/BaseDeConsentimentosTests.cs`:
  - gravação nova;
  - versão mais nova substitui;
  - igual e mais antiga não mudam nada;
  - dois gravadores simultâneos com versões diferentes terminam com a mais nova (FR-003);
  - `AtivosNaoConferidosDesdeAsync` traz só os ativos com `conferidoEm` anterior;
  - o documento gravado não tem documento nem conta em claro.
- [X] T018 [P] [US1] Escrever `tests/OpenFinance.Coletor.Testes.Integracao/Coleta/ListaHttpTests.cs` contra a lista falsa:
  - segue o `links.next` relativo até o fim;
  - leva `atualizadoDesde` e `tamanho`;
  - uma falha na segunda página lança `FalhaDaListaException`;
  - uma página fora do contrato lança `FalhaDaListaException`;
  - as páginas chegam uma a uma, sem juntar tudo.
- [X] T019 [P] [US1] Escrever `tests/OpenFinance.Coletor.Testes.Integracao/Coleta/ConsumoDeEventosTests.cs` com o Redpanda e o MongoDB do Testcontainers:
  - o evento é gravado com pseudônimo;
  - uma revogação publicada bloqueia os fluxos do consentimento em até 10 s, medido do envio ao bloqueio (SC-003);
  - o offset só avança depois da gravação: com o MongoDB parado, o evento é lido de novo depois da volta (FR-001);
  - com o Redpanda parado, a falha é contada e alertada, e o consumo volta sozinho quando o broker volta (caso de borda "tópico fora do ar"). **Coberto em parte:** o erro do broker vai para `coletor.consentimentos.consumo.falhas` e para o log `Consentimentos.ErroDoBroker`, e a falha da gravação é tentada de novo (teste `Uma_gravacao_que_falha_nao_conclui_o_evento_e_e_tentada_de_novo`). Parar e religar o Redpanda do Testcontainers muda a porta, então a volta do broker fica para o quickstart;
  - um evento fora do contrato é descartado com `evento_invalido`, contado, e o consumo segue (FR-004);
  - o mesmo evento duas vezes não muda nada;
  - o log não traz o documento.
- [X] T020 [P] [US1] Escrever `tests/OpenFinance.Coletor.Testes.Integracao/Coleta/ConferenciaTests.cs` com a lista falsa e o MongoDB:
  - base vazia → lista inteira, grava tudo;
  - depois, a do que mudou pede `atualizadoDesde = inicio - 10 min` e regrava só o que mudou;
  - um `REJECTED` na lista bloqueia os fluxos na rodada que o lê. Com o `FakeTimeProvider`, uma revogação sem evento é bloqueada em até 1 h 10 min depois de acontecer (SC-003);
  - um consentimento com `expiraEm` no passado tem os fluxos bloqueados com `consentimento_vencido` no fim da rodada (FR-013);
  - com `SemFiltro = true`, a rodada de hora em hora lê a lista inteira;
  - um ativo ausente da lista inteira não é bloqueado, é contado e logado com o `consentId` (FR-006);
  - uma falha no meio grava `resultado: falha`, é contada, e a rodada seguinte usa o mesmo `atualizadoDesde`;
  - duas instâncias ao mesmo tempo → só uma chama a lista (trava).
- [X] T021 [US1] Ligar os passos dos cenários RN18 e RN18a de `agendamento-e-lease.feature` em `tests/OpenFinance.Coletor.Testes.Aceitacao/Passos/ConsentimentosPassos.cs`, com o contexto em `tests/OpenFinance.Coletor.Testes.Aceitacao/Passos/ContextoDaColeta.cs` (MongoDB, Redpanda, lista falsa e execução falsa)

### Implementation for User Story 1

- [X] T022 [US1] Implementar `AgendaDaConferencia` em `src/OpenFinance.Coletor.Dominio/Consentimentos/AgendaDaConferencia.cs`
- [X] T023 [US1] Implementar `BaseDeConsentimentosMongo` em `src/OpenFinance.Coletor.Infra/Consentimentos/BaseDeConsentimentosMongo.cs`, com o upsert condicional e a chave duplicada tratada como "sem mudança" ([R3](research.md#r3-versão-mais-nova-sem-corrida))
- [X] T024 [P] [US1] Implementar `ListaHttp` em `src/OpenFinance.Coletor.Infra/Consentimentos/ListaHttp.cs`, com o `HttpClient` tipado, o `links.next` resolvido a partir do endereço da lista e a `FalhaDaListaException` ([R9](research.md#r9-leitura-da-lista))
- [X] T025 [P] [US1] Implementar `FonteKafka` em `src/OpenFinance.Coletor.Infra/Consentimentos/FonteKafka.cs`, com `EnableAutoOffsetStore=false` e `StoreOffset` no `Concluir`, e a reconexão com espera crescente e alerta ([R2](research.md#r2-cliente-kafka))
- [X] T026 [P] [US1] Implementar `TravaMongo` em `src/OpenFinance.Coletor.Infra/Coleta/TravaMongo.cs`: pegar, renovar e soltar com número, e o pedido de lista inteira ([R8](research.md#r8-conferência-numa-só-instância))
- [X] T027 [US1] Implementar `ConsumoDeEventos` (`BackgroundService`) em `src/OpenFinance.Coletor.Coleta/Consentimentos/ConsumoDeEventos.cs`: ler, pseudonimizar pela leitura do domínio, gravar, atualizar os fluxos do consentimento pelo `IRepositorioDeFluxos.AtualizarConsentimentoAsync` e concluir
- [X] T028 [US1] Implementar `Conferencia` (`BackgroundService`) em `src/OpenFinance.Coletor.Coleta/Consentimentos/Conferencia.cs`:
  - pega a trava e decide pela agenda;
  - lê página por página, gravando ao chegar;
  - na lista inteira, conta e loga os ausentes;
  - no fim de cada rodada com sucesso, chama `IRepositorioDeFluxos.BloquearVencidosAsync(inicio)` (FR-013);
  - registra a rodada em `conferencias` pelo `RegistroDeConferenciasMongo`, em `src/OpenFinance.Coletor.Infra/Consentimentos/RegistroDeConferenciasMongo.cs`.
- [X] T029 [US1] Criar `ComposicaoDaColeta` em `src/OpenFinance.Coletor.Host/Coleta/ComposicaoDaColeta.cs` e chamar em `src/OpenFinance.Coletor.Host/Composicao.cs`:
  - no papel `coleta`, registra a base, a fonte Kafka, a lista, a trava, o consumo e a conferência (FR-023);
  - valida `Coletor:Kafka:Servidores` e `Coletor:Consentimentos:Lista:Url` na subida;
  - acrescenta o medidor da coleta ao OpenTelemetry;
  - acrescenta a leitura das versões da chave e o pseudonimizador ao papel `coleta`, como no `ComposicaoDoGateway`.

**Checkpoint**: eventos e conferência mantêm a base; os cenários RN18 e RN18a passam.

---

## Phase 4: User Story 2 - O gateway passa a usar a base real (Priority: P1)

**Goal**: o registro de consentimentos do gateway lê o MongoDB.

**Independent Test**: criar um consentimento por evento, chamar o gateway com ele, depois revogar e chamar de novo.

### Tests for User Story 2 ⚠️

- [X] T030 [P] [US2] Escrever `tests/OpenFinance.Coletor.Testes.Integracao/Gateway/RegistroDeConsentimentosMongoTests.cs`:
  - um consentimento gravado resolve `serverOrgId`, `endpointUriPrefix`, `documentHash`, a versão e as contas;
  - um `REJECTED` resolve do mesmo jeito (US2, cenário 2);
  - um desconhecido devolve nulo;
  - a projeção não lê campos além dos necessários.
- [X] T031 [P] [US2] Escrever `tests/OpenFinance.Coletor.Testes.Integracao/Coleta/TrocaDaChaveTests.cs`: a troca da versão ativa grava o pedido de lista inteira, e a conferência seguinte regrava os pseudônimos na versão nova (FR-007, US2, cenário 4)

### Implementation for User Story 2

- [X] T032 [US2] Implementar `RegistroDeConsentimentosMongo` em `src/OpenFinance.Coletor.Infra/Consentimentos/RegistroDeConsentimentosMongo.cs` ([R11](research.md#r11-registro-de-consentimentos-do-gateway))
- [X] T033 [US2] Em `src/OpenFinance.Coletor.Host/Gateway/ComposicaoDoGateway.cs` e `src/OpenFinance.Coletor.Captura/Gateway/ExtensoesDoGateway.cs`: com `Coletor:Mongo` configurado, o gateway usa o `RegistroDeConsentimentosMongo` dentro do `RegistroComCache`. O arquivo de teste fica só para os testes da spec 003. A troca da versão ativa, no `OnChange` das versões, grava o pedido de lista inteira quando o papel `coleta` está ligado
- [X] T034 [US2] Provar o gateway com a base real. **Feito como teste de integração**, em `tests/OpenFinance.Coletor.Testes.Integracao/Gateway/RegistroDeConsentimentosMongoTests.cs` (`O_gateway_mede_com_a_base_e_o_revogado_continua_medido`): o `Host` com o gateway lê o MongoDB do Testcontainers. Os testes da spec 003 continuam com o arquivo de teste, pela opção `Coletor:Gateway:FonteDosConsentimentos = arquivo`, e seguem verdes

**Checkpoint**: o gateway mede com a base real.

---

## Phase 5: User Story 3 - Um fluxo por recurso, nascido da configuração (Priority: P1)

**Goal**: os fluxos nascem do consentimento, do resultado da API de Recursos e da configuração.

**Independent Test**: aplicar resultados conhecidos de Recursos e mudar a configuração, conferindo os fluxos.

### Tests for User Story 3 ⚠️

- [X] T035 [P] [US3] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Dominio/Fluxos/PlanoDeFluxosTests.cs`:
  - `AUTHORISED` com `RESOURCES_READ` → o fluxo `recursos`;
  - conta `AVAILABLE` com `transacoes` de Contas ligado → o fluxo, com o `_id` `transmissora:contas:resourceId:transacoes`;
  - as combinações do Esquema do Cenário de RN11;
  - só permissões cadastrais → nenhum fluxo de recurso;
  - família sem permissão → nenhum fluxo;
  - fluxo desligado na configuração → nasce `desligado`;
  - o `type` oficial de cada recurso vira a família certa.
- [X] T036 [P] [US3] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Dominio/Agendamento/VencimentoTests.cs`: `P1D`, `P6D`, `P7D` e `P1M` (fim de mês), e uma periodicidade inválida recusada na validação da configuração
- [X] T037 [P] [US3] Escrever `tests/OpenFinance.Coletor.Testes.Integracao/Coleta/FluxosTests.cs`:
  - garantir duas vezes não duplica (FR-014);
  - um recurso que some passa a `recursoDisponivel: false`;
  - uma revogação bloqueia todos os fluxos do consentimento, com o motivo;
  - uma versão nova com `expiraEm` no passado bloqueia com `consentimento_vencido`;
  - `BloquearVencidosAsync` bloqueia só os `ativo` e `desligado` vencidos, sem tocar os outros;
  - ligar um fluxo de novo não desbloqueia um `bloqueado`.
- [X] T038 [P] [US3] Escrever `tests/OpenFinance.Coletor.Testes.Integracao/Coleta/ReconciliadorTests.cs`, com o `IOptionsMonitor` trocado no teste:
  - desligar `faturas` tira os fluxos dele da fila em até 30 s, sem apagar;
  - ligar `pagamentos` começa a criar os fluxos em até 30 s e termina para todos os recursos já conhecidos, em lotes de 1.000 (SC-007). O tempo para 600.000 consentimentos (até 10 min) fica no teste de carga do T059;
  - uma entrada `recursos` em `Ligados` é recusada na validação, e o fluxo `recursos` continua existindo (FR-010);
  - mudar a periodicidade vale no próximo vencimento.

### Implementation for User Story 3

- [X] T039 [US3] Implementar `ConfiguracaoDeFluxos`, `Familias`, `FluxoDesejado` e `PlanoDeFluxos` em `src/OpenFinance.Coletor.Dominio/Fluxos/`, e `Vencimento` em `src/OpenFinance.Coletor.Dominio/Agendamento/Vencimento.cs`
- [X] T040 [US3] Implementar `RepositorioDeFluxosMongo` (`GarantirAsync`, `AtualizarConsentimentoAsync` e `BloquearVencidosAsync`) em `src/OpenFinance.Coletor.Infra/Fluxos/RepositorioDeFluxosMongo.cs`, com o upsert `$setOnInsert` e o `updateMany` por `consentId` ([R4](research.md#r4-fluxos-um-documento-por-recurso--fluxo))
- [X] T041 [US3] Implementar `AplicacaoDeRecursos` em `src/OpenFinance.Coletor.Coleta/Fluxos/AplicacaoDeRecursos.cs`: grava os recursos no consentimento e garante os fluxos pelo plano. Na chegada de um consentimento `AUTHORISED`, o consumo e a conferência garantem o fluxo `recursos` (FR-010)
- [X] T042 [US3] Implementar `ReconciliadorDaConfiguracao` (`BackgroundService`, a cada 30 s) em `src/OpenFinance.Coletor.Coleta/Fluxos/ReconciliadorDaConfiguracao.cs`, com a configuração `Coletor:Fluxos` pelo `IOptionsMonitor` e o padrão da RN12 no `appsettings.json` do `Host` ([R10](research.md#r10-aplicar-o-resultado-de-recursos-e-mudar-a-configuração))
- [X] T043 [US3] Ligar os passos dos cenários RN11 e RN12 em `tests/OpenFinance.Coletor.Testes.Aceitacao/Passos/FluxosPassos.cs`

**Checkpoint**: os fluxos certos existem, e só os elegíveis estão na fila.

---

## Phase 6: User Story 4 - Cada fluxo vencido com uma só instância (Priority: P1)

**Goal**: claim, lease, renovação e gravação com cerca.

**Independent Test**: três agendadores contra o mesmo MongoDB, com a execução falsa.

### Tests for User Story 4 ⚠️

- [X] T044 [P] [US4] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Dominio/Agendamento/ElegibilidadeTests.cs`: cada condição do [filtro do claim](data-model.md#elegibilidade-do-claim) exclui o fluxo sozinha, e todas juntas o incluem
- [X] T045 [P] [US4] Escrever `tests/OpenFinance.Coletor.Testes.Integracao/Coleta/ClaimConcorrenteTests.cs`:
  - 3 agendadores e 10.000 fluxos vencidos, com 0 fluxos trabalhados por dois ao mesmo tempo (SC-001);
  - 2 claims de teto 50 sobre 100 fluxos não se cruzam;
  - o teto é respeitado.
- [X] T046 [P] [US4] Escrever `tests/OpenFinance.Coletor.Testes.Integracao/Coleta/LeaseTests.cs`:
  - uma execução de 3 min mantém o lease pela renovação;
  - uma instância parada sem soltar → outra pega o fluxo depois que o lease vence. No CI, com lease de 4 s e renovação de 1 s, a volta acontece em até 4 s + 1 ciclo de espera; a proporção vale para os 2 min do padrão. O tempo de 2 min 10 s com os padrões é medido no quickstart (SC-002);
  - a gravação atrasada da antiga é recusada e contada (FR-018);
  - a gravação libera o lease e marca o próximo vencimento;
  - a gravação depois de um bloqueio não desbloqueia;
  - uma renovação que volta 0 cancela a execução.
- [X] T047 [P] [US4] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Coleta/LacoDaTransmissoraTests.cs`, com o `FakeTimeProvider` e repositório falso: sem fluxo vencido, espera 5 s e não chama a execução; com fluxos, executa até a concorrência configurada e grava cada resultado

### Implementation for User Story 4

- [X] T048 [US4] Implementar `Elegibilidade` (feita na US3, para os cenários de RN11) e `Lease`, com as `RegrasDoAgendamento` em `src/OpenFinance.Coletor.Dominio/Agendamento/`
- [X] T049 [US4] Implementar `PegarAsync`, `RenovarAsync` e `GravarResultadoAsync` em `src/OpenFinance.Coletor.Infra/Fluxos/RepositorioDeFluxosMongo.cs`, com o laço de `findOneAndUpdate`, a ordem por `proximoVencimento` e o filtro `{ _id, leaseDono, leaseNumero }` ([R5](research.md#r5-claim-atômico-com-teto), [R6](research.md#r6-lease-renovação-e-cerca))
- [X] T050 [US4] Implementar `LacoDaTransmissora` em `src/OpenFinance.Coletor.Coleta/Agendamento/LacoDaTransmissora.cs`: claim, execução com concorrência limitada, renovação a cada 30 s com cancelamento ao perder o lease, gravação e espera curta
- [X] T051 [US4] Ligar os passos dos cenários RN20 e RN21 em `tests/OpenFinance.Coletor.Testes.Aceitacao/Passos/AgendamentoPassos.cs`

**Checkpoint**: nenhum fluxo trabalhado por duas instâncias; a queda devolve o fluxo à fila.

---

## Phase 7: User Story 5 - Uma transmissora não segura as outras (Priority: P2)

**Goal**: um laço por transmissora, aberto sem reiniciar.

**Independent Test**: a execução falsa com 10 s no Banco Lento e resposta imediata no Banco Estável.

### Tests for User Story 5 ⚠️

- [X] T052 [P] [US5] Escrever `tests/OpenFinance.Coletor.Testes.Integracao/Coleta/TransmissoraLentaTests.cs`:
  - com 10 s por fluxo no Banco Lento, os fluxos do Banco Estável são pegos em até 10 s depois do vencimento (SC-005);
  - uma transmissora nova ganha laço no ciclo seguinte do supervisor;
  - fluxos `bloqueado`, `em_quarentena` e de consentimento vencido não entram no claim (US5, cenários 2 e 3).
- [X] T053 [P] [US5] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Coleta/SupervisorTests.cs`: sem `IExecucaoDeFluxo` registrada, o agendador não sobe e loga o motivo (FR-021); abre um laço por transmissora nova e não abre dois para a mesma

### Implementation for User Story 5

- [X] T054 [US5] Implementar `Supervisor` (`BackgroundService`) em `src/OpenFinance.Coletor.Coleta/Agendamento/Supervisor.cs` e `TransmissorasComFluxoAsync` no repositório ([R7](research.md#r7-laços-por-transmissora))
- [X] T055 [US5] Registrar o supervisor e o reconciliador em `src/OpenFinance.Coletor.Host/Coleta/ComposicaoDaColeta.cs`. O supervisor é registrado sempre; sem `IExecucaoDeFluxo`, ele loga `Agendamento.SemExecucao` e não abre laço (FR-021)
- [X] T056 [US5] Ligar os passos dos cenários RN22 e RN23 em `tests/OpenFinance.Coletor.Testes.Aceitacao/Passos/AgendamentoPassos.cs`

**Checkpoint**: todas as histórias funcionam sozinhas.

---

## Phase 8: Polish & Cross-Cutting Concerns

- [X] T057 [P] Implementar `ConsentimentosExemplo` e `ConsentimentosPublicar` em `tools/OpenFinance.Coletor.Ferramentas/Comandos/` e na ajuda de `tools/OpenFinance.Coletor.Ferramentas/Program.cs`, conforme [ferramenta-de-consentimentos.md](contracts/ferramenta-de-consentimentos.md), com o teste em `tests/OpenFinance.Coletor.Testes.Integracao/Ferramentas/ConsentimentosPublicarTests.cs` contra o Redpanda
- [X] T058 [P] Escrever `tests/OpenFinance.Coletor.Testes.Integracao/Coleta/PrivacidadeDaColetaTests.cs`: depois de eventos e conferências com documentos e contas conhecidos, percorrer o MongoDB, os logs (`FakeLogger`) e os traces (exportador em memória) e achar 0 valores em claro (SC-006)
- [X] T059 [P] Escrever `tests/OpenFinance.Coletor.Testes.Integracao/Coleta/CargaDaColetaTests.cs`, com `[Trait("Category", "carga")]`: a lista inteira com 600.000 itens em até 30 min, a do que mudou com 10.000 itens em até 1 min (SC-004), e ligar um fluxo com 600.000 consentimentos em até 10 min (SC-007). Os testes só rodam com `COLETOR_CARGA=1`; sem ela aparecem como ignorados, com o motivo, e o `ci.yml` fica como está
- [X] T060 [P] Atualizar `docs/08-operacao/README.md` com os alertas novos: conferência com falha, ausentes da lista inteira, eventos inválidos e gravações recusadas. Atualizar o `README.md` da raiz com o perfil `simulator` e os comandos da ferramenta
- [X] T061 Rodar `dotnet format --verify-no-changes`, `dotnet test` com a cobertura (100% no domínio e 80% no total) e `docker compose --profile coletor up -d --wait`
- [ ] T062 Rodar o [quickstart.md](quickstart.md) de ponta a ponta, com o Simulator, e registrar os tempos de SC-002, SC-004 e SC-005 nas notas do PR. **Depende do merge** do branch `claude/011-proxy-do-fornecedor` no repositório do Simulator, que é decisão do usuário. Sem o merge, os passos 4 a 7 ficam registrados como pendentes no PR. **Feito em parte (25/11/2026):** sem o Simulator, o compose com o perfil `coletor` subiu, os eventos de exemplo foram publicados com um pulado, a base ficou com Mariana revogada e o fluxo dela bloqueado, Carla ativa, e nenhum documento em claro. A conferência contra o Simulator e o gateway com um consentimento dele esperam o merge
- [X] T064 [P] Implementar `ContagemPeriodica` (`BackgroundService`, a cada 60 s; **sem trava**: cada instância conta, para todas exportarem o mesmo valor, e a agregação é barata) em `src/OpenFinance.Coletor.Coleta/ContagemPeriodica.cs`, que alimenta `consentimentos_por_estado` e `fluxos_vencidos{transmissora}` por agregação no MongoDB (FR-022), com o teste em `tests/OpenFinance.Coletor.Testes.Integracao/Coleta/ContagemPeriodicaTests.cs`
- [X] T063 Varrer o diff, os nomes de arquivo e as mensagens de commit pelos termos proibidos (princípio X) antes de cada commit

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Phase 1):** sem dependência.
- **Foundational (Phase 2):** depende do Setup e bloqueia todas as histórias.
- **US1 (Phase 3):** depende da Foundational.
- **US2 (Phase 4):** depende de T023 (a base no MongoDB) e de T026 (a trava, para o pedido de lista inteira).
- **US3 (Phase 5):** depende da Foundational. O T041 liga o fluxo `recursos` ao consumo do T027.
- **US4 (Phase 6):** depende do T040 (fluxos no MongoDB).
- **US5 (Phase 7):** depende do T050 (o laço).
- **Polish (Phase 8):** depende das histórias desejadas.

### Within Each User Story

- Os testes vêm antes e falham antes do código.
- Domínio antes da infraestrutura, e infraestrutura antes dos serviços de segundo plano.
- Passos Gherkin no fim de cada história.

### Parallel Opportunities

- No Setup, T002, T003 e T004 rodam juntos.
- Na Foundational, T007, T008, T010, T011, T012 e T014 rodam juntos.
- Os testes marcados [P] de cada história rodam juntos.
- Em US1, T024, T025 e T026 rodam juntos, depois de T023.
- No Polish, T057, T058, T059 e T060 rodam juntos.

---

## Parallel Example: User Story 1

```text
Testes juntos:
  T016 AgendaDaConferenciaTests
  T017 BaseDeConsentimentosTests
  T018 ListaHttpTests
  T019 ConsumoDeEventosTests
  T020 ConferenciaTests

Infra junto, depois do T023:
  T024 ListaHttp
  T025 FonteKafka
  T026 TravaMongo
```

---

## Implementation Strategy

### MVP First (User Story 1 Only)

1. Setup e Foundational.
2. US1: a base de consentimentos por evento e conferência.
3. **Parar e validar:** os cenários RN18 e RN18a passam, e a base confere com a lista falsa.

### Incremental Delivery

1. US1, a base.
2. US2, o gateway lendo a base.
3. US3, os fluxos.
4. US4, claim e lease.
5. US5, um laço por transmissora.

Cada história fecha com os testes verdes e um commit.

---

## Notes

- [P]: arquivos diferentes, sem dependência aberta.
- O agendador só roda com uma `IExecucaoDeFluxo` registrada. Em produção, isso vem na spec 005; até lá, só os testes registram uma.
- **SC-007:** a mudança começa a valer em 30 s. Ligar um fluxo cria os fluxos em lotes, em até 10 min para 600 mil consentimentos (T038 e T059).
- **T064 antes de T063:** a varredura de termos fecha a lista, por isso a contagem periódica ganhou o número seguinte e ficou antes dela.
