# Tasks: API do back-office

**Input**: Design documents from `specs/008-api-do-back-office/`

**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/interfaces-da-api.md, quickstart.md

**Tests**: pedidos pela constituição (princípio VII): os testes de cada história vêm antes do código.

## Format: `[ID] [P?] [Story] Description`

## Phase 1: Setup

- [X] T001 Adicionar `Swashbuckle.AspNetCore.SwaggerUI` em `Directory.Packages.props` e no `src/OpenFinance.Coletor.Operacao/OpenFinance.Coletor.Operacao.csproj`; referenciar `OpenFinance.Coletor.Coleta` no `Operacao`; embutir `openapi/coletor-operacao.yaml` como recurso do `Operacao`; conferir que o teste de arquitetura continua proibindo MongoDB e Redis no `Operacao`
- [X] T002 [P] Ligar `docs/01-requisitos/gherkin/api-de-operacao.feature` no `tests/OpenFinance.Coletor.Testes.Aceitacao/OpenFinance.Coletor.Testes.Aceitacao.csproj`

## Phase 2: Foundational

- [X] T003 [P] Testes de unidade em `tests/OpenFinance.Coletor.Testes.Unidade/Dominio/Configuracao/`: validação de cada seção (cota 0 a 100 com teto ≤ parada; filtro com métodos conhecidos, status 100 a 599 e início ≤ fim; semáforo maior que zero com amarelo < vermelho; coleta maior que zero, fração ≤ 1, timeout ≤ 15; destinos só canais conhecidos), `EtagDaVersao` (`"7"`, sem aspas, `*`, texto) e `Cursor` (ida e volta, rota errada, lixo)
- [X] T004 Implementar `Secoes`, os valores, `ValidacaoDasSecoes`, `ErroDeCampo`, `EtagDaVersao` e `Cursor` em `src/OpenFinance.Coletor.Dominio/Configuracao/`
- [X] T005 [P] Testes de integração do repositório genérico em `tests/OpenFinance.Coletor.Testes.Integracao/Configuracao/RepositorioDeSecoesTests.cs`: semente única, gravação condicional, histórico com `chave`, `acao`, `perfil`, `aprovador` e `propostaId`, corrida de duas gravações na mesma versão (uma ganha), e a seção `fluxos` da spec 006 lida igual
- [X] T006 Implementar `IRepositorioDeSecoes`, `SecaoGravada` e `Autoria` em `src/OpenFinance.Coletor.Coleta/Configuracao/` e `RepositorioDeSecoesMongo` em `src/OpenFinance.Coletor.Infra/Configuracao/`, com `RepositorioDaConfiguracaoMongo` da spec 006 passando a usá-lo; índice `{chave:1, em:-1, _id:-1}` em `historico`
- [X] T007 [P] Testes de unidade de `ReleituraDasSecoes` e `ConfiguracaoViva<T>` em `tests/OpenFinance.Coletor.Testes.Unidade/Coleta/Configuracao/`: semente com o valor do serviço (frações da cota viram %), troca em até um intervalo, valor inválido no banco mantém o último válido e loga, banco fora do ar mantém o último
- [X] T008 Implementar `ConfiguracaoViva<T>`, `ReleituraDasSecoes` (com as transmissoras desligadas) e os conversores da configuração do serviço em `src/OpenFinance.Coletor.Coleta/Configuracao/`; registrar em todos os papéis em `src/OpenFinance.Coletor.Host/`
- [X] T009 [P] Testes de unidade dos middlewares e filtros em `tests/OpenFinance.Coletor.Testes.Unidade/Operacao/`: token ausente, errado e certo (comparação em tempo constante), `X-Correlation-Id` gerado e devolvido, escrita sem `X-Usuario` ou `X-Motivo` → 422 com os nomes em `errors`, mapeamento das exceções para 404, 409, 412, 422, 428 e 503 em problem+json com `correlationId`
- [X] T010 Implementar em `src/OpenFinance.Coletor.Operacao/Api/`: `OpcoesDaOperacao` (`Coletor:Operacao`, token obrigatório), middlewares de token e correlação, filtro de escrita, leitura de `limite` e `cursor`, conversão das exceções em problem+json; `ComposicaoDaOperacao` em `src/OpenFinance.Coletor.Host/Operacao/` com `TryAdd` dos serviços (research R10)

