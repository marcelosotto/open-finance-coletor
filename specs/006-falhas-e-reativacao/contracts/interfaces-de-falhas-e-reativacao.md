# Contrato: interfaces de falhas e reativação

**Spec**: [spec.md](spec.md) | **Modelo**: [data-model.md](../data-model.md)

## Domínio (`OpenFinance.Coletor.Dominio.Coleta`)

```csharp
public sealed record ReacaoAoDesfecho(int FalhasSeguidas, DateTimeOffset? ProximoVencimento, string? EstadoNovo, string? Motivo);

public static class PoliticaDeDesfecho
{
    public const int FalhasParaQuarentena = 5;
    // sorteio em [-1, 1]; vencimentoDaExecucao é o que a execução já calculou (Retry-After, mês seguinte)
    public static ReacaoAoDesfecho Aplicar(string desfecho, int falhasAnteriores, DateTimeOffset agora,
        DateTimeOffset? vencimentoDaExecucao, double sorteio);
    public static TimeSpan Espera(int falhasAnteriores); // 5 min, 30 min, 2 h, 6 h, 24 h
}

public static class CodigosDeErro
{
    public static IReadOnlyList<string> Ler(ReadOnlySpan<byte> corpo); // errors[].code, vazio se fora do formato
    public static bool TemEnvelopeDoOpenFinance(ReadOnlySpan<byte> corpo);
}
```

`DesfechoDaColeta` ganha `ParametroInvalido`, `RecursoIndisponivelTemporario` e `RecursoIndisponivel`.

## Agendamento (`OpenFinance.Coletor.Coleta.Agendamento`)

- `FluxoPego` ganha `int FalhasSeguidas = 0`.
- `ResultadoDaExecucao` ganha `string? CodigoDeErro = null`.
- `IRepositorioDeFluxos.GravarResultadoAsync(FluxoPego, ResultadoDaExecucao, ReacaoAoDesfecho, DateTimeOffset, CancellationToken)` grava tudo com a cerca.

## Reativação (`OpenFinance.Coletor.Coleta.Operacao`)

```csharp
public sealed record FiltroDeFluxos(string? Transmissora, string? Familia, string? Estado, IReadOnlyList<string>? Ids);
public sealed record PedidoDeReativacao(FiltroDeFluxos Filtro, string? Usuario, string? Motivo, string CorrelationId);
public sealed record ResultadoDaReativacao(string FluxoId, string Resultado); // reativado | nao_reativavel | consentimento_revogado | consentimento_nao_autorizado | sem_resposta

public interface IReativacaoDeFluxos
{
    // PedidoInvalidoException sem usuário ou motivo
    Task<IReadOnlyList<ResultadoDaReativacao>> ReativarAsync(PedidoDeReativacao pedido, CancellationToken cancellationToken);
}

public interface IConsentimentoNaTransmissora
{
    Task<string?> EstadoAsync(string consentId, string transmissora, CancellationToken cancellationToken); // nulo: sem resposta
}

public interface IAuditoria
{
    Task GravarAsync(RegistroDeAuditoria registro, CancellationToken cancellationToken);
}
```

`IRepositorioDeFluxos` ganha `ListarAsync(FiltroDeFluxos, int teto, ...)` e `ReativarAsync(id, estadoEsperado, estadoNovo, agora, ...)` (condicional ao estado; devolve se mudou).

## Configuração (`OpenFinance.Coletor.Coleta.Fluxos`)

```csharp
public sealed record VersaoDaConfiguracao(long Versao, ConfiguracaoDeFluxos Valor, DateTimeOffset AtualizadoEm);
public sealed record MudancaDeConfiguracao(long VersaoLida, ConfiguracaoDeFluxos Nova, string? Usuario, string? Motivo, string CorrelationId);

public interface IRepositorioDaConfiguracao
{
    Task<VersaoDaConfiguracao?> LerAsync(CancellationToken cancellationToken);
    Task<bool> SemearAsync(ConfiguracaoDeFluxos inicial, DateTimeOffset agora, CancellationToken cancellationToken);
    Task<bool> GravarAsync(MudancaDeConfiguracao mudanca, DateTimeOffset agora, CancellationToken cancellationToken); // falso: versão mudou
}

public interface IConfiguracaoDosFluxos
{
    // valida (spec 004 + RN17 + versões do catálogo); PedidoInvalidoException com os motivos
    Task<VersaoDaConfiguracao> MudarAsync(MudancaDeConfiguracao mudanca, CancellationToken cancellationToken);
}
```

`ConfiguracaoDeFluxos` ganha `IReadOnlyList<string> VersoesDesligadas`. A `ConfiguracaoDeFluxosDoMongo` implementa `IConfiguracaoDeFluxosAtual` com a releitura.

## Ferramenta de operação

```
fluxos listar        [--transmissora <id>] [--familia <f>] [--estado em_quarentena|bloqueado] [--mongo <conexão>]
fluxos reativar      [--transmissora <id>] [--familia <f>] [--estado ...] [--fluxo <id>]... --usuario <u> --motivo <m> [--mongo ...] [--proxy <url>] [--token <t>]
fluxos configuracao  [--mongo ...]
fluxos configurar    --arquivo <config.json> --versao <n> --usuario <u> --motivo <m> [--mongo ...]
```

Saída de `fluxos reativar`: uma linha por fluxo, `<id> <resultado>`, e o total. Código de saída 0 com todos reativados, 2 com alguma recusa, 1 com o pedido recusado.
