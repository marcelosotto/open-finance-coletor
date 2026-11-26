using System.Globalization;
using MongoDB.Driver;
using OpenFinance.Coletor.Coleta.Saude;
using OpenFinance.Coletor.Dominio.Saude;
using OpenFinance.Coletor.Infra.Saude;
using StackExchange.Redis;

namespace OpenFinance.Coletor.Ferramentas.Comandos;

/// <summary>
/// Os comandos da saúde (UC10, research R8): o painel, a série dos gráficos e os alertas. Usam a mesma configuração do
/// Coletor, por opção ou por variável de ambiente. Sem Redis, as contagens saem zeradas.
/// </summary>
internal static class ComandosDaSaude
{
    public const string RedisPadrao = "localhost:6479";

    public static async Task<int> Painel(Opcoes opcoes, TextWriter saida)
    {
        var banco = Banco(opcoes);
        var conexao = await RedisAsync(opcoes, saida).ConfigureAwait(false);
        try
        {
            var contagens = conexao is null ? (IContagensDaSaude)new ContagensVazias() : new ContagensRedis(conexao);
            var estado = await PainelDe(banco, contagens).CalcularAsync(CancellationToken.None).ConfigureAwait(false);
            await EscreverAsync(estado, saida).ConfigureAwait(false);
            return 0;
        }
        finally
        {
            if (conexao is not null)
            {
                await conexao.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    public static async Task<int> Series(Opcoes opcoes, TextWriter saida)
    {
        if (!DateTimeOffset.TryParse(opcoes.Valor("de"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var de)
            || !DateTimeOffset.TryParse(opcoes.Valor("ate"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var ate))
        {
            await saida.WriteLineAsync("RECUSADO informe --de e --ate como data e hora").ConfigureAwait(false);
            return 1;
        }

        if (JanelaDaSerie.Validar(de, ate) is { } erro)
        {
            await saida.WriteLineAsync($"RECUSADO {erro}").ConfigureAwait(false);
            return 1;
        }

        var serie = await PainelDe(Banco(opcoes), new ContagensVazias()).SerieAsync(de, ate, opcoes.Valor("transmissora"), CancellationToken.None).ConfigureAwait(false);
        foreach (var ponto in serie)
        {
            await saida.WriteLineAsync(string.Create(
                CultureInfo.InvariantCulture,
                $"{ponto.Em.UtcDateTime:yyyy-MM-ddTHH:mm}Z {ponto.Vencidos} {ponto.Coletas} {ponto.BufferTamanho} {ponto.BufferIdadeSegundos}")).ConfigureAwait(false);
        }

        await saida.WriteLineAsync(string.Create(CultureInfo.InvariantCulture, $"{serie.Count} minutos")).ConfigureAwait(false);
        return 0;
    }

    public static async Task<int> Alertas(Opcoes opcoes, TextWriter saida)
    {
        var alertas = await new AlertasMongo(Banco(opcoes)).ListarAsync(opcoes.Valor("estado"), opcoes.Valor("nivel"), 500, CancellationToken.None).ConfigureAwait(false);
        foreach (var alerta in alertas)
        {
            await saida.WriteLineAsync(string.Create(
                CultureInfo.InvariantCulture,
                $"{alerta.AbertoEm.UtcDateTime:yyyy-MM-ddTHH:mm}Z {alerta.Estado} {alerta.Nivel} {alerta.Tipo} {alerta.Transmissora ?? "-"} {alerta.Detalhe}")).ConfigureAwait(false);
        }

        await saida.WriteLineAsync(string.Create(CultureInfo.InvariantCulture, $"{alertas.Count} alertas")).ConfigureAwait(false);
        return 0;
    }

    private static PainelDeSaude PainelDe(IMongoDatabase banco, IContagensDaSaude contagens) =>
        new(new InstanciasMongo(banco), new LeituraDaSaudeMongo(banco), contagens, new FotosMongo(banco), new OpcoesDaSaude(), TimeProvider.System);

    private static async Task EscreverAsync(EstadoDaSaude estado, TextWriter saida)
    {
        await saida.WriteLineAsync($"SEMAFORO {estado.Semaforo.Texto()} {estado.Motivo}").ConfigureAwait(false);
        await saida.WriteLineAsync(string.Create(CultureInfo.InvariantCulture, $"Atualizado em {estado.AtualizadoEm.UtcDateTime:yyyy-MM-ddTHH:mm:ss}Z")).ConfigureAwait(false);
        await saida.WriteLineAsync("TRANSMISSORA cor vencidos atraso_min coletas_1h 429 423 529 erro% quarentena bloqueados").ConfigureAwait(false);
        foreach (var l in estado.Transmissoras)
        {
            await saida.WriteLineAsync(string.Create(
                CultureInfo.InvariantCulture,
                $"{l.Nome} {l.Cor.Texto()} {l.Vencidos} {l.AtrasoMinutos} {l.ColetasUltimaHora} {l.Respostas429} {l.Respostas423} {l.Respostas529} {l.TaxaDeErro * 100:0.#} {l.EmQuarentena} {l.Bloqueados}")).ConfigureAwait(false);
        }

        await saida.WriteLineAsync(string.Create(CultureInfo.InvariantCulture, $"INSTANCIAS ativas {estado.InstanciasAtivas} paradas {estado.InstanciasParadas}")).ConfigureAwait(false);
        foreach (var i in estado.Instancias)
        {
            var situacao = i.Ativa(estado.AtualizadoEm) ? "ativa" : "parada";
            var ciclo = i.UltimoCicloEm is { } c ? c.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture) + "Z" : "-";
            await saida.WriteLineAsync($"  {i.Id} {situacao} {string.Join(',', i.Papeis)} ultimo_ciclo {ciclo}").ConfigureAwait(false);
        }

        var envio = estado.Envio;
        await saida.WriteLineAsync(string.Create(CultureInfo.InvariantCulture, $"BUFFER tamanho {envio.BufferTamanho} mais_antigo_s {envio.BufferIdadeMaisAntigoSegundos}")).ConfigureAwait(false);
        await saida.WriteLineAsync($"ENVIO aceites {Lista(envio.AceitesPorDestino)} recusas {Lista(envio.RecusasPorDestino)} descartes {Lista(envio.DescartesPorMotivo)}").ConfigureAwait(false);
        await saida.WriteLineAsync($"CAPTURA chamadas {Lista(estado.Captura.ChamadasPorResultado)} descartes {Lista(estado.Captura.DescartesPorMotivo)}").ConfigureAwait(false);
        await saida.WriteLineAsync(string.Create(CultureInfo.InvariantCulture, $"BASE gravadas {estado.BaseDeTransacoes.Gravadas} falhas {estado.BaseDeTransacoes.Falhas}")).ConfigureAwait(false);
    }

    private static string Lista(IReadOnlyDictionary<string, long> valores) =>
        valores.Count == 0 ? "-" : string.Join(',', valores.OrderBy(v => v.Key, StringComparer.Ordinal).Select(v => string.Create(CultureInfo.InvariantCulture, $"{v.Key}={v.Value}")));

    private static IMongoDatabase Banco(Opcoes opcoes) =>
        new MongoClient(opcoes.Valor("mongo") ?? Environment.GetEnvironmentVariable("Coletor__Mongo__Conexao") ?? Fluxos.MongoPadrao)
            .GetDatabase(opcoes.Valor("banco") ?? Environment.GetEnvironmentVariable("Coletor__Mongo__Banco") ?? "coletor");

    private static async Task<IConnectionMultiplexer?> RedisAsync(Opcoes opcoes, TextWriter saida)
    {
        var conexao = opcoes.Valor("redis") ?? Environment.GetEnvironmentVariable("Coletor__Redis__Conexao") ?? RedisPadrao;
        try
        {
            var configuracao = ConfigurationOptions.Parse(conexao);
            configuracao.ConnectTimeout = 3000;
            return await ConnectionMultiplexer.ConnectAsync(configuracao).ConfigureAwait(false);
        }
        catch (RedisConnectionException)
        {
            await saida.WriteLineAsync("AVISO sem Redis: as contagens da última hora saem zeradas").ConfigureAwait(false);
            return null;
        }
    }
}
