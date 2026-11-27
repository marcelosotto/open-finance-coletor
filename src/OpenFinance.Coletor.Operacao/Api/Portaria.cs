using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace OpenFinance.Coletor.Operacao.Api;

/// <summary>O token de serviço e o correlation id, antes das rotas (RN85, RN86, research R6).</summary>
public static partial class Portaria
{
    public static IApplicationBuilder UsarPortaria(this IApplicationBuilder app, OpcoesDaOperacao opcoes)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(opcoes);
        var esperado = Encoding.UTF8.GetBytes("Bearer " + opcoes.Token);
        var log = app.ApplicationServices.GetRequiredService<ILoggerFactory>().CreateLogger("OpenFinance.Coletor.Operacao.Api");
        return app.Use(async (contexto, proximo) =>
        {
            var correlacao = Cabecalhos.Ler(contexto, Cabecalhos.CorrelationId) ?? Guid.NewGuid().ToString("D");
            contexto.Items[Cabecalhos.CorrelationId] = correlacao;
            contexto.Response.Headers[Cabecalhos.CorrelationId] = correlacao;
            Activity.Current?.SetTag("correlation_id", correlacao);
            var caminho = contexto.Request.Path;
            if (!caminho.StartsWithSegments("/api/v1", StringComparison.Ordinal) && !caminho.StartsWithSegments("/swagger", StringComparison.Ordinal))
            {
                await proximo(contexto).ConfigureAwait(false);
                return;
            }

            var recebido = Encoding.UTF8.GetBytes(contexto.Request.Headers.Authorization.ToString());
            if (!CryptographicOperations.FixedTimeEquals(recebido, esperado))
            {
                Recusado(log, caminho.Value ?? string.Empty, correlacao);
                await Problemas.Criar(contexto, StatusCodes.Status401Unauthorized, "Não autenticado", "o pedido precisa do token de serviço (RN85).")
                    .ExecuteAsync(contexto).ConfigureAwait(false);
                return;
            }

            using (log.BeginScope(new Dictionary<string, object> { ["CorrelationId"] = correlacao }))
            {
                await proximo(contexto).ConfigureAwait(false);
            }
        });
    }

    [LoggerMessage(EventId = 6001, EventName = "Operacao.TokenRecusado", Level = LogLevel.Warning, Message = "Pedido sem token de serviço válido em {Caminho} ({CorrelationId})")]
    private static partial void Recusado(ILogger logger, string caminho, string correlationId);
}
