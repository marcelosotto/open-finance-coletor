using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using OpenFinance.Coletor.Coleta;
using OpenFinance.Coletor.Coleta.Execucao;
using OpenFinance.Coletor.Coleta.Operacao;
using OpenFinance.Coletor.Coleta.Saude;
using OpenFinance.Coletor.Dominio.Coleta;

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

    /// <summary>A retenção da tabela de execuções do zoom dos erros (ADR-012).</summary>
    public int RetencaoDasExecucoesEmDias { get; set; } = 30;

    public override string ToString() => $"OpcoesDaBaseDeTransacoes {{ Ligada = {Ligada}, Url = {Url}, Banco = {Banco} }}";
}

/// <summary>
/// A base de transações no ClickHouse, pela interface HTTP (research R10): um registro por item de <c>data[]</c>, com o
/// pseudônimo do cliente e nunca o documento. Tabela particionada por mês, com TTL. Uma falha é contada e logada e não
/// segura a coleta. O INSERT vai como insert assíncrono: o ClickHouse junta as páginas de todas as instâncias num lote
/// e grava um part só, em vez de um part por página (ADR-004, revisão de 01/12/2026). A leitura do back-office pega a
/// última coleta de um recurso, com os valores como parâmetros de consulta do ClickHouse e nunca na SQL (RN47a).
/// </summary>
public sealed partial class BaseDeTransacoesClickHouse(
    HttpClient cliente, OpcoesDaBaseDeTransacoes opcoes, MetricasDaColeta metricas, ILogger<BaseDeTransacoesClickHouse> log) : IBaseDeTransacoes, ILeituraDaBaseDeTransacoes, ILeituraDasExecucoes
{
    public const string Tabela = "transacoes";

    /// <summary>A tabela irmã: uma linha por coleta terminada, com a chamada que falhou (ADR-012).</summary>
    public const string TabelaDeExecucoes = "execucoes";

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
        await ExecutarAsync(
            string.Create(CultureInfo.InvariantCulture, $"""
            CREATE TABLE IF NOT EXISTS {opcoes.Banco}.{TabelaDeExecucoes}
            (
                em DateTime64(3, 'UTC'),
                transmissora LowCardinality(String),
                familia LowCardinality(String),
                fluxo LowCardinality(String),
                endpoint LowCardinality(String),
                desfecho LowCardinality(String),
                codigo LowCardinality(String),
                contaFalha UInt8,
                fluxoId String,
                consentId String,
                resourceId String,
                correlationId String,
                temChamada UInt8,
                metodo LowCardinality(String),
                url String,
                status Nullable(UInt16),
                timeout UInt8,
                fapiInteractionId String,
                fapiRecebido String,
                repeticoes UInt8,
                inicioEm DateTime64(3, 'UTC'),
                duracaoMs Nullable(UInt32),
                errosOficiais Array(String),
                corpo String,
                corpoTruncado UInt8,
                motivoSemCorpo LowCardinality(String),
                INDEX porFluxo fluxoId TYPE bloom_filter GRANULARITY 4
            )
            ENGINE = MergeTree
            PARTITION BY toYYYYMMDD(em)
            ORDER BY (transmissora, familia, fluxo, em)
            TTL toDateTime(em) + INTERVAL {opcoes.RetencaoDasExecucoesEmDias} DAY
            """),
            null,
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Uma linha por coleta terminada, em insert assíncrono como as páginas. Uma falha é contada e não segura a coleta.</summary>
    public async Task GravarExecucaoAsync(ExecucaoRegistrada execucao, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(execucao);
        try
        {
            await ExecutarAsync($"INSERT INTO {opcoes.Banco}.{TabelaDeExecucoes} FORMAT JSONEachRow", LinhaDaExecucao(execucao), cancellationToken, InsertAssincrono).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
#pragma warning disable CA1031 // A tabela de execuções não segura a coleta, como a base de transações (RN47): conta e loga.
        catch (Exception erro)
#pragma warning restore CA1031
        {
            metricas.PaginaNaBase("execucao_falha");
            ExecucaoFalhou(log, execucao.FluxoId, erro.GetType().Name);
        }
    }

    internal static string LinhaDaExecucao(ExecucaoRegistrada e)
    {
        static string Data(DateTimeOffset em) => em.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
        var c = e.Chamada;
        return JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["em"] = Data(e.Em),
            ["transmissora"] = e.Transmissora,
            ["familia"] = e.Familia,
            ["fluxo"] = e.Fluxo,
            ["endpoint"] = e.Endpoint ?? string.Empty,
            ["desfecho"] = e.Desfecho,
            ["codigo"] = e.Codigo ?? string.Empty,
            ["contaFalha"] = e.ContaFalha ? 1 : 0,
            ["fluxoId"] = e.FluxoId,
            ["consentId"] = e.ConsentId,
            ["resourceId"] = e.ResourceId,
            ["correlationId"] = e.CorrelationId ?? string.Empty,
            ["temChamada"] = c is null ? 0 : 1,
            ["metodo"] = c?.Metodo ?? string.Empty,
            ["url"] = c?.Url ?? string.Empty,
            ["status"] = c?.Status,
            ["timeout"] = c?.Timeout == true ? 1 : 0,
            ["fapiInteractionId"] = c?.FapiInteractionId ?? string.Empty,
            ["fapiRecebido"] = c?.FapiRecebido ?? string.Empty,
            ["repeticoes"] = c?.Repeticoes ?? 0,
            ["inicioEm"] = Data(c?.InicioEm ?? e.Em),
            ["duracaoMs"] = c?.DuracaoMs,
            ["errosOficiais"] = c?.ErrosOficiais ?? [],
            ["corpo"] = c?.Corpo ?? string.Empty,
            ["corpoTruncado"] = c?.CorpoTruncado == true ? 1 : 0,
            ["motivoSemCorpo"] = c?.MotivoSemCorpo ?? string.Empty,
        }) + "\n";
    }

    private static Dictionary<string, string> Janela(DateTimeOffset de, DateTimeOffset ate) => new(StringComparer.Ordinal)
    {
        ["de"] = de.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture),
        ["ate"] = ate.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture),
    };

    private const string NaJanela = "em >= fromUnixTimestamp64Milli({de:Int64}) AND em < fromUnixTimestamp64Milli({ate:Int64})";

    private static string? Nulo(string texto) => texto.Length == 0 ? null : texto;

    private static DateTimeOffset? Instante(long ms) => ms <= 0 ? null : DateTimeOffset.FromUnixTimeMilliseconds(ms);

    public async Task<IReadOnlyList<GrupoDeExecucoes>> AgruparAsync(string? transmissora, DateTimeOffset de, DateTimeOffset ate, CancellationToken cancellationToken)
    {
        var parametros = Janela(de, ate);
        var filtro = NaJanela;
        if (transmissora is { Length: > 0 })
        {
            parametros["transmissora"] = transmissora;
            filtro += " AND transmissora = {transmissora:String}";
        }

        var linhas = await ConsultarAsync(
            $"SELECT transmissora, familia, fluxo, endpoint, desfecho, codigo, count() AS n, toUnixTimestamp64Milli(max(em)) AS ultima FROM {opcoes.Banco}.{TabelaDeExecucoes} "
            + $"WHERE {filtro} GROUP BY transmissora, familia, fluxo, endpoint, desfecho, codigo FORMAT JSONEachRow",
            parametros,
            cancellationToken).ConfigureAwait(false);
        return linhas.ConvertAll(l => new GrupoDeExecucoes(
            new ChaveDoDesfecho(
                l["transmissora"]!.GetValue<string>(),
                l["familia"]!.GetValue<string>(),
                l["fluxo"]!.GetValue<string>(),
                Nulo(l["endpoint"]!.GetValue<string>()),
                l["desfecho"]!.GetValue<string>(),
                Nulo(l["codigo"]!.GetValue<string>())),
            l["n"]!.GetValue<long>(),
            DateTimeOffset.FromUnixTimeMilliseconds(l["ultima"]!.GetValue<long>())));
    }

    public async Task<SerieDosErros> SerieAsync(FiltroDosErros filtro, DateTimeOffset de, DateTimeOffset ate, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        var parametros = Janela(de, ate);
        var onde = new StringBuilder(NaJanela);
        void Igual(string campo, string? valor)
        {
            if (valor is { Length: > 0 })
            {
                parametros[campo] = valor;
                onde.Append(CultureInfo.InvariantCulture, $" AND {campo} = {{{campo}:String}}");
            }
        }

        Igual("transmissora", filtro.Transmissora);
        Igual("familia", filtro.Familia);
        Igual("fluxo", filtro.Fluxo);
        Igual("endpoint", filtro.Endpoint);
        var erro = new StringBuilder("desfecho != 'sucesso'");
        if (filtro.Desfecho is { Length: > 0 })
        {
            parametros["desfecho"] = filtro.Desfecho;
            erro.Append(" AND desfecho = {desfecho:String}");
        }

        if (filtro.Codigo is { Length: > 0 })
        {
            parametros["codigo"] = filtro.Codigo;
            erro.Append(" AND codigo = {codigo:String}");
        }

        var linhas = await ConsultarAsync(
            $"SELECT toUnixTimestamp(toStartOfHour(em)) * 1000 AS hora, count() AS coletas, countIf(contaFalha = 1) AS comFalha, countIf({erro}) AS ocorrencias, "
            + $"toUnixTimestamp64Milli(maxIf(em, {erro})) AS ultima FROM {opcoes.Banco}.{TabelaDeExecucoes} WHERE {onde} GROUP BY hora ORDER BY hora FORMAT JSONEachRow",
            parametros,
            cancellationToken).ConfigureAwait(false);
        var horas = linhas.ConvertAll(l => new HoraDosErros(
            DateTimeOffset.FromUnixTimeMilliseconds(l["hora"]!.GetValue<long>()),
            l["coletas"]!.GetValue<long>(),
            l["comFalha"]!.GetValue<long>(),
            l["ocorrencias"]!.GetValue<long>()));
        var ultima = linhas.Where(l => l["ocorrencias"]!.GetValue<long>() > 0).Select(l => l["ultima"]!.GetValue<long>()).DefaultIfEmpty(0).Max();
        return new SerieDosErros(horas, Instante(ultima));
    }

    public async Task<UltimaFalha?> UltimaFalhaAsync(ChaveDoFluxo fluxo, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(fluxo);
        var parametros = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["fluxoId"] = fluxo.FluxoId,
            ["transmissora"] = fluxo.Transmissora,
            ["familia"] = fluxo.Familia,
            ["fluxo"] = fluxo.Fluxo,
        };
        var linhas = await ConsultarAsync(
            "SELECT toUnixTimestamp64Milli(em) AS em, desfecho, codigo, temChamada, metodo, url, endpoint, status, timeout, fapiInteractionId, fapiRecebido, correlationId, "
            + "repeticoes, toUnixTimestamp64Milli(inicioEm) AS inicio, duracaoMs, errosOficiais, corpo, corpoTruncado, motivoSemCorpo "
            + $"FROM {opcoes.Banco}.{TabelaDeExecucoes} WHERE transmissora = {{transmissora:String}} AND familia = {{familia:String}} AND fluxo = {{fluxo:String}} "
            + "AND fluxoId = {fluxoId:String} AND desfecho != 'sucesso' ORDER BY em DESC LIMIT 1 FORMAT JSONEachRow",
            parametros,
            cancellationToken).ConfigureAwait(false);
        if (linhas.Count == 0)
        {
            return null;
        }

        var l = linhas[0];
        ChamadaQueFalhou? chamada = null;
        if (l["temChamada"]!.GetValue<int>() == 1)
        {
            chamada = new ChamadaQueFalhou(
                l["metodo"]!.GetValue<string>(),
                l["url"]!.GetValue<string>(),
                Nulo(l["endpoint"]!.GetValue<string>()),
                l["status"]?.GetValue<int>(),
                l["timeout"]!.GetValue<int>() == 1,
                l["fapiInteractionId"]!.GetValue<string>(),
                Nulo(l["fapiRecebido"]!.GetValue<string>()),
                l["correlationId"]!.GetValue<string>(),
                l["repeticoes"]!.GetValue<int>(),
                DateTimeOffset.FromUnixTimeMilliseconds(l["inicio"]!.GetValue<long>()),
                l["duracaoMs"]?.GetValue<long>(),
                l["errosOficiais"]!.AsArray().Select(x => x!.GetValue<string>()).ToList(),
                Nulo(l["corpo"]!.GetValue<string>()),
                l["corpoTruncado"]!.GetValue<int>() == 1,
                Nulo(l["motivoSemCorpo"]!.GetValue<string>()));
        }

        return new UltimaFalha(DateTimeOffset.FromUnixTimeMilliseconds(l["em"]!.GetValue<long>()), l["desfecho"]!.GetValue<string>(), Nulo(l["codigo"]!.GetValue<string>()), chamada);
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

    /// <summary>
    /// A coleta com o maior <c>coletadoEm</c> do recurso e os registros dela pela página. O pseudônimo do cliente não é
    /// lido. Uma falha do ClickHouse sobe como <see cref="HttpRequestException"/>.
    /// </summary>
    public async Task<UltimaColetaGuardada> UltimaColetaAsync(RecursoNaBase recurso, int limite, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(recurso);
        const string chave = "transmissora = {transmissora:String} AND familia = {familia:String} AND fluxo = {fluxo:String} AND resourceId = {resourceId:String}";
        var parametros = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["transmissora"] = recurso.Transmissora,
            ["familia"] = recurso.Familia,
            ["fluxo"] = recurso.Fluxo,
            ["resourceId"] = recurso.ResourceId,
        };
        var ultimas = await ConsultarAsync(
            $"SELECT correlationId, toUnixTimestamp64Milli(max(coletadoEm)) AS em, count() AS total FROM {opcoes.Banco}.{Tabela} WHERE {chave} "
            + "GROUP BY correlationId ORDER BY em DESC, correlationId DESC LIMIT 1 FORMAT JSONEachRow",
            parametros,
            cancellationToken).ConfigureAwait(false);
        if (ultimas.Count == 0)
        {
            return UltimaColetaGuardada.SemRegistro;
        }

        var ultima = ultimas[0];
        var correlationId = ultima["correlationId"]!.GetValue<string>();
        parametros["correlationId"] = correlationId;
        parametros["limite"] = limite.ToString(CultureInfo.InvariantCulture);
        var registros = await ConsultarAsync(
            $"SELECT pagina, registro FROM {opcoes.Banco}.{Tabela} WHERE {chave} AND correlationId = {{correlationId:String}} "
            + "ORDER BY pagina LIMIT {limite:UInt32} FORMAT JSONEachRow",
            parametros,
            cancellationToken).ConfigureAwait(false);
        return new UltimaColetaGuardada(
            false,
            correlationId,
            DateTimeOffset.FromUnixTimeMilliseconds(ultima["em"]!.GetValue<long>()),
            ultima["total"]!.GetValue<long>(),
            registros.ConvertAll(r => new RegistroGuardado(r["pagina"]!.GetValue<int>(), r["registro"]!.GetValue<string>())));
    }

    /// <summary>
    /// O valor de um parâmetro de consulta do ClickHouse vai no formato escapado (o do TSV): a barra invertida, o tab e a
    /// quebra de linha viram sequências de escape, e o valor chega igual ao gravado.
    /// </summary>
    internal static string Escapar(string valor) =>
        valor.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("\t", "\\t", StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal)
            .Replace("\r", "\\r", StringComparison.Ordinal);

    private async Task<List<JsonObject>> ConsultarAsync(string consulta, IReadOnlyDictionary<string, string> parametros, CancellationToken cancellationToken)
    {
        // Os inteiros de 64 bits saem como número, não como texto.
        var ajustes = new StringBuilder("output_format_json_quote_64bit_integers=0");
        foreach (var (nome, valor) in parametros)
        {
            ajustes.Append("&param_").Append(nome).Append('=').Append(Uri.EscapeDataString(Escapar(valor)));
        }

        var texto = await EnviarAsync(new Uri(opcoes.Url!, "?" + ajustes), consulta, cancellationToken).ConfigureAwait(false);
        return [.. texto.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(l => JsonNode.Parse(l)!.AsObject())];
    }

    private Task<string> ExecutarAsync(string consulta, string? corpo, CancellationToken cancellationToken, string? ajustes = null) =>
        EnviarAsync(new Uri(opcoes.Url!, "?query=" + Uri.EscapeDataString(consulta) + (ajustes is null ? string.Empty : "&" + ajustes)), corpo ?? string.Empty, cancellationToken);

    private async Task<string> EnviarAsync(Uri endereco, string corpo, CancellationToken cancellationToken)
    {
        using var pedido = new HttpRequestMessage(HttpMethod.Post, endereco) { Content = new StringContent(corpo, Encoding.UTF8) };
        pedido.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{opcoes.Usuario}:{opcoes.Senha}")));
        using var resposta = await cliente.SendAsync(pedido, cancellationToken).ConfigureAwait(false);
        if (!resposta.IsSuccessStatusCode)
        {
            throw new HttpRequestException($"o ClickHouse respondeu {(int)resposta.StatusCode}.", null, resposta.StatusCode);
        }

        return await resposta.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
    }

    [LoggerMessage(EventId = 5011, EventName = "Coleta.ExecucaoNaBaseFalhou", Level = LogLevel.Error, Message = "A gravação da execução do fluxo {Fluxo} na base de transações falhou ({Tipo}); a coleta segue")]
    private static partial void ExecucaoFalhou(ILogger logger, string fluxo, string tipo);

    [LoggerMessage(EventId = 5010, EventName = "Coleta.BaseDeTransacoesFalhou", Level = LogLevel.Error, Message = "A gravação da página {Pagina} da paginação {CorrelationId} na base de transações falhou ({Tipo}); a coleta segue")]
    private static partial void GravacaoFalhou(ILogger logger, string correlationId, int pagina, string tipo);
}

