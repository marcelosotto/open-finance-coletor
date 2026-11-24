---

description: "Lista de tarefas da spec 001: fundação e catálogo"
---

# Tasks: Fundação e catálogo

**Input**: documentos de `specs/001-fundacao-e-catalogo/`: [plan.md](plan.md), [spec.md](spec.md), [research.md](research.md), [data-model.md](data-model.md), [contracts/](contracts/) e [quickstart.md](quickstart.md).

**Tests**: obrigatórios. A constituição manda escrever o teste primeiro (princípio VII), com 100% de cobertura no domínio e 80% no total. Em cada história, as tarefas de teste vêm antes do código e precisam **falhar** antes da implementação.

**Organization**: as tarefas estão agrupadas por história de usuário, para cada uma ser implementada e testada sozinha.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: pode rodar em paralelo (arquivos diferentes e nenhuma dependência de tarefa aberta).
- **[Story]**: a história da [spec](spec.md): US1 a US5.
- Os caminhos são relativos à raiz do repositório.

## Regras que valem para todas as tarefas

- Nada de nome real de instituição em código, teste, exemplo ou commit. URLs de exemplo usam `srv.exemplo` (princípio X).
- Hora só por `TimeProvider`. Nos testes, `FakeTimeProvider` (FR-019).
- Endereços, certificados e credenciais só por configuração (FR-021).
- Tipos `internal` por padrão. A fronteira pública do catálogo é só o que está em [interface-do-catalogo.md](contracts/interface-do-catalogo.md).
- Mensagens de erro das ferramentas e dos testes em português, nomeando o arquivo, o endpoint ou o campo.

---

## Phase 1: Setup (Shared Infrastructure)

**Purpose**: a solução, os projetos vazios e as regras de build.

