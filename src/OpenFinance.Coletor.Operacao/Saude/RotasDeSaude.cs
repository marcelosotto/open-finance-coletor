using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace OpenFinance.Coletor.Operacao.Saude;

/// <summary>Uma dependência que precisa responder para o Coletor estar pronto.</summary>
public interface IVerificacaoDeProntidao
{
    /// <summary>Nome mostrado na saúde, como <c>MongoDB</c>.</summary>
    string Nome { get; }

    /// <summary>Verdadeiro se a dependência responde.</summary>
    Task<bool> VerificarAsync(CancellationToken cancellationToken);
}

/// <summary>
/// <c>/saude/vivo</c> e <c>/saude/pronto</c>, sem autenticação e fora de <c>/api/v1</c>
/// (RN85, FR-020, openapi/coletor-operacao.yaml).
/// </summary>
public static partial class RotasDeSaude
{
    /// <summary>Tempo máximo de cada verificação.</summary>
    public static readonly TimeSpan TempoMaximo = TimeSpan.FromSeconds(2);

    public static IEndpointRouteBuilder MapearSaude(this IEndpointRouteBuilder rotas)
    {
        ArgumentNullException.ThrowIfNull(rotas);
        rotas.MapGet("/saude/vivo", () => Results.Ok(new { estado = "vivo" })).AllowAnonymous();
        rotas.MapGet("/saude/pronto", Pronto).AllowAnonymous();
        return rotas;
    }

    private static async Task<IResult> Pronto(
        IEnumerable<IVerificacaoDeProntidao> verificacoes, ILoggerFactory logs, CancellationToken cancellationToken)
    {
        var estados = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var verificacao in verificacoes)
        {
            estados[verificacao.Nome] = await Verificar(verificacao, cancellationToken).ConfigureAwait(false) ? "pronto" : "fora";
        }

        var fora = estados.Where(e => e.Value != "pronto").Select(e => e.Key).ToList();
        var estado = fora.Count == 0 ? "pronto" : "fora";
        var lista = string.Join(", ", fora);
        var logger = logs.CreateLogger("OpenFinance.Coletor.Saude");
        ProntidaoConsultada(logger, estado, lista);
        if (fora.Count == 0)
        {
            return Results.Ok(new { estado = "pronto", dependencias = estados });
        }

        return Results.Problem(
            statusCode: StatusCodes.Status503ServiceUnavailable,
            title: "O Coletor não está pronto",
            detail: $"Fora: {string.Join(", ", fora)}.",
            extensions: new Dictionary<string, object?> { ["dependencias"] = estados });
    }

    private static async Task<bool> Verificar(IVerificacaoDeProntidao verificacao, CancellationToken cancellationToken)
    {
        using var limite = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limite.CancelAfter(TempoMaximo);
        try
        {
            return await verificacao.VerificarAsync(limite.Token).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Qualquer falha da dependência vale como "fora".
        catch (Exception)
#pragma warning restore CA1031
        {
            return false;
        }
    }

    [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "Prontidão consultada: {Estado}. Fora: {Fora}")]
    private static partial void ProntidaoConsultada(ILogger logger, string estado, string fora);
}

/// <summary>Registro das verificações de prontidão.</summary>
public static class ServicosDeSaude
{
    public static IServiceCollection AdicionarVerificacao<T>(this IServiceCollection servicos)
        where T : class, IVerificacaoDeProntidao =>
        servicos.AddSingleton<IVerificacaoDeProntidao, T>();
}
