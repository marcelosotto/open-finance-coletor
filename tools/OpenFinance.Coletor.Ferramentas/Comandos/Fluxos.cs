using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging.Abstractions;
using MongoDB.Driver;
using OpenFinance.Coletor.Catalogo;
using OpenFinance.Coletor.Coleta;
using OpenFinance.Coletor.Coleta.Execucao;
using OpenFinance.Coletor.Coleta.Fluxos;
using OpenFinance.Coletor.Coleta.Operacao;
using OpenFinance.Coletor.Dominio.Fluxos;
using OpenFinance.Coletor.Infra.Coleta;
using OpenFinance.Coletor.Infra.Consentimentos;
using OpenFinance.Coletor.Infra.Fluxos;
using StackExchange.Redis;

namespace OpenFinance.Coletor.Ferramentas.Comandos;

/// <summary>
/// Os comandos da operação de fluxos (UC08, UC12, research R8): listar os parados, reativar, ver e mudar a
/// configuração. Usam a mesma configuração do Coletor, por opção ou por variável de ambiente.
/// </summary>
internal static class Fluxos
{
    public const string MongoPadrao = "mongodb://localhost:27117/?replicaSet=rs0&directConnection=true";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static async Task<int> Listar(Opcoes opcoes, TextWriter saida)
    {
        var banco = Banco(opcoes);
        var fluxos = await new RepositorioDeFluxosMongo(banco).ListarAsync(Filtro(opcoes), ReativacaoDeFluxos.Teto, CancellationToken.None).ConfigureAwait(false);
        foreach (var fluxo in fluxos)
        {
            await saida.WriteLineAsync(string.Join(
                ' ',
                fluxo.Id,
                fluxo.Estado,
                fluxo.Motivo ?? "-",
                fluxo.FalhasSeguidas.ToString(CultureInfo.InvariantCulture),
                fluxo.UltimoCodigoDeErro ?? "-")).ConfigureAwait(false);
        }

        await saida.WriteLineAsync($"{fluxos.Count} fluxos").ConfigureAwait(false);
        return 0;
    }

    public static async Task<int> Reativar(Opcoes opcoes, TextWriter saida)
    {
        var banco = Banco(opcoes);
        var repositorio = new RepositorioDeFluxosMongo(banco);
        var configuracao = await new RepositorioDaConfiguracaoMongo(banco).LerAsync(CancellationToken.None).ConfigureAwait(false);
        using var http = new HttpClient();
        await using var transmissora = await TransmissoraAsync(opcoes, http, saida).ConfigureAwait(false);
        var reativacao = new ReativacaoDeFluxos(
            repositorio,
            new BaseDeConsentimentosMongo(banco),
            transmissora.Consentimento,
            new AuditoriaMongo(banco),
            new ConfiguracaoDeFluxosFixa(configuracao?.Valor ?? ConfiguracaoDeFluxos.Padrao()),
            new MetricasDaColeta(),
            TimeProvider.System,
            NullLogger<ReativacaoDeFluxos>.Instance);
        IReadOnlyList<ResultadoDaReativacao> resultados;
        try
        {
            resultados = await reativacao.ReativarAsync(
                new PedidoDeReativacao(Filtro(opcoes), opcoes.Valor("usuario"), opcoes.Valor("motivo"), Guid.NewGuid().ToString("D")),
                CancellationToken.None).ConfigureAwait(false);
        }
        catch (PedidoInvalidoException erro)
        {
            await saida.WriteLineAsync($"RECUSADO {erro.Message}").ConfigureAwait(false);
            return 1;
        }

        foreach (var resultado in resultados)
        {
            await saida.WriteLineAsync($"{resultado.FluxoId} {resultado.Resultado}").ConfigureAwait(false);
        }

        var reativados = resultados.Count(r => r.Resultado == ResultadosDaReativacao.Reativado);
        await saida.WriteLineAsync($"{reativados} de {resultados.Count} reativados").ConfigureAwait(false);
        return reativados == resultados.Count ? 0 : 2;
    }

    public static async Task<int> Configuracao(Opcoes opcoes, TextWriter saida)
    {
        var atual = await new RepositorioDaConfiguracaoMongo(Banco(opcoes)).LerAsync(CancellationToken.None).ConfigureAwait(false);
        if (atual is null)
        {
            await saida.WriteLineAsync("sem configuração gravada: o Coletor grava a versão 1 ao subir").ConfigureAwait(false);
            return 1;
        }

        await saida.WriteLineAsync($"versão {atual.Versao.ToString(CultureInfo.InvariantCulture)}, de {atual.AtualizadoEm:O}").ConfigureAwait(false);
        await saida.WriteLineAsync(JsonSerializer.Serialize(Arquivo.De(atual.Valor), Json)).ConfigureAwait(false);
        return 0;
    }

