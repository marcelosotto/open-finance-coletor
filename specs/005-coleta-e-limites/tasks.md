---

description: "Lista de tarefas da spec 005: coleta e limites"
---

# Tasks: Coleta e limites

**Input**: os documentos em `specs/005-coleta-e-limites/`: [plan.md](plan.md), [spec.md](spec.md), [research.md](research.md), [data-model.md](data-model.md), [contracts/](contracts/) e [quickstart.md](quickstart.md).

**Tests**: obrigatórios (princípio VII), com 100% no domínio e 80% no total. `cota-e-limites.feature`, `paginacao.feature` e os cenários `@spec-005` rodam no CI. Em cada história, os testes vêm antes do código.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: pode rodar em paralelo.
- **[Story]**: US1 a US6 da [spec](spec.md).

## Regras que valem para todas as tarefas

- **Anonimato (princípio X):** nada de nome real de instituição nem do fornecedor. Os bancos (Banco Estável, Banco Lento, Banco Restritivo, Banco Instável) e os clientes são fictícios.
- **Tempo:** hora e espera só por `TimeProvider`.
- **Privacidade:** o token do proxy nunca vai para log, exceção, evento ou banco. Documento e conta em claro não vão para lugar nenhum.
- **Cobertura:** os laços do domínio usam índice, para os ramos ficarem em 100%.

---

## Phase 1: Setup

