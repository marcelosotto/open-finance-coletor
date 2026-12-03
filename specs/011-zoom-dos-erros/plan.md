# Implementation Plan: Zoom dos erros da coleta

**Spec**: [spec.md](spec.md) · **Contrato**: [openapi/coletor-operacao.yaml](../../openapi/coletor-operacao.yaml) 0.7.0

## Summary
A execução da coleta passa a dizer o endpoint e a guardar a última chamada ao proxy. Cada coleta terminada vira uma linha na tabela `execucoes` da base de transações, no ClickHouse, com a chamada nas sem sucesso (ADR-012); o fluxo, no MongoDB, ganha só `ultimaFalhaEm`. O `PainelDeErros` agrupa e conta por hora na tabela de execuções, junta os fluxos afetados (uma agregação no MongoDB) e os nomes, e monta o resumo e a evolução. O 202 de recursos no prazo vira o desfecho `em_preparacao`.

## Technical Context
- .NET 10, ASP.NET Core minimal API, MongoDB, Redis, como nas specs 007 a 009.
- Nenhuma coleção nova no MongoDB: volume vai para o ClickHouse (premissa do usuário). A tabela `execucoes` é irmã da `transacoes`, com a mesma chave de ligar e desligar.

## Constitution Check
- Documentação primeiro: RN46a revista, RN46b, RN95 e RN96, F07 lida de novo, a API de operação e o contrato 0.7.0 antes do código.
- Testes antes: unidade (política, prazo do 202, corpo guardado, frases, resumo e evolução), integração (execução contra o banco falso) e aceitação (Gherkin da API e das falhas).
- Privacidade: nenhum corpo de dados guardado; o envelope de erro oficial é técnico (RN96).

## Arquivos
- Domínio: `Dominio/Coleta/PreparacaoDosRecursos.cs`, `UltimaFalha.cs` (com `CorpoDaFalha`), `ExplicacaoDoErro.cs`, `Falhas.cs` e `Paginacao.cs` (`em_preparacao`).
- Coleta: `Execucao/ExecucaoDaColeta.cs`, `Agendamento/Interfaces.cs` (`CriadoEm`, `Endpoint`, `Falha`), `MetricasDaColeta.cs`, `Saude/Contagens.cs`, `Saude/PainelDeErros.cs`, `Operacao/InterfacesDaApi.cs`.
- Infra: `Coleta/BaseDeTransacoesClickHouse.cs` (a tabela `execucoes`, a gravação e as leituras), `Fluxos/RepositorioDeFluxosMongo.cs` (`ultimaFalhaEm`), `Configuracao/ListaDeFluxosMongo.cs`.
- API: `Operacao/Api/RotasDaApi.cs`; composição em `Host/Saude/ComposicaoDaSaude.cs` e `Host/Operacao/ComposicaoDaOperacao.cs`.