    public static async Task<int> Configurar(Opcoes opcoes, TextWriter saida)
    {
        if (opcoes.Valor("arquivo") is not { } caminho || !long.TryParse(opcoes.Valor("versao"), NumberStyles.None, CultureInfo.InvariantCulture, out var versao))
        {
            await saida.WriteLineAsync("RECUSADO --arquivo e --versao são obrigatórios.").ConfigureAwait(false);
            return 1;
        }

        Arquivo? arquivo;
        try
        {
            arquivo = JsonSerializer.Deserialize<Arquivo>(await File.ReadAllTextAsync(caminho).ConfigureAwait(false), Json);
        }
        catch (JsonException erro)
        {
            await saida.WriteLineAsync($"RECUSADO o arquivo não é uma configuração de fluxos: {erro.Message}").ConfigureAwait(false);
            return 1;
        }

        var servico = new ConfiguracaoDosFluxos(
            new RepositorioDaConfiguracaoMongo(Banco(opcoes)), CatalogoEmbutido.Carregar(), new OpcoesDaColetaAtiva(), new MetricasDaColeta(), TimeProvider.System);
        try
        {
            var gravada = await servico.MudarAsync(
                new MudancaDeConfiguracao(versao, (arquivo ?? new Arquivo()).Configuracao(), opcoes.Valor("usuario"), opcoes.Valor("motivo"), Guid.NewGuid().ToString("D")),
                CancellationToken.None).ConfigureAwait(false);
            await saida.WriteLineAsync($"versão {gravada.Versao.ToString(CultureInfo.InvariantCulture)} gravada; as instâncias aplicam em até 30 s").ConfigureAwait(false);
            return 0;
        }
        catch (PedidoInvalidoException erro)
        {
            await saida.WriteLineAsync($"RECUSADO {erro.Message}").ConfigureAwait(false);
            return 1;
        }
        catch (VersaoDesatualizadaException erro)
        {
            await saida.WriteLineAsync($"RECUSADO {erro.Message}").ConfigureAwait(false);
            return 1;
        }
    }

    private static IMongoDatabase Banco(Opcoes opcoes) =>
        new MongoClient(opcoes.Valor("mongo") ?? Environment.GetEnvironmentVariable("Coletor__Mongo__Conexao") ?? MongoPadrao)
            .GetDatabase(opcoes.Valor("banco") ?? Environment.GetEnvironmentVariable("Coletor__Mongo__Banco") ?? "coletor");

    private static FiltroDeFluxos Filtro(Opcoes opcoes) => new(
        opcoes.Valor("transmissora"),
        opcoes.Valor("familia"),
        opcoes.Valor("estado"),
        opcoes.Valor("fluxos")?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

    /// <summary>A conferência do consentimento pelo proxy. Sem <c>--proxy</c>, os bloqueados são recusados sem chamar.</summary>
    private static async Task<Transmissora> TransmissoraAsync(Opcoes opcoes, HttpClient http, TextWriter saida)
    {
        var proxy = opcoes.Valor("proxy") ?? Environment.GetEnvironmentVariable("Coletor__Coleta__Proxy__Url");
        if (proxy is null)
        {
            await saida.WriteLineAsync("aviso: sem --proxy, os fluxos bloqueados são recusados (sem_resposta)").ConfigureAwait(false);
            return new Transmissora(new SemProxy(), null);
        }

        var coleta = new OpcoesDaColetaAtiva { Proxy = { Url = new Uri(proxy) } };
        var redis = await ConnectionMultiplexer.ConnectAsync(opcoes.Valor("redis") ?? Environment.GetEnvironmentVariable("Coletor__Redis__Conexao") ?? "localhost:6479").ConfigureAwait(false);
        var token = new TokenFixo(opcoes.Valor("token") ?? Environment.GetEnvironmentVariable("Coletor__Coleta__Proxy__Token") ?? string.Empty);
        return new Transmissora(
            new ConsentimentoNaTransmissora(
                new ClienteDoProxy(http, coleta, TimeProvider.System),
                token,
                new LimiteDeTrafegoRedis(redis, coleta, new MetricasDaColeta(), TimeProvider.System),
                CatalogoEmbutido.Carregar()),
            redis);
    }

    private sealed class SemProxy : IConsentimentoNaTransmissora
    {
        public Task<string?> EstadoAsync(string consentId, string transmissora, CancellationToken cancellationToken) => Task.FromResult<string?>(null);
    }

    private sealed record Transmissora(IConsentimentoNaTransmissora Consentimento, IConnectionMultiplexer? Redis) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            if (Redis is not null)
            {
                await Redis.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    /// <summary>O arquivo JSON da configuração de fluxos, no formato da seção <c>fluxos</c>.</summary>
    internal sealed class Arquivo
    {
        public List<Ligado> Ligados { get; set; } = [];

        public string PeriodicidadeDeRecursos { get; set; } = Familias.FluxoDeRecursos.PeriodicidadePadrao;

        public List<string> VersoesDesligadas { get; set; } = [];

        public static Arquivo De(ConfiguracaoDeFluxos configuracao) => new()
        {
            Ligados = [.. configuracao.Ligados.Select(l => new Ligado { Familia = l.Familia, Fluxo = l.Fluxo, Periodicidade = l.Periodicidade })],
            PeriodicidadeDeRecursos = configuracao.PeriodicidadeDeRecursos,
            VersoesDesligadas = [.. configuracao.VersoesDesligadas],
        };

        public ConfiguracaoDeFluxos Configuracao() => new()
        {
            Ligados = [.. Ligados.Select(l => new FluxoLigado(l.Familia, l.Fluxo, l.Periodicidade))],
            PeriodicidadeDeRecursos = PeriodicidadeDeRecursos,
            VersoesDesligadas = [.. VersoesDesligadas],
        };
    }

    internal sealed class Ligado
    {
        public string Familia { get; set; } = string.Empty;

        public string Fluxo { get; set; } = string.Empty;

        public string Periodicidade { get; set; } = string.Empty;
    }
}
