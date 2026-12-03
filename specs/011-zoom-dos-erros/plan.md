# Implementation Plan: Zoom dos erros da coleta

**Spec**: [spec.md](spec.md) · **Contrato**: [openapi/coletor-operacao.yaml](../../openapi/coletor-operacao.yaml) 0.7.0

## Summary
A execução da coleta passa a dizer o endpoint e a guardar a última chamada ao proxy. O resultado leva a última falha, gravada no fluxo pelo mesmo `$set` do desfecho. A métrica `coletor.coleta.coletas` ganha as etiquetas `fluxo`, `endpoint` e `codigo`, e o ouvinte da saúde monta a chave `desfechos|...`, que o despejo leva ao hash do minuto (2 h) e ao hash da hora (49 h). O `PainelDeErros` lê os minutos e as horas, junta os fluxos afetados (uma agregação no MongoDB) e os nomes, e monta o resumo e a evolução. O 202 de recursos no prazo vira o desfecho `em_preparacao`.

## Technical Context
- .NET 10, ASP.NET Core minimal API, MongoDB, Redis, como nas specs 007 a 009.
- Nenhuma coleção nova e nenhum índice novo: a lista filtra por campos que ficam junto dos índices `lista` e `agenda`, e o volume de fluxos com falha é pequeno.

## Constitution Check
- Documentação primeiro: RN46a revista, RN46b, RN95 e RN96, F07 lida de novo, a API de operação e o contrato 0.7.0 antes do código.
- Testes antes: unidade (política, prazo do 202, corpo guardado, frases, resumo e evolução), integração (execução contra o banco falso) e aceitação (Gherkin da API e das falhas).
- Privacidade: nenhum corpo de dados guardado; o envelope de erro oficial é técnico (RN96).

## Arquivos
- Domínio: `Dominio/Coleta/PreparacaoDosRecursos.cs`, `UltimaFalha.cs` (com `CorpoDaFalha`), `ExplicacaoDoErro.cs`, `Falhas.cs` e `Paginacao.cs` (`em_preparacao`).
- Coleta: `Execucao/ExecucaoDaColeta.cs`, `Agendamento/Interfaces.cs` (`CriadoEm`, `Endpoint`, `Falha`), `MetricasDaColeta.cs`, `Saude/Contagens.cs`, `Saude/PainelDeErros.cs`, `Operacao/InterfacesDaApi.cs`.
- Infra: `Saude/ContagensRedis.cs` (hash da hora), `Saude/OuvinteDasMetricas.cs`, `Fluxos/DocumentoDaFalha.cs`, `Fluxos/RepositorioDeFluxosMongo.cs`, `Configuracao/ListaDeFluxosMongo.cs`.
- API: `Operacao/Api/RotasDaApi.cs`; composição em `Host/Saude/ComposicaoDaSaude.cs` e `Host/Operacao/ComposicaoDaOperacao.cs`.
