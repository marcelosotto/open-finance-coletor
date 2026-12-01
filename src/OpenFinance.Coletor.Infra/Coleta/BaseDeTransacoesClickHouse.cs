using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using OpenFinance.Coletor.Coleta;
using OpenFinance.Coletor.Coleta.Execucao;

namespace OpenFinance.Coletor.Infra.Coleta;

/// <summary>A seção <c>Coletor:BaseDeTransacoes</c> (RN47, ADR-004).</summary>
public sealed class OpcoesDaBaseDeTransacoes
{
    public const string Secao = "Coletor:BaseDeTransacoes";

    /// <summary>Desligada por padrão: em produção, só depois do jurídico (Q12).</summary>
    public bool Ligada { get; set; }

    public Uri? Url { get; set; }

    public string Usuario { get; set; } = "default";

    public string Senha { get; set; } = string.Empty;

    public string Banco { get; set; } = "coletor";

    public int RetencaoEmDias { get; set; } = 90;

    public override string ToString() => $"OpcoesDaBaseDeTransacoes {{ Ligada = {Ligada}, Url = {Url}, Banco = {Banco} }}";
}

/// <summary>
/// A base de transações no ClickHouse, pela interface HTTP (research R10): um registro por item de <c>data[]</c>, com o
/// pseudônimo do cliente e nunca o documento. Tabela particionada por mês, com TTL. Uma falha é contada e logada e não
/// segura a coleta. O INSERT vai como insert assíncrono: o ClickHouse junta as páginas de todas as instâncias num lote
/// e grava um part só, em vez de um part por página (ADR-004, revisão de 01/12/2026).
/// </summary>
public sealed partial class BaseDeTransacoesClickHouse(
    HttpClient cliente, OpcoesDaBaseDeTransacoes opcoes, MetricasDaColeta metricas, ILogger<BaseDeTransacoesClickHouse> log) : IBaseDeTransacoes
{
    public const string Tabela = "transacoes";

    /// <summary>
    /// O insert assíncrono, esperando o lote ser gravado: a resposta só volta depois da gravação, e uma falha do lote
    /// ainda chega aqui e é contada (RN47).
    /// </summary>
    public const string InsertAssincrono = "async_insert=1&wait_for_async_insert=1";

    public bool Ligada => opcoes.Ligada;

    /// <summary>Cria o banco e a tabela, com a partição por mês e o TTL da retenção. É idempotente.</summary>
    public async Task CriarAsync(CancellationToken cancellationToken)
    {
        await ExecutarAsync($"CREATE DATABASE IF NOT EXISTS {opcoes.Banco}", null, cancellationToken).ConfigureAwait(false);
        await ExecutarAsync(
            string.Create(CultureInfo.InvariantCulture, $"""
            CREATE TABLE IF NOT EXISTS {opcoes.Banco}.{Tabela}
            (
                transmissora LowCardinality(String),
                familia LowCardinality(String),
                fluxo LowCardinality(String),
                resourceId String,
                documentHash String,
                versaoDaChave String,
                correlationId String,
                pagina UInt32,
                coletadoEm DateTime64(3, 'UTC'),
                registro String
            )
            ENGINE = MergeTree
            PARTITION BY toYYYYMM(coletadoEm)
            ORDER BY (transmissora, familia, resourceId, coletadoEm)
            TTL toDateTime(coletadoEm) + INTERVAL {opcoes.RetencaoEmDias} DAY
            """),
            null,
            cancellationToken).ConfigureAwait(false);
    }

    public async Task GravarAsync(PaginaColetada pagina, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pagina);
        try
        {
            var linhas = Linhas(pagina);
            if (linhas.Length == 0)
            {
                return;
            }

            await ExecutarAsync($"INSERT INTO {opcoes.Banco}.{Tabela} FORMAT JSONEachRow", linhas, cancellationToken, InsertAssincrono).ConfigureAwait(false);
            metricas.PaginaNaBase("gravada");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
#pragma warning disable CA1031 // A base de transações não segura a coleta (RN47): conta e loga.
        catch (Exception erro)
#pragma warning restore CA1031
        {
            metricas.PaginaNaBase("falha");
            GravacaoFalhou(log, pagina.CorrelationId, pagina.Pagina, erro.GetType().Name);
        }
    }

    /// <summary>Uma linha JSON por item de <c>data[]</c>. Uma foto (objeto) vira uma linha.</summary>
    internal static string Linhas(PaginaColetada pagina)
    {
        using var documento = JsonDocument.Parse(pagina.Corpo);
        if (!documento.RootElement.TryGetProperty("data", out var dados))
        {
            return string.Empty;
        }

        var itens = dados.ValueKind == JsonValueKind.Array ? dados.EnumerateArray().ToList() : [dados];
        var texto = new StringBuilder();
        foreach (var item in itens)
        {
            texto.AppendLine(JsonSerializer.Serialize(new Dictionary<string, object>
            {
                ["transmissora"] = pagina.Transmissora,
                ["familia"] = pagina.Familia,
                ["fluxo"] = pagina.Fluxo,
                ["resourceId"] = pagina.ResourceId,
                ["documentHash"] = pagina.DocumentHash,
                ["versaoDaChave"] = pagina.VersaoDaChave,
                ["correlationId"] = pagina.CorrelationId,
                ["pagina"] = pagina.Pagina,
                ["coletadoEm"] = pagina.ColetadoEm.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture),
                ["registro"] = item.GetRawText(),
            }));
        }

        return texto.ToString();
    }

    private async Task ExecutarAsync(string consulta, string? corpo, CancellationToken cancellationToken, string? ajustes = null)
    {
        var endereco = new Uri(opcoes.Url!, "?query=" + Uri.EscapeDataString(consulta) + (ajustes is null ? string.Empty : "&" + ajustes));
        using var pedido = new HttpRequestMessage(HttpMethod.Post, endereco) { Content = new StringContent(corpo ?? string.Empty, Encoding.UTF8) };
        pedido.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{opcoes.Usuario}:{opcoes.Senha}")));
        using var resposta = await cliente.SendAsync(pedido, cancellationToken).ConfigureAwait(false);
        if (!resposta.IsSuccessStatusCode)
        {
            throw new HttpRequestException($"o ClickHouse respondeu {(int)resposta.StatusCode}.", null, resposta.StatusCode);
        }
    }

    [LoggerMessage(EventId = 5010, EventName = "Coleta.BaseDeTransacoesFalhou", Level = LogLevel.Error, Message = "A gravação da página {Pagina} da paginação {CorrelationId} na base de transações falhou ({Tipo}); a coleta segue")]
    private static partial void GravacaoFalhou(ILogger logger, string correlationId, int pagina, string tipo);
}

/// <summary>A base de transações desligada: não grava nada (RN47, Q12).</summary>
public sealed class BaseDeTransacoesDesligada : IBaseDeTransacoes
{
    public bool Ligada => false;

    public Task GravarAsync(PaginaColetada pagina, CancellationToken cancellationToken) => Task.CompletedTask;
}
