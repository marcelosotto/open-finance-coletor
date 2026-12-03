# Tasks: Zoom dos erros da coleta

**Tests**: obrigatórios (constituição, princípio VII).

## Phase 1: Documentação primeiro
- [X] T001 F07 relida (202 até 5 minutos, 504 depois, retry exponencial) em docs/00-visao-geral/referencias.md
- [X] T002 RN46a revista e RN46b (202 em preparação), RN95 (zoom dos erros) e RN96 (última falha) em docs/01-requisitos/regras-de-negocio.md
- [X] T003 Rotas e seção "Zoom dos erros" (C-12) em docs/01-requisitos/api-de-operacao.md
- [X] T004 Contrato 0.7.0: `/api/v1/erros`, `/api/v1/erros/evolucao`, `/api/v1/fluxos/falha`, filtros e campos novos da lista em openapi/coletor-operacao.yaml

## Phase 2: Cenários e testes
- [X] T005 Cenários do zoom e da última falha em docs/01-requisitos/gherkin/api-de-operacao.feature; do 202 e da última falha em docs/01-requisitos/gherkin/falhas-e-quarentena.feature
- [X] T006 Passos em tests/OpenFinance.Coletor.Testes.Aceitacao/Passos/OperacaoPassos.cs e FalhasPassos.cs
- [X] T007 Unidade: tests/OpenFinance.Coletor.Testes.Unidade/Dominio/Coleta/ZoomDosErrosTests.cs e Coleta/Saude/PainelDeErrosTests.cs
- [X] T008 Integração: 202 no prazo, 500 com o envelope e as repetições, corpo de dados não guardado, sucesso sem falha em tests/OpenFinance.Coletor.Testes.Integracao/Coleta/ExecucaoDaColetaTests.cs; a tabela de execuções no ClickHouse em Coleta/ExecucoesNaBaseTests.cs

## Phase 3: Código
- [X] T009 `em_preparacao` e `PreparacaoDosRecursos` no domínio; o 202 no prazo na execução
- [X] T010 Última chamada, endpoint e última falha no resultado; `ultimaFalhaEm` no fluxo
- [X] T011 Tabela `execucoes` na base de transações (ADR-012), com a gravação por coleta e as leituras do zoom; nada de volume no MongoDB nem no Redis
- [X] T012 `PainelDeErros`, `IFluxosComFalha`, `ILeituraDaUltimaFalha` e as três rotas
- [X] T013 Portões verdes (`bash tools/cobertura-no-docker.sh`)