- [ ] T001 Criar `global.json` com SDK `10.0.100` e `rollForward: latestFeature`, e `Directory.Build.props` com `net10.0`, `Nullable enable`, `ImplicitUsings enable`, `LangVersion latest`, `TreatWarningsAsErrors true`, `AnalysisLevel latest-recommended`, `EnforceCodeStyleInBuild true`, `InvariantGlobalization true` e `ManagePackageVersionsCentrally true`, iguais aos do Simulator ([R17](research.md#r17-versões))
- [ ] T002 [P] Criar `Directory.Packages.props` com as versões do Simulator: `Microsoft.OpenApi` e `Microsoft.OpenApi.YamlReader` 3.11.0, `MongoDB.Driver` 3.13.0, `StackExchange.Redis` 2.9.32, `OpenTelemetry.Extensions.Hosting` e `OpenTelemetry.Exporter.OpenTelemetryProtocol` 1.20.1, `OpenTelemetry.Instrumentation.AspNetCore` 1.20.2, `xunit.v3` 3.2.2, `xunit.runner.visualstudio` 3.1.5, `Microsoft.NET.Test.Sdk` 18.11.0, `Reqnroll.xunit.v3` 3.3.4, `coverlet.collector` 10.1.0, `Microsoft.AspNetCore.Mvc.Testing` 10.0.14, `Microsoft.Extensions.TimeProvider.Testing` 10.11.0, `Testcontainers.MongoDb` e `Testcontainers.Redis` 4.16.0, e `NetArchTest.Rules` (versão estável mais recente)
- [ ] T003 [P] Criar `.editorconfig` (estilo C# do Simulator, fim de linha `lf`) e `.gitattributes` com `* text=auto` e `src/OpenFinance.Coletor.Catalogo/Recursos/*.json text eol=lf` e `config/*.json text eol=lf`
- [ ] T004 [P] Atualizar `.gitignore` com `bin/`, `obj/`, `.specs/`, `TestResults/` e `coverage*.xml`
- [ ] T005 Criar os nove projetos de `src/` com o `.csproj` e as referências do [C4 — Código](../../docs/02-arquitetura/c4/C4-codigo.md): `OpenFinance.Coletor.Dominio` (sem referência), `OpenFinance.Coletor.Catalogo` (sem referência a projeto), `OpenFinance.Coletor.Contrato` (sem referência), `OpenFinance.Coletor.Pseudonimo` (sem referência), `OpenFinance.Coletor.Captura` (→ Contrato, Catalogo, Pseudonimo), `OpenFinance.Coletor.Coleta` (→ Captura, Dominio, Catalogo, Pseudonimo), `OpenFinance.Coletor.Infra` (→ Dominio), `OpenFinance.Coletor.Operacao` (→ Dominio; `FrameworkReference Microsoft.AspNetCore.App`) e `OpenFinance.Coletor.Host` (SDK Web; → Coleta, Operacao, Infra)
- [ ] T006 [P] Criar `tools/OpenFinance.Coletor.Ferramentas/OpenFinance.Coletor.Ferramentas.csproj` (console; → Catalogo; pacotes `Microsoft.OpenApi` e `Microsoft.OpenApi.YamlReader`) com `Program.cs` que despacha `specs baixar|verificar|diferencas`, `catalogo gerar|conferir` e `cobertura conferir`, e `Opcoes.cs` que lê `--nome valor`, como no Simulator
- [ ] T007 [P] Criar os quatro projetos de teste com `tests/Directory.Build.props` (pacotes `xunit.v3`, `xunit.runner.visualstudio`, `Microsoft.NET.Test.Sdk` e `coverlet.collector`): `tests/OpenFinance.Coletor.Testes.Unidade` (→ Catalogo, Ferramentas, Operacao, Host), `tests/OpenFinance.Coletor.Testes.Integracao` (→ Host; `Microsoft.AspNetCore.Mvc.Testing`, `Testcontainers.MongoDb`, `Testcontainers.Redis`), `tests/OpenFinance.Coletor.Testes.Arquitetura` (→ todos os projetos de `src/`; `NetArchTest.Rules`) e `tests/OpenFinance.Coletor.Testes.Aceitacao` (`Reqnroll.xunit.v3`)
- [ ] T008 Criar `OpenFinance.Coletor.slnx` com todos os projetos de `src/`, `tools/` e `tests/`, e conferir `dotnet build OpenFinance.Coletor.slnx -warnaserror` sem aviso

**Checkpoint**: a solução compila, vazia.

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: o travamento, a tabela oficial e o download das specs, que o catálogo de todas as histórias usa.

**⚠️ CRITICAL**: nenhuma história começa antes desta fase.

- [ ] T009 Copiar `specs.lock.json` do Simulator para a raiz, sem mudança: `repositorio` `marcelosotto/open-finance-specs`, `commit` `7bdb9c1a6c4c265d7aabcdbc662f94c61718135e`, `catalogo` `contracts/expansion/catalog.json` e os 15 `contratos` com `id`, `caminhoLocal` e `sha256` ([R2](research.md#r2-formato-do-arquivo-de-travamento))
- [ ] T010 [P] Copiar `config/tabela-de-endpoints.json` do Simulator para `config/tabela-de-endpoints.json` (75 endpoints, `fonte` F02 de 30/10/2026, `timeoutSegundos` 15, `tps` 300, `excluidas` vazia), validando contra [tabela-de-endpoints.schema.json](contracts/tabela-de-endpoints.schema.json) ([R6](research.md#r6-tabela-oficial))
- [ ] T011 [P] Copiar os três esquemas de [contracts/](contracts/) para `src/OpenFinance.Coletor.Catalogo/Esquemas/` só como referência dos testes (não embutidos)
- [ ] T012 [P] Escrever o teste `tests/OpenFinance.Coletor.Testes.Unidade/Catalogo/TravaDasSpecsTests.cs`: travamento válido é lido; arquivo ausente, JSON inválido, campo faltando, `commit` fora de `^[0-9a-f]{40}$`, `sha256` fora de `^[0-9a-f]{64}$` e `id` repetido falham com mensagem que nomeia o problema (edge case "travamento ausente ou malformado")
- [ ] T013 Implementar `TravaDasSpecs` e `ContratoTravado` em `src/OpenFinance.Coletor.Catalogo/Travamento/TravaDasSpecs.cs` e o leitor com as validações de T012 em `src/OpenFinance.Coletor.Catalogo/Travamento/LeitorDeTrava.cs` (classes públicas só para a ferramenta, marcadas `[EditorBrowsable(Never)]`, ou `InternalsVisibleTo` para a ferramenta e os testes)
- [ ] T014 [P] Escrever o teste `tests/OpenFinance.Coletor.Testes.Unidade/Ferramentas/BaixarSpecsTests.cs` com `HttpMessageHandler` falso que devolve um `tar.gz` de teste: grava em `.specs/{commit}/` só o `catalog.json` e os YAML travados; 404 dá "commit {commit} não encontrado em {repositorio}" e saída 1; outro erro HTTP dá saída 1 com o status; `SPECS_TOKEN` vira `Authorization: Bearer` só quando existe
- [ ] T015 Implementar `specs baixar` em `tools/OpenFinance.Coletor.Ferramentas/Comandos/BaixarSpecs.cs`, baixando `https://codeload.github.com/{repositorio}/tar.gz/{commit}` com `System.Formats.Tar` e `GZipStream` ([contrato da ferramenta](contracts/ferramenta-de-build.md))

**Checkpoint**: `specs baixar` grava os 15 YAML do commit fixado em `.specs/7bdb9c1…/`.

---

## Phase 3: User Story 1 - Catálogo das APIs a partir das specs fixadas (Priority: P1) 🎯 MVP

**Goal**: o catálogo compacto gerado das specs fixadas, conferido por hash, embutido no projeto `Catalogo` e carregado sem rede.

**Independent Test**: rodar `specs verificar` e `catalogo conferir`, e carregar `CatalogoEmbutido.Carregar()` sem rede: toda operação das specs fixadas aparece com API, família, grupo, versão, método e template.

### Tests for User Story 1 ⚠️

- [ ] T016 [P] [US1] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Ferramentas/VerificarSpecsTests.cs`: pasta íntegra dá saída 0 e "15 contratos conferidos"; arquivo com hash diferente, arquivo faltando e arquivo sobrando dão saída 1, uma linha por arquivo com o `caminhoLocal` e, na divergência, os dois hashes (FR-002, SC-003)
- [ ] T017 [P] [US1] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Ferramentas/GerarCatalogoTests.cs` com dois YAML mínimos de teste: cada operação sai com `api` = `id` do travamento, `versao` = `info.version`, `versaoNaUrl` = último segmento de `servers[0].url`, `prefixo` = caminho de `servers[0].url`, `metodo` em maiúsculas e `caminho` = chave de `paths`; saída ordenada por `api`, `caminho` e `metodo`, UTF-8 sem BOM e `\n`; spec sem `servers`, prefixo fora de `^/open-banking/[a-z0-9-]+/v\d+$` e operação repetida (`api + metodo + caminho`) falham nomeando a spec
- [ ] T018 [P] [US1] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Catalogo/CatalogoEmbutidoTests.cs`: `CatalogoEmbutido.Carregar()` devolve `Pronto = true`, `Commit` = o do travamento, e para cada linha da tabela uma operação com a mesma chave e `Familia` = `secao`; recurso ausente ou inválido dá `Pronto = false` com `Problemas` preenchido e sem exceção (G8)
- [ ] T019 [P] [US1] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Catalogo/GrupoTests.cs`: cada `secao` da tabela mapeia para o grupo do [glossário](../../docs/01-requisitos/glossario.md) (Consentimento, Recursos, Dados Cadastrais, Contas, Cartão de Crédito, Operações de Crédito, Investimentos, Câmbio); `secao` sem grupo falha nomeando a seção
- [ ] T020 [P] [US1] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Catalogo/CatalogoIgualAoDoSimuladorTests.cs`: o `commit` do `catalogo.json` é igual ao do `specs.lock.json`, e o conjunto de chaves `api + metodo + caminho` do catálogo é igual ao conjunto das linhas da tabela mais as `excluidas` (SC-001, SC-005)

### Implementation for User Story 1

- [ ] T021 [US1] Implementar `specs verificar` em `tools/OpenFinance.Coletor.Ferramentas/Comandos/VerificarSpecs.cs`, com `ConferenciaDeHash` (`divergentes`, `faltando`, `sobrando`, `ok`) em `src/OpenFinance.Coletor.Catalogo/Travamento/ConferenciaDeHash.cs`
- [ ] T022 [P] [US1] Criar os tipos públicos de [interface-do-catalogo.md](contracts/interface-do-catalogo.md) em `src/OpenFinance.Coletor.Catalogo/`: `ICatalogo.cs`, `OperacaoDoCatalogo.cs` (com `Endpoint => Prefixo + Caminho`), `ClasseDoEndpoint.cs`, `ClasseDeFrequencia.cs` (`Alta`, `MediaAlta`, `Media`, `Baixa`), `Tpm.cs` (`Fixo(int)`, `FaixaQca`, `NaoDefinido`) e `EndpointIdentificado.cs`
- [ ] T023 [US1] Implementar `catalogo gerar` em `tools/OpenFinance.Coletor.Ferramentas/Comandos/GerarCatalogo.cs`, lendo os YAML de `.specs/{commit}/` com `Microsoft.OpenApi.YamlReader` e escrevendo `src/OpenFinance.Coletor.Catalogo/Recursos/catalogo.json` no formato de [catalogo.schema.json](contracts/catalogo.schema.json) (`formato` 1, `repositorio`, `commit`, `operacoes`)
- [ ] T024 [US1] Implementar `catalogo conferir` em `tools/OpenFinance.Coletor.Ferramentas/Comandos/ConferirCatalogo.cs`: gera em memória e compara com o arquivo versionado; diferença dá saída 1 com "Catálogo desatualizado: rode `catalogo gerar`" e a lista de operações diferentes
- [ ] T025 [US1] Rodar `specs baixar` e `catalogo gerar` e versionar `src/OpenFinance.Coletor.Catalogo/Recursos/catalogo.json`; embutir no `.csproj` de `Catalogo` como `EmbeddedResource` o `catalogo.json` e, por link, `config/tabela-de-endpoints.json`
- [ ] T026 [US1] Implementar a leitura dos recursos com `System.Text.Json` (gerador de fonte, sem reflexão) em `src/OpenFinance.Coletor.Catalogo/Leitura/LeitorDeRecursos.cs`, e o mapa `secao` → grupo em `src/OpenFinance.Coletor.Catalogo/Dominio/Grupos.cs`
- [ ] T027 [US1] Implementar `CatalogoCarregado` (estados Pronto e Falho do [modelo de dados](data-model.md#estados)) em `src/OpenFinance.Coletor.Catalogo/Dominio/CatalogoCarregado.cs` e `CatalogoEmbutido.Carregar()` em `src/OpenFinance.Coletor.Catalogo/CatalogoEmbutido.cs`, juntando operação e tabela pela chave `api + metodo + caminho` = `contrato + metodo + caminho`; `TimeoutComum` = `timeoutSegundos`

**Checkpoint**: T016 a T020 passam. O catálogo carrega sem rede e tem as operações dos 15 contratos.

---

## Phase 4: User Story 2 - Identificar o endpoint de uma chamada (Priority: P1)

**Goal**: `ICatalogo.Identificar(metodo, url)` devolve o template oficial, ou desconhecido, sem exceção.

**Independent Test**: passar URLs reais (com identificadores, query string e prefixo de servidor) e conferir o template, a versão, a família e o `unknownEndpoint` de cada uma.

### Tests for User Story 2 ⚠️

- [ ] T028 [P] [US2] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Catalogo/NormalizacaoDeUrlTests.cs`: esquema, host (em qualquer caixa), porta, query string, fragmento, barra final e prefixo antes de `/open-banking/` são ignorados; segmentos com `%` são decodificados; URL sem `/open-banking/`, nula, vazia ou malformada não lança exceção (G1, G4)
- [ ] T029 [P] [US2] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Catalogo/IdentificacaoDeEndpointTests.cs` com os exemplos de [interface-do-catalogo.md](contracts/interface-do-catalogo.md#exemplos) e os cenários da US2: `GET https://srv.exemplo/open-banking/accounts/v2/accounts/abc-123/transactions?page=2` → `/open-banking/accounts/v2/accounts/{accountId}/transactions`, `ApiVersion` `v2`, `Family` `Contas`; `/accounts` de Contas e de Cartão resolvem cada um pela sua API (G6); `v9` dá desconhecido (G7); método que não existe no caminho dá desconhecido; desconhecido tem `Endpoint` `""` e `UnknownEndpoint = true` (FR-008)
- [ ] T030 [P] [US2] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Catalogo/LiteralVenceParametroTests.cs` com um catálogo de teste que tem `/x/transactions-current` e `/x/{id}`: a URL `/x/transactions-current` resolve para o literal (FR-009, G5)
- [ ] T031 [P] [US2] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Catalogo/TodasAsOperacoesTests.cs`: para cada operação do catálogo embutido, monta uma URL com valores de exemplo nos parâmetros, um prefixo de servidor (`https://srv.exemplo/gw/x`) e uma query string, e confere que 100% resolvem para o próprio template; e uma lista de URLs fora do catálogo sai 100% desconhecida (SC-004)
- [ ] T032 [P] [US2] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Catalogo/IdentificacaoConcorrenteTests.cs`: 8 threads chamando `Identificar` 10.000 vezes cada dão sempre o mesmo resultado (G2)

### Implementation for User Story 2

- [ ] T033 [US2] Implementar a normalização da URL em `src/OpenFinance.Coletor.Catalogo/Dominio/NormalizadorDeUrl.cs` (sem regex; devolve os segmentos depois de `/open-banking/` ou "sem casamento")
- [ ] T034 [US2] Implementar a árvore de segmentos por prefixo e método em `src/OpenFinance.Coletor.Catalogo/Dominio/ArvoreDeCaminhos.cs`: montada uma vez na carga, imutável, literal antes de parâmetro em cada nível ([R5](research.md#r5-algoritmo-de-identificação))
- [ ] T035 [US2] Implementar `Identificar` em `CatalogoCarregado` (`src/OpenFinance.Coletor.Catalogo/Dominio/CatalogoCarregado.cs`), devolvendo `EndpointIdentificado` com `Endpoint`, `Api`, `ApiVersion`, `Family`, `Group`, `FrequencyClass` (`alta`, `media-alta`, `media`, `baixa`), `Classe` e `UnknownEndpoint`; no estado Falho, sempre desconhecido; qualquer exceção interna vira desconhecido (G1)
- [ ] T036 [P] [US2] Criar o benchmark de linha de base `tests/OpenFinance.Coletor.Testes.Unidade/Catalogo/IdentificacaoDesempenhoTests.cs`, que mede a mediana e o p99 de `Identificar` sobre a lista de T031 e só registra o resultado na saída do teste (a meta de [RNF01](../../docs/01-requisitos/requisitos.md#rnf01) é cobrada na spec 003)

**Checkpoint**: T028 a T032 passam. O endpoint de qualquer URL do catálogo sai certo, e o resto sai desconhecido.

---

## Phase 5: User Story 3 - Tabela oficial de frequência e limites por endpoint (Priority: P1)

**Goal**: cada endpoint traz classe, TPM, limite mensal, SLA e o timeout de 15 s da F02, com um teste que quebra o CI na divergência.

**Independent Test**: rodar `dotnet test --filter TabelaOficial`; mudar um valor de propósito e conferir a falha nomeando endpoint e campo.

### Tests for User Story 3 ⚠️

- [ ] T037 [US3] Criar o arquivo esperado da F02 em `tests/OpenFinance.Coletor.Testes.Unidade/Catalogo/dados/f02-30-10-2026.json`, no mesmo esquema da tabela, a partir da captura de 30/10/2026 da [F02](../../docs/00-visao-geral/referencias.md#f02) (ponto de partida: o arquivo do Simulator)
- [ ] T038 [P] [US3] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Catalogo/TabelaOficialTests.cs`: para cada operação, confere `frequencia`, `tpm`, `limiteMensal` e `slaMs` da classe embutida contra o arquivo esperado, e `TimeoutComum` = 15 s; a falha diz "{metodo} {contrato}{caminho}: campo {campo} é {valor}, a F02 diz {esperado}" (FR-013, SC-002)
- [ ] T039 [P] [US3] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Catalogo/CoberturaDaTabelaTests.cs`: operação sem linha na tabela e linha sem operação falham nomeando a chave, salvo se a chave está em `excluidas` com `motivo` não vazio; exclusão com `motivo` vazio falha (FR-014)
- [ ] T040 [P] [US3] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Catalogo/TpmTests.cs`: `tpm` número vira `Tpm.Fixo`, `null` vira `Tpm.NaoDefinido` e `"faixa-qca"` vira `Tpm.FaixaQca`; um endpoint com `"faixa-qca"` vem marcado como dependente dos consentimentos ativos (US3, cenário 4); valor de outro tipo falha a carga
- [ ] T041 [P] [US3] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Catalogo/TabelaValidaTests.cs`: o `config/tabela-de-endpoints.json` passa no esquema [tabela-de-endpoints.schema.json](contracts/tabela-de-endpoints.schema.json) (`timeoutSegundos` 15, `frequencia` em `alta`, `media-alta`, `media`, `baixa`, `slaMs` ≥ 1), e a chave `contrato + metodo + caminho` é única (FR-012)

### Implementation for User Story 3

- [ ] T042 [US3] Implementar a leitura da tabela e a conversão de `tpm` em `src/OpenFinance.Coletor.Catalogo/Dominio/TabelaDeEndpoints.cs`, e `ClasseDe(operacao)` em `CatalogoCarregado`
- [ ] T043 [US3] Fazer `CatalogoCarregado` ficar Falho, com o problema em `Problemas`, quando houver operação sem classe fora de `excluidas` (o teste de T039 cobre o CI; aqui é a proteção em tempo de execução)

**Checkpoint**: T038 a T041 passam. Mudar um `slaMs` quebra o teste com endpoint e campo.

---

## Phase 6: User Story 4 - Atualizar a versão das specs com conferência no CI (Priority: P2)

**Goal**: um PR que troca o commit mostra as operações novas, alteradas e removidas.

**Independent Test**: rodar `specs diferencas` com dois travamentos e conferir o relatório; adulterar um hash e ver o build falhar.

### Tests for User Story 4 ⚠️

- [ ] T044 [P] [US4] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Ferramentas/DiferencasTests.cs` com dois catálogos de teste: operação só no novo sai em "novas"; só no base, em "removidas"; mesma chave com `versao` ou `prefixo` diferente, em "alteradas" com antes e depois; o Markdown traz `commitBase`, `commitNovo` e as três listas; travamento inválido dá saída 1 (FR-006)

### Implementation for User Story 4

- [ ] T045 [US4] Implementar `DiferencaEntreVersoes` em `src/OpenFinance.Coletor.Catalogo/Travamento/DiferencaEntreVersoes.cs` e o comparador em `src/OpenFinance.Coletor.Catalogo/Travamento/ComparadorDeVersoes.cs`
- [ ] T046 [US4] Implementar `specs diferencas --base --novo --resumo` em `tools/OpenFinance.Coletor.Ferramentas/Comandos/DiferencasDasSpecs.cs`: baixa os dois commits (reaproveitando `BaixarSpecs`), gera os dois catálogos em memória e escreve o relatório em Markdown no arquivo de `--resumo`

**Checkpoint**: T044 passa. O relatório sai certo com dois commits.

---

## Phase 7: User Story 5 - Fundação: solução, execução local e portões de CI (Priority: P2)

**Goal**: o ambiente sobe com um comando, a saúde responde, as fronteiras são verificadas e o CI bloqueia o merge.

**Independent Test**: `docker compose up -d --wait` numa máquina limpa; os testes de integração e de arquitetura; um PR que derruba a cobertura fica vermelho.

### Tests for User Story 5 ⚠️

- [ ] T047 [P] [US5] Escrever `tests/OpenFinance.Coletor.Testes.Arquitetura/FronteirasTests.cs` com NetArchTest, uma regra por linha da tabela do [C4 — Código](../../docs/02-arquitetura/c4/C4-codigo.md): `Dominio` não depende de nenhum `OpenFinance.Coletor.*`; `Pseudonimo` não depende de nenhum `OpenFinance.Coletor.*`; `Contrato` não depende de nenhum `OpenFinance.Coletor.*`; `Catalogo` e `Captura` não dependem de `MongoDB`, `StackExchange.Redis`, `ClickHouse`, `Microsoft.AspNetCore` nem `Microsoft.OpenApi` (G9); `Captura` não depende de `Coleta`, `Infra` nem `Dominio`; e a mensagem nomeia o tipo que viola (US5, cenário 4)
- [ ] T048 [P] [US5] Escrever `tests/OpenFinance.Coletor.Testes.Integracao/Infraestrutura/ContainersFixture.cs` (fixture de coleção que sobe MongoDB e Redis com Testcontainers e, se o Docker não responde, lança `InvalidOperationException("infraestrutura indisponível: …")`, sem `Skip`) e `tests/OpenFinance.Coletor.Testes.Integracao/Saude/SaudeTests.cs` com `WebApplicationFactory`: `/saude/vivo` dá 200; `/saude/pronto` dá 200 com MongoDB, Redis e catálogo prontos; com o Redis parado, `/saude/pronto` dá 503 em `application/problem+json` nomeando o Redis, e `/saude/vivo` continua 200 (FR-017, FR-020, [OpenAPI](../../openapi/coletor-operacao.yaml))
- [ ] T049 [P] [US5] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Host/ConfiguracaoTests.cs`: sem `Coletor:Mongo:Conexao` ou `Coletor:Redis:Conexao`, a subida falha com `OptionsValidationException` nomeando a chave (`ValidateOnStart`); `Coletor:Papeis` aceita `coleta`, `operacao` ou os dois; `TimeProvider` registrado é `TimeProvider.System` e pode ser trocado por `FakeTimeProvider` nos testes (FR-019, FR-021)
- [ ] T050 [P] [US5] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Ferramentas/CoberturaTests.cs` com relatórios Cobertura de teste: domínio com 99,9% de linhas ou ramos dá saída 1 nomeando as classes; total abaixo de 80% dá saída 1; 100% e 80% dão saída 0 (FR-018, SC-007)

### Implementation for User Story 5

- [ ] T051 [US5] Implementar a saúde em `src/OpenFinance.Coletor.Operacao/Saude/RotasDeSaude.cs` (`MapGet("/saude/vivo")` e `MapGet("/saude/pronto")`, sem autenticação, fora de `/api/v1`, [RN85](../../docs/01-requisitos/regras-de-negocio.md#rn85)) e os checks em `src/OpenFinance.Coletor.Operacao/Saude/` (`ping` no MongoDB, `PING` no Redis e `ICatalogo.Pronto`), com o 503 em `problem+json` trazendo o estado de cada item
- [ ] T052 [US5] Implementar o `Host` em `src/OpenFinance.Coletor.Host/Program.cs`: opções `ColetorOptions` (`Papeis`, `Mongo:Conexao`, `Redis:Conexao`) com `ValidateOnStart`, `TimeProvider.System`, `ICatalogo` singleton por `CatalogoEmbutido.Carregar()`, clientes `IMongoClient` e `IConnectionMultiplexer`, OpenTelemetry (logs, métricas e traces, exportador OTLP configurado por `OTEL_EXPORTER_OTLP_ENDPOINT`), e as rotas de saúde; `appsettings.json` sem segredo
- [ ] T053 [US5] Implementar `cobertura conferir` em `tools/OpenFinance.Coletor.Ferramentas/Comandos/ConferirCobertura.cs` ([R11](research.md#r11-cobertura)): domínio = assembly `OpenFinance.Coletor.Dominio` e namespace `OpenFinance.Coletor.Catalogo.Dominio`
- [ ] T054 [P] [US5] Criar `docker-compose.yml` na raiz com `mongodb` (imagem 8.x, replica set de um nó), `redis` (7.x), `clickhouse` (`clickhouse/clickhouse-server`) e `redpanda` (`redpandadata/redpanda`, modo dev), todos com `healthcheck`, e o perfil `coletor` com o `Host` na porta 8080 e as variáveis `Coletor__Mongo__Conexao` e `Coletor__Redis__Conexao` ([R13](research.md#r13-ambiente-local))
- [ ] T055 [P] [US5] Criar `Dockerfile` multi-stage do `Host` (SDK 10 para build, `aspnet:10.0` para execução, usuário sem privilégio)
- [ ] T056 [P] [US5] Ligar o mecanismo de Gherkin em `tests/OpenFinance.Coletor.Testes.Aceitacao/`: `reqnroll.json` em `pt`, um `ItemGroup` comentado para os `.feature` de `docs/01-requisitos/gherkin/` (ligados por `Link`, a partir da spec 002) e um teste de fumaça que garante que o projeto roda vazio ([R16](research.md#r16-gherkin-no-ci))
- [ ] T057 [US5] Criar `.github/workflows/ci.yml` com a ordem de [ferramenta-de-build.md](contracts/ferramenta-de-build.md#ordem-no-ci): restore, `dotnet format --verify-no-changes`, build `-warnaserror`, `specs baixar`, `specs verificar`, `catalogo conferir`, `specs diferencas` só em PR que muda `specs.lock.json` (escrevendo em `$GITHUB_STEP_SUMMARY`), `dotnet test --collect:"XPlat Code Coverage"`, `cobertura conferir` e `docker build .`; `SPECS_TOKEN` opcional; cache de `.specs/` pela chave do commit

**Checkpoint**: T047 a T050 passam. O ambiente sobe com um comando e a saúde responde.

---

## Phase 8: Polish & Cross-Cutting Concerns

- [ ] T058 [P] Atualizar `README.md` da raiz com a seção "Rodar local" apontando para [quickstart.md](quickstart.md) e a estrutura de `src/`, `tools/` e `tests/`
- [ ] T059 [P] Registrar em `docs/07-gerenciamento/sequencia-de-specs.md` que a spec 001 foi implementada, e a regra da proteção do branch `main` (o job do CI é obrigatório) em `docs/08-operacao/README.md`
- [ ] T060 Rodar o [quickstart.md](quickstart.md) inteiro numa máquina limpa, incluindo as provas do hash adulterado, da tabela alterada e dos testes sem Docker, e anotar o tempo de subida (SC-006: menos de 10 minutos)
- [ ] T061 Rodar a varredura dos termos proibidos em todos os arquivos alterados e na mensagem de commit (princípio X) antes de cada commit

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Phase 1)**: sem dependência.
- **Foundational (Phase 2)**: depende do Setup. Bloqueia todas as histórias.
- **US1 (Phase 3)**: depende da Foundational. É o MVP.
- **US2 (Phase 4)**: depende de US1 (usa os tipos públicos e o catálogo carregado: T022, T027).
- **US3 (Phase 5)**: depende de US1 (T027). Pode correr em paralelo com US2.
- **US4 (Phase 6)**: depende de US1 (T023, gerar catálogo em memória). Pode correr em paralelo com US2 e US3.
- **US5 (Phase 7)**: os testes de arquitetura (T047), a cobertura (T050, T053), o compose (T054), o Dockerfile (T055) e o Gherkin (T056) só dependem do Setup. A saúde (T048, T051, T052) depende de US1 (`ICatalogo.Pronto`). O CI (T057) vem por último, depois de todos os comandos da ferramenta existirem.
- **Polish (Phase 8)**: depois de todas as histórias.

### Within Each User Story

- Os testes primeiro, falhando. Depois os tipos, depois a lógica, depois a ferramenta.
- O checkpoint de cada fase só fecha com os testes da fase passando.

### Parallel Opportunities

- Setup: T002, T003, T004, T006 e T007 em paralelo, depois de T001.
- Foundational: T010, T011, T012 e T014 em paralelo, depois de T009.
- US1: T016 a T020 em paralelo; T022 em paralelo com T021.
- US2: T028 a T032 em paralelo; T036 em paralelo com T033 a T035.
- US3: T038 a T041 em paralelo, depois de T037.
- Depois de US1: US2, US3 e US4 podem seguir em paralelo, em arquivos diferentes, exceto `CatalogoCarregado.cs`, que US2 (T035) e US3 (T042, T043) tocam: fazer essas três tarefas em sequência.
- US5: T047, T049, T050, T054, T055 e T056 podem começar logo depois do Setup.

---

## Parallel Example: User Story 1

```text
Tarefa: "Escrever VerificarSpecsTests.cs (T016)"
Tarefa: "Escrever GerarCatalogoTests.cs (T017)"
Tarefa: "Escrever CatalogoEmbutidoTests.cs (T018)"
Tarefa: "Escrever GrupoTests.cs (T019)"
Tarefa: "Escrever CatalogoIgualAoDoSimuladorTests.cs (T020)"
```

## Parallel Example: User Story 2

```text
Tarefa: "Escrever NormalizacaoDeUrlTests.cs (T028)"
Tarefa: "Escrever IdentificacaoDeEndpointTests.cs (T029)"
Tarefa: "Escrever LiteralVenceParametroTests.cs (T030)"
Tarefa: "Escrever TodasAsOperacoesTests.cs (T031)"
Tarefa: "Escrever IdentificacaoConcorrenteTests.cs (T032)"
```

---

## Implementation Strategy

### MVP First (User Story 1 Only)

1. Fase 1 (Setup) e Fase 2 (Foundational).
2. Fase 3 (US1): catálogo gerado, conferido por hash e carregado sem rede.
3. **Parar e validar:** `specs verificar`, `catalogo conferir` e T016 a T020.

### Incremental Delivery

1. Setup + Foundational + US1: o catálogo existe.
2. US2: a identificação, que é o que a spec 003 (captura) precisa.
3. US3: a tabela oficial com teste, que é o que a spec 005 (TPM e cota) precisa.
4. US4: o relatório da troca de commit.
5. US5: o ambiente local, a saúde e o CI completo. Os itens de US5 que só dependem do Setup podem entrar antes, para o CI já proteger as outras histórias.

### Contagem

| Fase | Tarefas |
|---|---|
| Setup | 8 (T001–T008) |
| Foundational | 7 (T009–T015) |
| US1 | 12 (T016–T027) |
| US2 | 9 (T028–T036) |
| US3 | 7 (T037–T043) |
| US4 | 3 (T044–T046) |
| US5 | 11 (T047–T057) |
| Polish | 4 (T058–T061) |
| **Total** | **61** |