- [X] T001 Acrescentar `Testcontainers.ClickHouse` a `Directory.Packages.props` e ao projeto de integração. Ligar `cota-e-limites.feature` e `paginacao.feature` no projeto de aceitação
- [X] T002 [P] Criar `tests/Compartilhado/Coleta/BancoFalso.cs`, no formato do proxy do Simulator ([R13](research.md#r13-banco-falso-nos-testes)): transações, faturas, pagamentos e recursos paginados, com o `links.next` no endereço do banco; 429, 423, 529, 5xx, timeout, 422 de chave e 401 programáveis por página; e as requisições recebidas. Criar também `EmissorDeTokenFalso.cs`, um emissor OAuth2 com validade curta e refresh
- [X] T003 [P] No `docker-compose.yml`: no perfil `simulator`, a coleta e o gateway apontam para `http://simulator:8080/proxy`, e o serviço `coletor` ganha `Coletor__Coleta__Proxy__Token` fixo e `Coletor__BaseDeTransacoes__*` ligada no ClickHouse do compose
- [X] T004 Conferir o build sem aviso

## Phase 2: Foundational

- [X] T005 [P] Escrever os testes de unidade do domínio em `tests/OpenFinance.Coletor.Testes.Unidade/Dominio/Coleta/`, cobrindo:
  - a janela: sem data coberta, D-6, mais antiga, foto e faturas;
  - as rotas e os filtros de cada família:fluxo, com a versão desligada;
  - a `ProximaPagina`: `next` absoluto, relativo, do Simulator e sem `/open-banking/`;
  - os desfechos e o próximo vencimento de cada um;
  - as faixas de TPM pelo QCA;
  - os tetos e a periodicidade contra a cota;
  - o mês de Brasília e o início do mês seguinte;
  - o resumo da paginação.
- [X] T006 Implementar `Janela`, `RotasDaColeta`, `ProximaPagina`, `DesfechoDaColeta`, `FaixaDeTpm`, `TetosDaCota`, `MesDaCota` e `ResumoDaPaginacao` em `src/OpenFinance.Coletor.Dominio/Coleta/`
- [X] T007 Criar as interfaces de [interfaces-da-coleta-ativa.md](contracts/interfaces-da-coleta-ativa.md) em `src/OpenFinance.Coletor.Coleta/Execucao/Interfaces.cs` e `IContagemDeConsumo` na `Captura`. O `ResultadoDaExecucao` ganha o próximo vencimento, a data coberta e o `correlationId`, e o `FluxoPego` ganha a `DataCoberta`. O `RepositorioDeFluxosMongo` grava o vencimento e a data coberta do resultado, e as métricas da coleta ganham os instrumentos da FR-024
- [X] T008 Ajustar o `MontadorDeEventos` para aceitar o `correlationId` e a origem `coleta`, com teste

---

## Phase 3: US1 - Coletar um fluxo de dados pelo proxy (P1) 🎯 MVP

- [X] T009 [P] [US1] Testes de integração do `ClienteDoProxy` e dos tokens: o token vai no `Authorization`; o `TokenOAuth2` renova antes de vencer, uma vez só com várias chamadas ao mesmo tempo; um 401 invalida o token e pede um novo uma vez; o timeout de 15 s vira 408
- [X] T010 [US1] Implementar `ClienteDoProxy`, `TokenFixo` e `TokenOAuth2` em `src/OpenFinance.Coletor.Infra/Coleta/`
- [X] T011 [P] [US1] Testes de integração da `ExecucaoDaColeta` contra o banco falso, o MongoDB e o envio durável com os ingestores falsos:
  - janela e URL;
  - 3 páginas com os eventos, o `correlationId` e um `x-fapi-interaction-id` novo em cada uma;
  - o `next` seguido pelo proxy;
  - a data coberta só com o aceite;
  - a coleta interrompida recomeça da página 1;
  - o token no `Authorization` e em nenhuma saída.
- [X] T012 [US1] Implementar a `ExecucaoDaColeta` (`IExecucaoDeFluxo`), a `Paginacao` e a `EsperaDoAceite` em `src/OpenFinance.Coletor.Coleta/Execucao/`, e registrar no `ComposicaoDaColeta` com as opções validadas
- [X] T013 [US1] Ligar os passos de RN10, RN13 a RN16 e RN19 (agendamento), de RN05a e RN92 (captura) e de RN16 (envio), tirando `@spec-005` desses cenários

## Phase 4: US2 - Consultar a API de Recursos (P1)

- [X] T014 [P] [US2] Teste de integração: o fluxo `recursos` chama a API de Recursos pelo proxy, pagina e aplica; um recurso que fica indisponível sai da fila
- [X] T015 [US2] Implementar o ramo `recursos` da execução, com a `AplicacaoDeRecursos` da spec 004

## Phase 5: US3 - TPM (P1)

- [X] T016 [P] [US3] Testes de integração do `LimiteDeTrafegoRedis`: 3 instâncias param em 900 por minuto; endpoints diferentes não dividem a ficha; o minuto seguinte libera; o freio de 529 reduz e expira
- [X] T017 [US3] Implementar `LimiteDeTrafegoRedis` e `QcaMongo` em `src/OpenFinance.Coletor.Infra/Coleta/`. A execução pede a ficha antes de cada requisição, inclusive nas repetições, e trata o 429 e o 529
- [X] T018 [US3] Ligar os passos de RN30 a RN32, RN36, RN38 e RN39 de `cota-e-limites.feature`

## Phase 6: US4 - Cota (P1)

- [X] T019 [P] [US4] Testes de integração da `CotaRedis`: os tetos de 20% e 70%; a reserva concorrente nunca passa do teto; a confirmação e a devolução; o mês na chave
- [X] T020 [US4] Implementar `CotaRedis` (script Lua) e `ContagemDeConsumoRedis`. A execução reserva antes da primeira página, confirma no 2XX, devolve sem 2XX e trata o 423
- [X] T021 [US4] O `ProcessadorDeCaptura` chama a `IContagemDeConsumo` para os 2XX de tráfego em endpoints com limite, com o teste de integração do gateway
- [X] T022 [US4] A validação da configuração de fluxos recusa a periodicidade acima da cota (RN17), com o catálogo
- [X] T023 [US4] Ligar os passos de RN33 a RN35 e RN37 de `cota-e-limites.feature` e de RN17 de `agendamento-e-lease.feature`

## Phase 7: US5 - Paginação (P1)

- [X] T024 [P] [US5] Testes de integração: o banco com no máximo 500 por página; o teto de duração; o 422 de chave; 500 duas vezes e depois sucesso; timeout 4 vezes; o 429 numa página seguinte; a repetição sem cota; o resumo sem total declarado
- [X] T025 [US5] Completar a `Paginacao` com as repetições, o teto e o resumo
- [X] T026 [US5] Ligar os passos de `paginacao.feature` e o exemplo `@spec-005` de `envio-aos-ingestores.feature`

## Phase 8: US6 - Base de transações (P2)

- [X] T027 [P] [US6] Testes de integração com o ClickHouse do Testcontainers: a tabela é criada com partição e TTL; uma página é gravada com o pseudônimo; desligada, nada é gravado; uma falha é contada e a coleta segue; a partição vencida sai
- [X] T028 [US6] Implementar `BaseDeTransacoesClickHouse` e a criação da tabela na subida
- [X] T029 [US6] Ligar o passo de RN47 de `privacidade.feature`

## Phase 9: Polish

- [X] T030 [P] Teste de privacidade: depois de uma coleta, percorrer os eventos, o MongoDB, o Redis, o ClickHouse e os logs e achar 0 documentos, contas ou tokens em claro (SC-005)
- [X] T031 [P] Teste de memória: uma paginação de 100 páginas não aumenta a memória (SC-004)
- [X] T032 [P] Atualizar `docs/08-operacao/README.md` com as métricas e os alertas da coleta, e o README
- [X] T033 Rodar o pipeline no contêiner Linux e o `dotnet format`
- [X] T034 Rodar o quickstart com o Simulator, se o merge dele já tiver acontecido. Rodou contra o Simulator com o organisationId em UUID: 3 consentimentos entraram pela conferência, os fluxos `recursos` e de transações terminaram em sucesso, a data coberta avançou, o PCM e o MQD receberam os eventos com a origem `coleta`, a cota ganhou uma chave por conta e a base de transações recebeu 2255 registros, sem documento, conta ou token em claro
- [X] T035 Varrer o diff e as mensagens pelos termos proibidos antes de cada commit

## Dependencies

- O Setup e a Foundational vêm antes de tudo.
- A US1 é o MVP. A US2, a US3 e a US4 dependem da execução da US1. A US5 completa a paginação da US1. A US6 depende só da página da US1.