/// <summary>A base de transações desligada: não grava nada e responde que está desligada na leitura (RN47, RN47a, Q12).</summary>
public sealed class BaseDeTransacoesDesligada : IBaseDeTransacoes, ILeituraDaBaseDeTransacoes, ILeituraDasExecucoes
{
    public bool Ligada => false;

    public Task GravarAsync(PaginaColetada pagina, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task GravarExecucaoAsync(ExecucaoRegistrada execucao, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task<IReadOnlyList<GrupoDeExecucoes>> AgruparAsync(string? transmissora, DateTimeOffset de, DateTimeOffset ate, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<GrupoDeExecucoes>>([]);

    public Task<SerieDosErros> SerieAsync(FiltroDosErros filtro, DateTimeOffset de, DateTimeOffset ate, CancellationToken cancellationToken) =>
        Task.FromResult(new SerieDosErros([], null));

    public Task<UltimaFalha?> UltimaFalhaAsync(ChaveDoFluxo fluxo, CancellationToken cancellationToken) => Task.FromResult<UltimaFalha?>(null);

    public Task<UltimaColetaGuardada> UltimaColetaAsync(RecursoNaBase recurso, int limite, CancellationToken cancellationToken) =>
        Task.FromResult(UltimaColetaGuardada.BaseDesligada);
}