**Checkpoint**: seções no MongoDB relidas a cada 30 s; a API tem autenticação, correlação e erros.

## Phase 3: User Story 1 - Regras comuns e Swagger (P1) 🎯 MVP

- [X] T011 [P] [US1] Testes de integração em `tests/OpenFinance.Coletor.Testes.Integracao/Operacao/RegrasComunsTests.cs` com `WebApplicationFactory`: 401 em `/api/v1/saude` e `/swagger`, `/saude/pronto` sem token, correlação, `/swagger/coletor-operacao.yaml` servido com o token
- [X] T012 [P] [US1] Teste de contrato em `tests/OpenFinance.Coletor.Testes.Integracao/Operacao/ContratoTests.cs`: cada rota e método do YAML existe no serviço e vice-versa (FR-022)
- [X] T013 [US1] Implementar `MapearApi` e a Swagger UI em `src/OpenFinance.Coletor.Operacao/Api/RotasDaApi.cs` e `src/OpenFinance.Coletor.Operacao/Swagger/`, mapeadas no papel `operacao` em `src/OpenFinance.Coletor.Host/Composicao.cs`

## Phase 4: User Story 2 - Consulta de consentimentos (P1)

- [X] T014 [P] [US2] Testes de integração em `tests/OpenFinance.Coletor.Testes.Integracao/Operacao/ConsultaDeConsentimentosTests.cs`: por `documentHashes` em duas versões, por `accountHashes`, por `consentId`, `rejection` oficial, dois critérios e nenhum → 422, vazio → 200, paginação sem repetir, nome da transmissora cadastrada, nenhum log com o hash; e 100 mil consentimentos em até 1 s (SC-002)
- [X] T015 [US2] Implementar `IConsultaDeConsentimentos` em `src/OpenFinance.Coletor.Coleta/Operacao/` e `ConsultaDeConsentimentosMongo` em `src/OpenFinance.Coletor.Infra/Operacao/` (research R4)
- [X] T016 [US2] Rota `POST /api/v1/consentimentos/consultas` em `src/OpenFinance.Coletor.Operacao/Api/RotasDeConsultas.cs`, sem log do corpo

## Phase 5: User Story 3 - Configuração por seção (P1)

- [X] T017 [P] [US3] Testes de integração em `tests/OpenFinance.Coletor.Testes.Integracao/Operacao/ConfiguracaoTests.cs`: `GET` com `ETag`, `PUT` com `"7"` → 200 e `"8"`, `"6"` → 412, sem → 428, 422 por campo em cada seção, seção desconhecida → 404, histórico com os cabeçalhos e ordem, semente na versão 1, a seção `fluxos` pela mesma rota
- [X] T018 [P] [US3] Testes de integração da aplicação em `tests/OpenFinance.Coletor.Testes.Integracao/Configuracao/AplicacaoDasSecoesTests.cs`: o teto novo da cota usado por `LimitesNoRedis`, o filtro novo usado pelo gateway, o semáforo novo pelo painel, o teto e o lease novos pelo laço, sem reiniciar
- [X] T019 [US3] Implementar `IServicoDeSecoes` em `src/OpenFinance.Coletor.Coleta/Configuracao/ServicoDeSecoes.cs` (delega `fluxos` à spec 006) e as rotas `GET/PUT /configuracao/{secao}` e `GET /configuracao/historico` em `src/OpenFinance.Coletor.Operacao/Api/RotasDeConfiguracao.cs`, com `IHistoricoDaConfiguracao` em `src/OpenFinance.Coletor.Infra/Configuracao/HistoricoMongo.cs`
- [X] T020 [US3] Ligar os consumidores às `ConfiguracaoViva`: `LimitesNoRedis`, `ClienteDoProxy`, `ExecucaoDaColeta`, `LacoDaTransmissora`, `PainelDeSaude` e um `IFiltroMqdAtual` novo no gateway (`src/OpenFinance.Coletor.Host/Gateway/ComposicaoDoGateway.cs`)

