---

description: "Lista de tarefas da spec 001: fundação e catálogo"
---

# Tasks: Fundação e catálogo

**Input**: documentos de `specs/001-fundacao-e-catalogo/`: [plan.md](plan.md), [spec.md](spec.md), [research.md](research.md), [data-model.md](data-model.md), [contracts/](contracts/) e [quickstart.md](quickstart.md).

**Tests**: obrigatórios. A constituição manda escrever o teste primeiro (princípio VII), com 100% de cobertura no domínio e 80% no total, e rodar os cenários de [catalogo.feature](../../docs/01-requisitos/gherkin/catalogo.feature) no CI. Em cada história, as tarefas de teste vêm antes do código e precisam **falhar** antes da implementação.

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

- [X] T001 Criar `global.json` com SDK `10.0.100` e `rollForward: latestFeature`, e `Directory.Build.props` com `net10.0`, `Nullable enable`, `ImplicitUsings enable`, `LangVersion latest`, `TreatWarningsAsErrors true`, `AnalysisLevel latest-recommended`, `EnforceCodeStyleInBuild true`, `InvariantGlobalization true` e `ManagePackageVersionsCentrally true`, iguais aos do Simulator ([R17](research.md#r17-versões))
- [X] T002 [P] Criar `Directory.Packages.props` com as versões do Simulator: `Microsoft.OpenApi` e `Microsoft.OpenApi.YamlReader` 3.11.0, `MongoDB.Driver` 3.13.0, `StackExchange.Redis` 2.9.32, `OpenTelemetry.Extensions.Hosting` e `OpenTelemetry.Exporter.OpenTelemetryProtocol` 1.20.1, `OpenTelemetry.Instrumentation.AspNetCore` 1.20.2, `xunit.v3` 3.2.2, `xunit.runner.visualstudio` 3.1.5, `Microsoft.NET.Test.Sdk` 18.11.0, `Reqnroll.xunit.v3` 3.3.4, `coverlet.collector` 10.1.0, `Microsoft.AspNetCore.Mvc.Testing` 10.0.14, `Microsoft.Extensions.TimeProvider.Testing` 10.11.0, `Testcontainers.MongoDb` e `Testcontainers.Redis` 4.16.0, `JsonSchema.Net` 9.6.0, `OpenTelemetry.Exporter.InMemory` 1.20.1 e `NetArchTest.Rules` 1.3.2
- [X] T003 [P] Criar `.editorconfig` (estilo C# do Simulator, fim de linha `lf`) e `.gitattributes` com `* text=auto` e `src/OpenFinance.Coletor.Catalogo/Recursos/*.json text eol=lf` e `config/*.json text eol=lf`
- [X] T004 [P] Atualizar `.gitignore` com `bin/`, `obj/`, `.specs/`, `TestResults/` e `coverage*.xml`
- [X] T005 Criar os nove projetos de `src/` com o `.csproj` e as referências do [C4 — Código](../../docs/02-arquitetura/c4/C4-codigo.md): `OpenFinance.Coletor.Dominio` (sem referência), `OpenFinance.Coletor.Catalogo` (sem referência a projeto), `OpenFinance.Coletor.Contrato` (sem referência), `OpenFinance.Coletor.Pseudonimo` (sem referência), `OpenFinance.Coletor.Captura` (→ Contrato, Catalogo, Pseudonimo), `OpenFinance.Coletor.Coleta` (→ Captura, Dominio, Catalogo, Pseudonimo), `OpenFinance.Coletor.Infra` (→ Dominio), `OpenFinance.Coletor.Operacao` (→ Dominio; `FrameworkReference Microsoft.AspNetCore.App`) e `OpenFinance.Coletor.Host` (SDK Web; → Coleta, Operacao, Infra)
- [X] T006 [P] Criar `tools/OpenFinance.Coletor.Ferramentas/OpenFinance.Coletor.Ferramentas.csproj` (console; → Catalogo; pacotes `Microsoft.OpenApi` e `Microsoft.OpenApi.YamlReader`) com `Program.cs` que despacha `specs baixar|verificar|diferencas`, `catalogo gerar|conferir` e `cobertura conferir`, e `Opcoes.cs` que lê `--nome valor`, como no Simulator
- [X] T007 [P] Criar os quatro projetos de teste com `tests/Directory.Build.props` (pacotes `xunit.v3`, `xunit.runner.visualstudio`, `Microsoft.NET.Test.Sdk` e `coverlet.collector`): `tests/OpenFinance.Coletor.Testes.Unidade` (→ Catalogo, Ferramentas, Operacao, Host; `JsonSchema.Net`), `tests/OpenFinance.Coletor.Testes.Integracao` (→ Host; `Microsoft.AspNetCore.Mvc.Testing`, `Testcontainers.MongoDb`, `Testcontainers.Redis`, `OpenTelemetry.Exporter.InMemory`), `tests/OpenFinance.Coletor.Testes.Arquitetura` (→ todos os projetos de `src/`; `NetArchTest.Rules`) e `tests/OpenFinance.Coletor.Testes.Aceitacao` (→ Catalogo, Ferramentas; `Reqnroll.xunit.v3`)
- [X] T008 Criar `OpenFinance.Coletor.slnx` com todos os projetos de `src/`, `tools/` e `tests/`, e conferir `dotnet build OpenFinance.Coletor.slnx -warnaserror` sem aviso

**Checkpoint**: a solução compila, vazia.

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: o travamento, a tabela oficial e o download das specs, que o catálogo de todas as histórias usa.

**⚠️ CRITICAL**: nenhuma história começa antes desta fase.

- [X] T009 Copiar `specs.lock.json` do Simulator para a raiz, sem mudança: `repositorio` `marcelosotto/open-finance-specs`, `commit` `7bdb9c1a6c4c265d7aabcdbc662f94c61718135e`, `catalogo` `contracts/expansion/catalog.json` e os 15 `contratos` com `id`, `caminhoLocal` e `sha256` ([R2](research.md#r2-formato-do-arquivo-de-travamento))
- [X] T010 [P] Copiar `config/tabela-de-endpoints.json` do Simulator para `config/tabela-de-endpoints.json` (75 endpoints, `fonte` F02 de 30/10/2026, `timeoutSegundos` 15, `tps` 300, `excluidas` vazia), validando contra [tabela-de-endpoints.schema.json](contracts/tabela-de-endpoints.schema.json) ([R6](research.md#r6-tabela-oficial))
- [X] T011 [P] Ligar o Gherkin em `tests/OpenFinance.Coletor.Testes.Aceitacao/`: `reqnroll.json` com `language` `pt`, e no `.csproj` um `<None Include="../../docs/01-requisitos/gherkin/catalogo.feature" Link="Features/catalogo.feature" />` com o gerador do Reqnroll; cada cenário de [catalogo.feature](../../docs/01-requisitos/gherkin/catalogo.feature) fica pendente (falhando) até os passos da sua história existirem ([R16](research.md#r16-gherkin-no-ci))
- [X] T012 [P] Escrever o teste `tests/OpenFinance.Coletor.Testes.Unidade/Catalogo/TravaDasSpecsTests.cs`: travamento válido é lido; arquivo ausente, JSON inválido, campo faltando, `commit` fora de `^[0-9a-f]{40}$`, `sha256` fora de `^[0-9a-f]{64}$` e `id` repetido falham com mensagem que nomeia o problema (edge case "travamento ausente ou malformado")
- [X] T013 Implementar `TravaDasSpecs` e `ContratoTravado` em `src/OpenFinance.Coletor.Catalogo/Travamento/TravaDasSpecs.cs` e o leitor com as validações de T012 em `src/OpenFinance.Coletor.Catalogo/Travamento/LeitorDeTrava.cs` (classes `internal`, com `InternalsVisibleTo` para `OpenFinance.Coletor.Ferramentas`, `OpenFinance.Coletor.Testes.Unidade` e `OpenFinance.Coletor.Testes.Aceitacao`)
- [X] T014 [P] Escrever o teste `tests/OpenFinance.Coletor.Testes.Unidade/Ferramentas/BaixarSpecsTests.cs` com `HttpMessageHandler` falso que devolve um `tar.gz` de teste: grava em `.specs/{commit}/` só o `catalog.json` e os YAML travados; 404 dá "commit {commit} não encontrado em {repositorio}" e saída 1; outro erro HTTP dá saída 1 com o status; `SPECS_TOKEN` vira `Authorization: Bearer` só quando existe
- [X] T015 Implementar `specs baixar` em `tools/OpenFinance.Coletor.Ferramentas/Comandos/BaixarSpecs.cs`, baixando `https://codeload.github.com/{repositorio}/tar.gz/{commit}` com `System.Formats.Tar` e `GZipStream` ([contrato da ferramenta](contracts/ferramenta-de-build.md))

**Checkpoint**: `specs baixar` grava os 15 YAML do commit fixado em `.specs/7bdb9c1…/`, e o Reqnroll acha os cenários de `catalogo.feature`.

---

## Phase 3: User Story 1 - Catálogo das APIs a partir das specs fixadas (Priority: P1) 🎯 MVP

**Goal**: o catálogo compacto gerado das specs fixadas, conferido por hash, embutido no projeto `Catalogo` e carregado sem rede.

**Independent Test**: rodar `specs verificar` e `catalogo conferir`, e carregar `CatalogoEmbutido.Carregar()` sem rede: toda operação das specs fixadas aparece com API, família, grupo, versão, método e template.

### Tests for User Story 1 ⚠️

- [X] T016 [P] [US1] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Ferramentas/VerificarSpecsTests.cs`: pasta íntegra dá saída 0 e "15 contratos conferidos"; arquivo com hash diferente, arquivo faltando e arquivo sobrando dão saída 1, uma linha por arquivo com o `caminhoLocal` e, na divergência, os dois hashes (FR-002, SC-003)
- [X] T017 [P] [US1] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Ferramentas/GerarCatalogoTests.cs` com dois YAML mínimos de teste: cada operação sai com `api` = `id` do travamento, `versao` = `info.version`, `versaoNaUrl` = último segmento de `servers[0].url`, `prefixo` = caminho de `servers[0].url`, `metodo` em maiúsculas e `caminho` = chave de `paths`; saída ordenada por `api`, `caminho` e `metodo`, UTF-8 sem BOM e `\n`; spec sem `servers`, prefixo fora de `^/open-banking/[a-z0-9-]+/v\d+$` e operação repetida (`api + metodo + caminho`) falham nomeando a spec
- [X] T018 [P] [US1] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Catalogo/CatalogoEmbutidoTests.cs`: `CatalogoEmbutido.Carregar()` devolve `Pronto = true`, `Commit` = o do travamento, e para cada linha da tabela uma operação com a mesma chave e `Familia` = `secao`; recurso ausente ou inválido dá `Pronto = false` com `Problemas` preenchido e sem exceção (G8)
- [X] T019 [P] [US1] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Catalogo/GrupoTests.cs`: cada `secao` da tabela mapeia para o grupo do [glossário](../../docs/01-requisitos/glossario.md) (Consentimento, Recursos, Dados Cadastrais, Contas, Cartão de Crédito, Operações de Crédito, Investimentos, Câmbio); `secao` sem grupo falha nomeando a seção
- [X] T020 [P] [US1] Copiar o `specs.lock.json` e o `config/tabela-de-endpoints.json` do Simulator para `tests/OpenFinance.Coletor.Testes.Unidade/Catalogo/dados/simulador/` como cópias de referência, e escrever `tests/OpenFinance.Coletor.Testes.Unidade/Catalogo/CatalogoIgualAoDoSimuladorTests.cs`: o travamento e a tabela do Coletor são iguais às cópias do Simulator (byte a byte, depois de normalizar o fim de linha); o `commit` do `catalogo.json` é igual ao do `specs.lock.json`; e o conjunto de chaves `api + metodo + caminho` do catálogo é igual ao conjunto das linhas da tabela mais as `excluidas` (SC-001, SC-005)
- [X] T021 [P] [US1] Escrever os passos dos cenários RN90 de `catalogo.feature` ("O catálogo vem das specs fixadas por commit", "O catálogo funciona sem rede" e "Spec adulterada quebra o build") em `tests/OpenFinance.Coletor.Testes.Aceitacao/Passos/CatalogoPassos.cs`, chamando `CatalogoEmbutido.Carregar()` e o comando `specs verificar` sobre uma pasta de teste

### Implementation for User Story 1

- [X] T022 [US1] Implementar `specs verificar` em `tools/OpenFinance.Coletor.Ferramentas/Comandos/VerificarSpecs.cs`, com `ConferenciaDeHash` (`divergentes`, `faltando`, `sobrando`, `ok`) em `src/OpenFinance.Coletor.Catalogo/Travamento/ConferenciaDeHash.cs`
- [X] T023 [P] [US1] Criar os tipos públicos de [interface-do-catalogo.md](contracts/interface-do-catalogo.md) em `src/OpenFinance.Coletor.Catalogo/`: `ICatalogo.cs`, `OperacaoDoCatalogo.cs` (com `Endpoint => Prefixo + Caminho`), `ClasseDoEndpoint.cs`, `ClasseDeFrequencia.cs` (`Alta`, `MediaAlta`, `Media`, `Baixa`), `Tpm.cs` (`Fixo(int)`, `FaixaQca`, `NaoDefinido`) e `EndpointIdentificado.cs`
- [X] T024 [US1] Implementar `catalogo gerar` em `tools/OpenFinance.Coletor.Ferramentas/Comandos/GerarCatalogo.cs`, lendo os YAML de `.specs/{commit}/` com `Microsoft.OpenApi.YamlReader` e escrevendo `src/OpenFinance.Coletor.Catalogo/Recursos/catalogo.json` no formato de [catalogo.schema.json](contracts/catalogo.schema.json) (`formato` 1, `repositorio`, `commit`, `operacoes`)
- [X] T025 [US1] Implementar `catalogo conferir` em `tools/OpenFinance.Coletor.Ferramentas/Comandos/ConferirCatalogo.cs`: gera em memória e compara com o arquivo versionado; diferença dá saída 1 com "Catálogo desatualizado: rode `catalogo gerar`" e a lista de operações diferentes
- [X] T026 [US1] Rodar `specs baixar` e `catalogo gerar` e versionar `src/OpenFinance.Coletor.Catalogo/Recursos/catalogo.json`; embutir no `.csproj` de `Catalogo` como `EmbeddedResource` o `catalogo.json` e, por link, `config/tabela-de-endpoints.json`
- [X] T027 [US1] Implementar a leitura dos recursos com `System.Text.Json` (gerador de fonte, sem reflexão) em `src/OpenFinance.Coletor.Catalogo/Leitura/LeitorDeRecursos.cs`, e o mapa `secao` → grupo em `src/OpenFinance.Coletor.Catalogo/Dominio/Grupos.cs`
- [X] T028 [US1] Implementar `CatalogoCarregado` (estados Pronto e Falho do [modelo de dados](data-model.md#estados)) em `src/OpenFinance.Coletor.Catalogo/Dominio/CatalogoCarregado.cs` e `CatalogoEmbutido.Carregar()` em `src/OpenFinance.Coletor.Catalogo/CatalogoEmbutido.cs`, juntando operação e tabela pela chave `api + metodo + caminho` = `contrato + metodo + caminho`; `TimeoutComum` = `timeoutSegundos`

**Checkpoint**: T016 a T020 passam. O catálogo carrega sem rede e tem as operações dos 15 contratos.

---

## Phase 4: User Story 2 - Identificar o endpoint de uma chamada (Priority: P1)

**Goal**: `ICatalogo.Identificar(metodo, url)` devolve o template oficial, ou desconhecido, sem exceção.

**Independent Test**: passar URLs reais (com identificadores, query string e prefixo de servidor) e conferir o template, a versão, a família e o `unknownEndpoint` de cada uma.

### Tests for User Story 2 ⚠️

- [X] T029 [P] [US2] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Catalogo/NormalizacaoDeUrlTests.cs`: esquema, host (em qualquer caixa), porta, query string, fragmento, barra final e prefixo antes de `/open-banking/` são ignorados; segmentos com `%` são decodificados; URL sem `/open-banking/`, nula, vazia ou malformada não lança exceção (G1, G4)
- [X] T030 [P] [US2] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Catalogo/IdentificacaoDeEndpointTests.cs` com os exemplos de [interface-do-catalogo.md](contracts/interface-do-catalogo.md#exemplos) e os cenários da US2: `GET https://srv.exemplo/open-banking/accounts/v2/accounts/abc-123/transactions?page=2` → `/open-banking/accounts/v2/accounts/{accountId}/transactions`, `ApiVersion` `v2`, `Family` `Contas`; `/accounts` de Contas e de Cartão resolvem cada um pela sua API, e `/contracts` de Empréstimo (`loans`) e de Financiamento (`financings`) também (G6); `v9` dá desconhecido (G7); método que não existe no caminho dá desconhecido; desconhecido tem `Endpoint` `""` e `UnknownEndpoint = true` (FR-008)
- [X] T031 [P] [US2] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Catalogo/LiteralVenceParametroTests.cs` com um catálogo de teste que tem `/x/transactions-current` e `/x/{id}`: a URL `/x/transactions-current` resolve para o literal (FR-009, G5)
- [X] T032 [P] [US2] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Catalogo/TodasAsOperacoesTests.cs`: para cada operação do catálogo embutido, monta uma URL com valores de exemplo nos parâmetros, um prefixo de servidor (`https://srv.exemplo/gw/x`) e uma query string, e confere que 100% resolvem para o próprio template; e uma lista de URLs fora do catálogo sai 100% desconhecida (SC-004)
- [X] T033 [P] [US2] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Catalogo/IdentificacaoConcorrenteTests.cs`: 8 threads chamando `Identificar` 10.000 vezes cada dão sempre o mesmo resultado (G2)
- [X] T034 [P] [US2] Escrever os passos dos cenários RN04 de `catalogo.feature` (identificação pelo template, caminho fixo antes do parâmetro e URL desconhecida) em `tests/OpenFinance.Coletor.Testes.Aceitacao/Passos/IdentificacaoPassos.cs`

### Implementation for User Story 2

- [X] T035 [US2] Implementar a normalização da URL em `src/OpenFinance.Coletor.Catalogo/Dominio/NormalizadorDeUrl.cs` (sem regex; devolve os segmentos depois de `/open-banking/` ou "sem casamento")
- [X] T036 [US2] Implementar a árvore de segmentos por prefixo e método em `src/OpenFinance.Coletor.Catalogo/Dominio/ArvoreDeCaminhos.cs`: montada uma vez na carga, imutável, literal antes de parâmetro em cada nível ([R5](research.md#r5-algoritmo-de-identificação))
- [X] T037 [US2] Implementar `Identificar` em `CatalogoCarregado` (`src/OpenFinance.Coletor.Catalogo/Dominio/CatalogoCarregado.cs`), devolvendo `EndpointIdentificado` com `Endpoint`, `Api`, `ApiVersion`, `Family`, `Group`, `FrequencyClass` (`alta`, `media-alta`, `media`, `baixa`), `Classe` e `UnknownEndpoint`; no estado Falho, sempre desconhecido; qualquer exceção interna vira desconhecido (G1)
- [X] T038 [P] [US2] Criar o benchmark de linha de base `tests/OpenFinance.Coletor.Testes.Unidade/Catalogo/IdentificacaoDesempenhoTests.cs`, que mede a mediana e o p99 de `Identificar` sobre a lista de T032 e só registra o resultado na saída do teste (a meta de [RNF01](../../docs/01-requisitos/requisitos.md#rnf01) é cobrada na spec 003)

**Checkpoint**: T029 a T033 passam. O endpoint de qualquer URL do catálogo sai certo, e o resto sai desconhecido.

---

## Phase 5: User Story 3 - Tabela oficial de frequência e limites por endpoint (Priority: P1)

**Goal**: cada endpoint traz classe, TPM, limite mensal, SLA e o timeout de 15 s da F02, com um teste que quebra o CI na divergência.

**Independent Test**: rodar `dotnet test --filter TabelaOficial`; mudar um valor de propósito e conferir a falha nomeando endpoint e campo.

### Tests for User Story 3 ⚠️

- [X] T039 [US3] Criar o arquivo esperado da F02 em `tests/OpenFinance.Coletor.Testes.Unidade/Catalogo/dados/f02-30-10-2026.json`, no mesmo esquema da tabela, a partir da captura de 30/10/2026 da [F02](../../docs/00-visao-geral/referencias.md#f02) (ponto de partida: o arquivo do Simulator)
- [X] T040 [P] [US3] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Catalogo/TabelaOficialTests.cs`: para cada operação, confere `frequencia`, `tpm`, `limiteMensal` e `slaMs` da classe embutida contra o arquivo esperado, e `TimeoutComum` = 15 s; a falha diz "{metodo} {contrato}{caminho}: campo {campo} é {valor}, a F02 diz {esperado}" (FR-013, SC-002)
- [X] T041 [P] [US3] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Catalogo/CoberturaDaTabelaTests.cs`: operação sem linha na tabela e linha sem operação falham nomeando a chave, salvo se a chave está em `excluidas` com `motivo` não vazio; exclusão com `motivo` vazio falha (FR-014)
- [X] T042 [P] [US3] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Catalogo/TpmTests.cs`: `tpm` número vira `Tpm.Fixo`, `null` vira `Tpm.NaoDefinido` e `"faixa-qca"` vira `Tpm.FaixaQca`; um endpoint com `"faixa-qca"` vem marcado como dependente dos consentimentos ativos (US3, cenário 4); valor de outro tipo falha a carga
- [X] T043 [P] [US3] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Catalogo/TabelaValidaTests.cs` com `JsonSchema.Net`, lendo os esquemas direto de `specs/001-fundacao-e-catalogo/contracts/` (sem cópia): o `specs.lock.json` passa em [specs-lock.schema.json](contracts/specs-lock.schema.json), o `catalogo.json` em [catalogo.schema.json](contracts/catalogo.schema.json), e o `config/tabela-de-endpoints.json` passa no esquema [tabela-de-endpoints.schema.json](contracts/tabela-de-endpoints.schema.json) (`timeoutSegundos` 15, `frequencia` em `alta`, `media-alta`, `media`, `baixa`, `slaMs` ≥ 1), e a chave `contrato + metodo + caminho` é única (FR-012)
- [X] T044 [P] [US3] Escrever os passos dos cenários RN91 de `catalogo.feature` (tabela oficial, endpoint sem linha e TPM "Faixa QCA") em `tests/OpenFinance.Coletor.Testes.Aceitacao/Passos/TabelaOficialPassos.cs`

### Implementation for User Story 3

- [X] T045 [US3] Implementar a leitura da tabela e a conversão de `tpm` em `src/OpenFinance.Coletor.Catalogo/Dominio/TabelaDeEndpoints.cs`, e `ClasseDe(operacao)` em `CatalogoCarregado`
- [X] T046 [US3] Fazer `CatalogoCarregado` ficar Falho, com o problema em `Problemas`, quando houver operação sem classe fora de `excluidas` (o teste de T041 cobre o CI; aqui é a proteção em tempo de execução)

**Checkpoint**: T040 a T043 passam. Mudar um `slaMs` quebra o teste com endpoint e campo.

---

## Phase 6: User Story 4 - Atualizar a versão das specs com conferência no CI (Priority: P2)

**Goal**: um PR que troca o commit mostra as operações novas, alteradas e removidas.

**Independent Test**: rodar `specs diferencas` com dois travamentos e conferir o relatório; adulterar um hash e ver o build falhar.

### Tests for User Story 4 ⚠️

- [X] T047 [P] [US4] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Ferramentas/DiferencasTests.cs` com dois catálogos de teste: operação só no novo sai em "novas"; só no base, em "removidas"; mesma chave com `versao` ou `prefixo` diferente, em "alteradas" com antes e depois; o Markdown traz `commitBase`, `commitNovo` e as três listas; travamento inválido dá saída 1 (FR-006)
- [X] T048 [P] [US4] Escrever os passos do cenário UC11 "A troca de commit mostra o que mudou" de `catalogo.feature` em `tests/OpenFinance.Coletor.Testes.Aceitacao/Passos/TrocaDeCommitPassos.cs`, com dois catálogos de teste

### Implementation for User Story 4

- [X] T049 [US4] Implementar `DiferencaEntreVersoes` em `src/OpenFinance.Coletor.Catalogo/Travamento/DiferencaEntreVersoes.cs` e o comparador em `src/OpenFinance.Coletor.Catalogo/Travamento/ComparadorDeVersoes.cs`
- [X] T050 [US4] Implementar `specs diferencas --base --novo --resumo` em `tools/OpenFinance.Coletor.Ferramentas/Comandos/DiferencasDasSpecs.cs`: baixa os dois commits (reaproveitando `BaixarSpecs`), gera os dois catálogos em memória e escreve o relatório em Markdown no arquivo de `--resumo`

**Checkpoint**: T047 passa. O relatório sai certo com dois commits.

---

## Phase 7: User Story 5 - Fundação: solução, execução local e portões de CI (Priority: P2)

**Goal**: o ambiente sobe com um comando, a saúde responde, as fronteiras são verificadas e o CI bloqueia o merge.

**Independent Test**: `docker compose up -d --wait` numa máquina limpa; os testes de integração e de arquitetura; um PR que derruba a cobertura fica vermelho.

### Tests for User Story 5 ⚠️

- [X] T051 [P] [US5] Escrever `tests/OpenFinance.Coletor.Testes.Arquitetura/FronteirasTests.cs` com NetArchTest, uma regra por linha da tabela do [C4 — Código](../../docs/02-arquitetura/c4/C4-codigo.md): `Dominio` não depende de nenhum `OpenFinance.Coletor.*`; `Pseudonimo` não depende de nenhum `OpenFinance.Coletor.*`; `Contrato` não depende de nenhum `OpenFinance.Coletor.*`; `Catalogo` e `Captura` não dependem de `MongoDB`, `StackExchange.Redis`, `ClickHouse`, `Microsoft.AspNetCore` nem `Microsoft.OpenApi` (G9); `Captura` não depende de `Coleta`, `Infra` nem `Dominio`; e a mensagem nomeia o tipo que viola (US5, cenário 4)
- [X] T052 [P] [US5] Escrever `tests/OpenFinance.Coletor.Testes.Integracao/Infraestrutura/ContainersFixture.cs` (fixture de coleção que sobe MongoDB e Redis com Testcontainers e, se o Docker não responde, lança `InvalidOperationException("infraestrutura indisponível: …")`, sem `Skip`) e `tests/OpenFinance.Coletor.Testes.Integracao/Saude/SaudeTests.cs` com `WebApplicationFactory`: `/saude/vivo` dá 200; `/saude/pronto` dá 200 com MongoDB, Redis e catálogo prontos; com o Redis parado, `/saude/pronto` dá 503 em `application/problem+json` nomeando o Redis, e `/saude/vivo` continua 200; com os exportadores em memória de `OpenTelemetry.Exporter.InMemory`, uma chamada a `/saude/pronto` gera um trace, uma métrica de requisição HTTP e um log (FR-017, FR-020, [OpenAPI](../../openapi/coletor-operacao.yaml))
- [X] T053 [P] [US5] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Host/ConfiguracaoTests.cs`: sem `Coletor:Mongo:Conexao` ou `Coletor:Redis:Conexao`, a subida falha com `OptionsValidationException` nomeando a chave (`ValidateOnStart`); `Coletor:Papeis` aceita `coleta`, `operacao` ou os dois; `TimeProvider` registrado é `TimeProvider.System` e pode ser trocado por `FakeTimeProvider` nos testes (FR-019, FR-021)
- [X] T054 [P] [US5] Escrever `tests/OpenFinance.Coletor.Testes.Unidade/Ferramentas/CoberturaTests.cs` com relatórios Cobertura de teste: domínio com 99,9% de linhas ou ramos dá saída 1 nomeando as classes; total abaixo de 80% dá saída 1; 100% e 80% dão saída 0 (FR-018, SC-007)

### Implementation for User Story 5

- [X] T055 [US5] Implementar a saúde em `src/OpenFinance.Coletor.Operacao/Saude/RotasDeSaude.cs` (`MapGet("/saude/vivo")` e `MapGet("/saude/pronto")`, sem autenticação, fora de `/api/v1`, [RN85](../../docs/01-requisitos/regras-de-negocio.md#rn85)) e os checks em `src/OpenFinance.Coletor.Operacao/Saude/` (`ping` no MongoDB, `PING` no Redis e `ICatalogo.Pronto`), com o 503 em `problem+json` trazendo o estado de cada item
- [X] T056 [US5] Implementar o `Host` em `src/OpenFinance.Coletor.Host/Program.cs`: opções `ColetorOptions` (`Papeis`, `Mongo:Conexao`, `Redis:Conexao`) com `ValidateOnStart`, `TimeProvider.System`, `ICatalogo` singleton por `CatalogoEmbutido.Carregar()`, clientes `IMongoClient` e `IConnectionMultiplexer`, OpenTelemetry (logs, métricas e traces, exportador OTLP configurado por `OTEL_EXPORTER_OTLP_ENDPOINT`), e as rotas de saúde; `appsettings.json` sem segredo
- [X] T057 [US5] Implementar `cobertura conferir` em `tools/OpenFinance.Coletor.Ferramentas/Comandos/ConferirCobertura.cs` ([R11](research.md#r11-cobertura)): domínio = assembly `OpenFinance.Coletor.Dominio` e namespace `OpenFinance.Coletor.Catalogo.Dominio`
- [X] T058 [P] [US5] Criar `docker-compose.yml` na raiz com `mongodb` (imagem 8.x, replica set de um nó), `redis` (7.x), `clickhouse` (`clickhouse/clickhouse-server`) e `redpanda` (`redpandadata/redpanda`, modo dev), todos com `healthcheck`, e o perfil `coletor` com o `Host` na porta 8080 e as variáveis `Coletor__Mongo__Conexao` e `Coletor__Redis__Conexao` ([R13](research.md#r13-ambiente-local))
- [X] T059 [P] [US5] Criar `Dockerfile` multi-stage do `Host` (SDK 10 para build, `aspnet:10.0` para execução, usuário sem privilégio)
- [X] T060 [US5] Criar `.github/workflows/ci.yml` (job `portoes`, nome "Portões de qualidade") com a ordem de [ferramenta-de-build.md](contracts/ferramenta-de-build.md#ordem-no-ci): restore, `dotnet format --verify-no-changes`, build `-warnaserror`, `specs baixar`, `specs verificar`, `catalogo conferir`, `specs diferencas` só em PR que muda `specs.lock.json` (escrevendo em `$GITHUB_STEP_SUMMARY`), `dotnet test --collect:"XPlat Code Coverage"` (inclui os cenários de `catalogo.feature`), `cobertura conferir` e `docker build .`; `SPECS_TOKEN` opcional; cache de `.specs/` pela chave do commit

**Checkpoint**: T051 a T054 passam. O ambiente sobe com um comando e a saúde responde.

---

## Phase 8: Polish & Cross-Cutting Concerns

- [X] T061 [P] Atualizar `README.md` da raiz com a seção "Rodar local" apontando para [quickstart.md](quickstart.md) e a estrutura de `src/`, `tools/` e `tests/`
- [X] T062 [P] Registrar em `docs/07-gerenciamento/sequencia-de-specs.md` que a spec 001 foi implementada, e a regra da proteção do branch `main` (o job do CI é obrigatório) em `docs/08-operacao/README.md`
- [ ] T063 Configurar a proteção do branch `main` no GitHub exigindo o job "Portões de qualidade" de `.github/workflows/ci.yml` antes do merge (US5, cenário 2). **Feito pelo dono do repositório**, porque muda o repositório remoto; a tarefa só fecha com a confirmação dele
- [X] T064 Rodar o [quickstart.md](quickstart.md) inteiro numa máquina limpa, incluindo as provas do hash adulterado, da tabela alterada e dos testes sem Docker, e anotar o tempo de subida (SC-006: menos de 10 minutos)
- [X] T065 Rodar a varredura dos termos proibidos em todos os arquivos alterados e na mensagem de commit (princípio X) antes de cada commit

---

## Notas da implementação

O comportamento das tarefas foi entregue como descrito. Onde o arquivo ou o detalhe mudou:

- **Tipos públicos (T023):** ficaram juntos em `src/OpenFinance.Coletor.Catalogo/Tipos.cs`, e não um arquivo por tipo.
- **Leitura dos recursos (T027, T045):** a leitura do catálogo e da tabela usa `JsonDocument` e `Utf8JsonWriter`, também sem reflexão, em `src/OpenFinance.Coletor.Catalogo/Leitura/LeitorDeRecursos.cs`. Os modelos internos estão em `Dominio/Modelos.cs`.
- **Testes agrupados:** normalização, identificação e caminho fixo (T029 a T031) estão em `IdentificacaoDeEndpointTests.cs`; todas as operações, threads e desempenho (T032, T033, T038) em `TodasAsOperacoesTests.cs`; tabela, TPM e esquemas (T040 a T043) em `TabelaOficialTests.cs`; download e verificação (T014, T016) em `BaixarEVerificarSpecsTests.cs`.
- **Saúde (T055, T056):** a rota e a interface `IVerificacaoDeProntidao` estão em `Operacao`. As verificações do MongoDB e do Redis ficaram em `Infra/Saude/Verificacoes.cs`, que é onde o C4 põe MongoDB e Redis; a do catálogo, no `Host`. Por isso `Infra` referencia `Operacao`, e `Operacao` não referencia nenhum banco.
- **Papéis (T053, T056):** `Coletor:Papeis` vazio liga os dois papéis. O vinculador de configuração soma listas, então o padrão não pode vir preenchido.
- **Portas locais (T058):** os padrões no host são próprios do Coletor (MongoDB 27117, Redis 6479, ClickHouse 18123 e 19000, Kafka 19192, Host 8180), trocáveis por `COLETOR_PORTA_*`, para não colidir com outros projetos na mesma máquina.
- **Prova sem Docker (T052):** a fixture aceita `COLETOR_DOCKER_ENDPOINT`. Apontada para um endereço que não existe, os 4 testes de integração falham com "infraestrutura indisponível" e nenhum é pulado.
- **Cobertura nesta máquina:** o Smart App Control do Windows bloqueia as DLLs instrumentadas pelo coverlet. `tools/cobertura-no-docker.sh` roda o pipeline do CI num contêiner Linux: 157 testes verdes, 100% de linhas e ramos no domínio e 89% no total.
- **Telemetria (T052):** o teste espera a telemetria por até 5 s, porque o ASP.NET Core encerra a atividade e a métrica do pedido depois de a resposta chegar ao cliente.
- **Pendente:** T063 (proteção do branch `main`) é do dono do repositório.

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Phase 1)**: sem dependência.
- **Foundational (Phase 2)**: depende do Setup. Bloqueia todas as histórias.
- **US1 (Phase 3)**: depende da Foundational. É o MVP.
- **US2 (Phase 4)**: depende de US1 (usa os tipos públicos e o catálogo carregado: T023, T028).
- **US3 (Phase 5)**: depende de US1 (T028). Pode correr em paralelo com US2.
- **US4 (Phase 6)**: depende de US1 (T024, gerar catálogo em memória). Pode correr em paralelo com US2 e US3.
- **US5 (Phase 7)**: os testes de arquitetura (T051), a cobertura (T054, T057), o compose (T058) e o Dockerfile (T059) só dependem do Setup. A saúde (T052, T055, T056) depende de US1 (`ICatalogo.Pronto`). O CI (T060) vem por último, depois de todos os comandos da ferramenta existirem.
- **Polish (Phase 8)**: depois de todas as histórias.

### Within Each User Story

- Os testes primeiro, falhando. Depois os tipos, depois a lógica, depois a ferramenta.
- O checkpoint de cada fase só fecha com os testes da fase passando.

### Parallel Opportunities

- Setup: T002, T003, T004, T006 e T007 em paralelo, depois de T001.
- Foundational: T010, T011, T012 e T014 em paralelo, depois de T009.
- US1: T016 a T020 em paralelo; T023 em paralelo com T022.
- US2: T029 a T033 em paralelo; T038 em paralelo com T035 a T037.
- US3: T040 a T043 em paralelo, depois de T039.
- Depois de US1: US2, US3 e US4 podem seguir em paralelo, em arquivos diferentes, exceto `CatalogoCarregado.cs`, que US2 (T037) e US3 (T045, T046) tocam: fazer essas três tarefas em sequência.
- US5: T051, T053, T054, T058 e T059 podem começar logo depois do Setup.

---

## Parallel Example: User Story 1

```text
Tarefa: "Escrever VerificarSpecsTests.cs (T016)"
Tarefa: "Escrever GerarCatalogoTests.cs (T017)"
Tarefa: "Escrever CatalogoEmbutidoTests.cs (T018)"
Tarefa: "Escrever GrupoTests.cs (T019)"
Tarefa: "Escrever CatalogoIgualAoDoSimuladorTests.cs (T020)"
Tarefa: "Escrever CatalogoPassos.cs (T021)"
```

## Parallel Example: User Story 2

```text
Tarefa: "Escrever NormalizacaoDeUrlTests.cs (T029)"
Tarefa: "Escrever IdentificacaoDeEndpointTests.cs (T030)"
Tarefa: "Escrever LiteralVenceParametroTests.cs (T031)"
Tarefa: "Escrever TodasAsOperacoesTests.cs (T032)"
Tarefa: "Escrever IdentificacaoConcorrenteTests.cs (T033)"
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

Os cenários de `catalogo.feature` ficam vermelhos até a história de cada um terminar. A spec só fecha com todos verdes.

### Contagem

| Fase | Tarefas |
|---|---|
| Setup | 8 (T001–T008) |
| Foundational | 7 (T009–T015) |
| US1 | 13 (T016–T028) |
| US2 | 10 (T029–T038) |
| US3 | 8 (T039–T046) |
| US4 | 4 (T047–T050) |
| US5 | 10 (T051–T060) |
| Polish | 5 (T061–T065) |
| **Total** | **65** |