## Phase 6: User Story 4 - Fluxos parados (P2)

- [X] T021 [P] [US4] Testes de integração em `tests/OpenFinance.Coletor.Testes.Integracao/Operacao/FluxosTests.cs`: lista com filtros e cursor, reativação de `f-1`, `f-2`, `f-3` → `reativado`, `nao_reativavel`, `nao_encontrado`, 0 e 501 ids → 422, auditoria com perfil, aprovador e proposta, da mais nova para a mais antiga
- [X] T022 [US4] Paginação em `IFluxosDaOperacao` e campos novos de `FluxoDaOperacao`; `Perfil`, `Aprovador`, `PropostaId` em `PedidoDeReativacao`, `RegistroDeAuditoria` e `AuditoriaMongo`; `NaoEncontrado`; `ILeituraDaAuditoria` em `src/OpenFinance.Coletor.Infra/Fluxos/AuditoriaMongo.cs`; ajustar a ferramenta `fluxos` em `tools/OpenFinance.Coletor.Ferramentas/Comandos/Fluxos.cs`
- [X] T023 [US4] Rotas `GET /fluxos`, `POST /fluxos/reativacoes` e `GET /auditoria` em `src/OpenFinance.Coletor.Operacao/Api/RotasDeFluxos.cs`

## Phase 7: User Story 5 - Transmissoras (P2)

- [X] T024 [P] [US5] Testes de integração em `tests/OpenFinance.Coletor.Testes.Integracao/Operacao/TransmissorasTests.cs`: cadastro 201 com `"1"`, repetido 409, `PATCH` com 412, 428 e 404, histórico; e no laço, a transmissora desligada fora do claim e de volta quando ligada
- [X] T025 [US5] Implementar `ITransmissoras` em `src/OpenFinance.Coletor.Coleta/Operacao/` e `TransmissorasMongo` em `src/OpenFinance.Coletor.Infra/Operacao/` (gravando em `transmissoras`, lida pela saúde da spec 007); o laço pula a desligada
- [X] T026 [US5] Rotas `GET/POST /transmissoras` e `GET/PATCH /transmissoras/{organisationId}` em `src/OpenFinance.Coletor.Operacao/Api/RotasDeTransmissoras.cs`

## Phase 8: User Story 6 - Saúde e alertas (P2)

- [X] T027 [P] [US6] Testes de integração em `tests/OpenFinance.Coletor.Testes.Integracao/Operacao/SaudeTests.cs`: a saúde igual à do `PainelDeSaude`, série de 24 h e 25 h (422), alertas por nível e estado com cursor
- [X] T028 [US6] Cursor em `IAlertas.ListarAsync`; rotas `GET /saude`, `GET /saude/series` e `GET /alertas` em `src/OpenFinance.Coletor.Operacao/Api/RotasDeSaude.cs`

## Phase 9: Aceitação e acabamento

- [X] T029 Passos de `api-de-operacao.feature` em `tests/OpenFinance.Coletor.Testes.Aceitacao/Passos/OperacaoPassos.cs`, com a captura de logs e traces para RN88
- [X] T030 [P] `docker-compose.yml`: `Coletor__Operacao__Token` e `Coletor__Operacao__CanaisDeAlerta` no serviço `coletor`
- [X] T031 [P] Docs: `docs/04-dados/modelo-de-dados.md`, `docs/08-operacao/README.md`, `README.md`, `docs/07-gerenciamento/sequencia-de-specs.md`
- [X] T032 Pipeline completo no contêiner (`bash tools/cobertura-no-docker.sh`), formato, e o quickstart contra o compose

## Dependencies

- Setup → Foundational → US1 → (US2, US3, US4, US5, US6 em qualquer ordem) → Fase 9.
- T020 depende de T008; T025 depende de T008 (desligadas na releitura).

## Implementation Strategy

MVP: Fases 1 a 3 (API protegida e servindo o contrato). Depois, US2 e US3 (os pedidos P1), e US4 a US6, que reaproveitam serviços das specs 006 e 007.
