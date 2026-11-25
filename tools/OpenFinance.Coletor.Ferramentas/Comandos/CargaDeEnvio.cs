using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Globalization;
using System.Net.Http.Json;
using Microsoft.Extensions.Logging.Abstractions;
using OpenFinance.Coletor.Captura.Envio;
using OpenFinance.Coletor.Contrato;
using OpenFinance.Coletor.Contrato.Eventos;

namespace OpenFinance.Coletor.Ferramentas.Comandos;

/// <summary>Opções de <c>envio carga</c>.</summary>
internal sealed record OpcoesDeCarga
{
    public int EventosPorSegundo { get; init; } = 1_000;

    public TimeSpan Duracao { get; init; } = TimeSpan.FromMinutes(10);

    public Uri Mqd { get; init; } = new("http://localhost:18190");

    public Uri Pcm { get; init; } = new("http://localhost:18191");

    /// <summary><c>mqd</c> ou <c>pcm</c>: o ingestor falso que fica fora do ar no meio da carga.</summary>
    public string? Parar { get; init; }

    public TimeSpan PararPor { get; init; } = TimeSpan.FromMinutes(2);

    /// <summary>Quanto esperar o buffer esvaziar depois da carga.</summary>
    public TimeSpan Escoamento { get; init; } = TimeSpan.FromMinutes(3);
}

/// <summary>O resultado de uma carga.</summary>
internal sealed record ResultadoDaCarga(
    long Enfileirados,
    IReadOnlyDictionary<string, long> AceitosPorDestino,
    IReadOnlyDictionary<string, long> DescartesPorMotivo,
    IReadOnlyDictionary<string, (double P50, double P99, double Maximo)> AtrasoPorDestino,
    double P99DeEnfileirarEmMs);

/// <summary>
/// <c>envio carga</c> (research R15): produz eventos sintéticos contra os ingestores falsos e mede o
/// atraso de envio (SC-003, SC-004) e o tempo de enfileirar (SC-006).
/// </summary>
internal static class CargaDeEnvio
{
    public static async Task<int> Executar(Opcoes opcoes, TextWriter saida)
    {
        var carga = new OpcoesDeCarga
        {
            EventosPorSegundo = int.Parse(opcoes.Valor("eventos-por-segundo", "1000"), CultureInfo.InvariantCulture),
            Duracao = TimeSpan.Parse(opcoes.Valor("duracao", "00:10:00"), CultureInfo.InvariantCulture),
            Mqd = new Uri(opcoes.Valor("mqd", "http://localhost:18190")),
            Pcm = new Uri(opcoes.Valor("pcm", "http://localhost:18191")),
            Parar = opcoes.Valor("parar"),
            PararPor = TimeSpan.Parse(opcoes.Valor("parar-por", "00:02:00"), CultureInfo.InvariantCulture),
        };
        var resultado = await RodarAsync(carga, saida, fabrica: null, CancellationToken.None).ConfigureAwait(false);
        return resultado.DescartesPorMotivo.Values.Sum() == 0 && resultado.AtrasoPorDestino.Values.All(a => a.P99 <= 60) ? 0 : 1;
    }

    public static async Task<ResultadoDaCarga> RodarAsync(OpcoesDeCarga carga, TextWriter saida, IMeterFactory? fabrica, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(carga);
        ArgumentNullException.ThrowIfNull(saida);
        var opcoes = new OpcoesDoEnvio
        {
            Ambiente = "carga",
            Produtor = new OpcoesDoProdutor { Sistema = "carga" },
            LimiteDaFila = Math.Max(10_000, carga.EventosPorSegundo * 120),
            Destinos = new OpcoesDosDestinos
            {
                ValidadorMqd = new OpcoesDoDestino { Url = carga.Mqd.ToString() },
                ValidadorPcm = new OpcoesDoDestino { Url = carga.Pcm.ToString() },
            },
        };
        using var medidas = new Medicao(fabrica);
        using var metricas = new MetricasDoEnvio(fabrica);
        var buffer = new BufferEmMemoria(opcoes);
        using var cliente = new ClienteHttpDeIngestor(opcoes, TimeProvider.System);
        var vazao = new ControleDeVazao(opcoes);
        using var enviador = new EnviadorDeEventos(buffer, cliente, opcoes, TimeProvider.System, new SorteioDoEnvio(Random.Shared.NextDouble), metricas, vazao, NullLogger<EnviadorDeEventos>.Instance);
        var envio = new EnvioDeEventos(buffer, opcoes, TimeProvider.System, metricas, NullLogger<EnvioDeEventos>.Instance);
        using var controle = new HttpClient();

        await enviador.StartAsync(cancellationToken).ConfigureAwait(false);
        var tempos = new List<double>();
        long enfileirados = 0;
        var inicio = Stopwatch.StartNew();
        var parado = false;
        using var batida = new PeriodicTimer(TimeSpan.FromMilliseconds(100));
        while (inicio.Elapsed < carga.Duracao && await batida.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
        {
            parado = await AlternarQuedaAsync(controle, carga, inicio.Elapsed, parado, cancellationToken).ConfigureAwait(false);
            var esperados = (long)(inicio.Elapsed.TotalSeconds * carga.EventosPorSegundo);
            while (enfileirados < esperados)
            {
                var evento = Gerar(envio.Identidade, enfileirados);
                var antes = Stopwatch.GetTimestamp();
                envio.TentarEnfileirar(evento);
                tempos.Add(Stopwatch.GetElapsedTime(antes).TotalMilliseconds);
                enfileirados++;
            }
        }

        if (parado)
        {
            await LimparAsync(controle, carga, cancellationToken).ConfigureAwait(false);
        }

        var limite = Stopwatch.StartNew();
        while (limite.Elapsed < carga.Escoamento
            && (await buffer.TamanhoAsync(Destino.ValidadorMqd, cancellationToken).ConfigureAwait(false)
                + await buffer.TamanhoAsync(Destino.ValidadorPcm, cancellationToken).ConfigureAwait(false)) > 0)
        {
            await Task.Delay(200, cancellationToken).ConfigureAwait(false);
        }

        await enviador.StopAsync(CancellationToken.None).ConfigureAwait(false);
        var resultado = medidas.Resultado(enfileirados, Percentil(tempos, 0.99));
        await Imprimir(saida, resultado).ConfigureAwait(false);
        return resultado;
    }

    private static Evento Gerar(IdentidadeDoProdutor identidade, long numero)
    {
        var captura = Guid.NewGuid();
        var agora = DateTimeOffset.UtcNow;
        if (numero % 2 == 0)
        {
            return new ChamadaCapturada
            {
                EventId = IdDoEvento.De(TiposDeEvento.ChamadaCapturada, captura),
                Source = Origens.Carga,
                Environment = identidade.Environment,
                Producer = identidade.Producer,
                ProducedAt = agora,
                Role = Papeis.Client,
                FapiInteractionId = Guid.NewGuid(),
                ClientOrgId = Guid.NewGuid(),
                ClientSSId = Guid.NewGuid(),
                ServerOrgId = Guid.NewGuid(),
                Endpoint = "/open-banking/accounts/v2/accounts",
                Path = "/open-banking/accounts/v2/accounts",
                ApiVersion = "v2",
                Family = "Contas",
                FrequencyClass = "Alta",
                HttpMethod = "GET",
                EndpointUriPrefix = "https://srv.exemplo",
                StatusCode = 200,
                Outcome = Desfechos.Response,
                Timestamp = agora,
                ProcessTimespan = 120,
                TimeToFirstByte = 40,
                ResponseBytes = 512,
            };
        }

        return new RespostaCapturada
        {
            EventId = IdDoEvento.De(TiposDeEvento.RespostaCapturada, captura),
            Source = Origens.Carga,
            Environment = identidade.Environment,
            Producer = identidade.Producer,
            ProducedAt = agora,
            Role = Papeis.Client,
            FapiInteractionId = Guid.NewGuid(),
            ClientOrgId = Guid.NewGuid(),
            ServerOrgId = Guid.NewGuid(),
            Endpoint = "/open-banking/accounts/v2/accounts",
            ApiVersion = "v2",
            Family = "Contas",
            FrequencyClass = "Alta",
            HttpMethod = "GET",
            StatusCode = 200,
            Timestamp = agora,
        }.ComCorpo("""{"data":[{"accountId":"a-1"}],"links":{"self":"https://srv.exemplo/x"},"meta":{"totalRecords":1}}"""u8, 4 * 1024 * 1024);
    }

    /// <summary>Com <c>--parar</c>, programa o ingestor falso para responder 503 no meio da carga e depois limpa.</summary>
    private static async Task<bool> AlternarQuedaAsync(HttpClient controle, OpcoesDeCarga carga, TimeSpan decorrido, bool parado, CancellationToken cancellationToken)
    {
        if (carga.Parar is null)
        {
            return false;
        }

        var inicioDaQueda = TimeSpan.FromTicks(Math.Max(0, (carga.Duracao - carga.PararPor).Ticks / 2));
        var deveParar = decorrido >= inicioDaQueda && decorrido < inicioDaQueda + carga.PararPor;
        if (deveParar && !parado)
        {
            using var resposta = await controle.PostAsJsonAsync(
                new Uri(Alvo(carga), "_falso/roteiro"), new[] { new { status = 503, vezes = 1_000_000 } }, cancellationToken).ConfigureAwait(false);
            return true;
        }

        if (!deveParar && parado)
        {
            await LimparAsync(controle, carga, cancellationToken).ConfigureAwait(false);
            return false;
        }

        return parado;
    }

    private static async Task LimparAsync(HttpClient controle, OpcoesDeCarga carga, CancellationToken cancellationToken)
    {
        using var resposta = await controle.DeleteAsync(new Uri(Alvo(carga), "_falso"), cancellationToken).ConfigureAwait(false);
    }

    private static Uri Alvo(OpcoesDeCarga carga) => carga.Parar == "pcm" ? carga.Pcm : carga.Mqd;

    private static async Task Imprimir(TextWriter saida, ResultadoDaCarga resultado)
    {
        await saida.WriteLineAsync($"Enfileirados: {resultado.Enfileirados}").ConfigureAwait(false);
        foreach (var (destino, aceitos) in resultado.AceitosPorDestino)
        {
            var (p50, p99, maximo) = resultado.AtrasoPorDestino.GetValueOrDefault(destino);
            await saida.WriteLineAsync(string.Create(CultureInfo.InvariantCulture, $"{destino}: {aceitos} aceitos; atraso p50 {p50:F2} s, p99 {p99:F2} s, máximo {maximo:F2} s")).ConfigureAwait(false);
        }

        var descartes = resultado.DescartesPorMotivo.Count == 0 ? "nenhum" : string.Join(", ", resultado.DescartesPorMotivo.Select(d => $"{d.Key} {d.Value}"));
        await saida.WriteLineAsync($"Descartes: {descartes}").ConfigureAwait(false);
        await saida.WriteLineAsync(string.Create(CultureInfo.InvariantCulture, $"Enfileirar: p99 {resultado.P99DeEnfileirarEmMs:F4} ms")).ConfigureAwait(false);
    }

    internal static double Percentil(List<double> valores, double percentil)
    {
        if (valores.Count == 0)
        {
            return 0;
        }

        valores.Sort();
        return valores[(int)Math.Min(valores.Count - 1, Math.Ceiling(percentil * valores.Count) - 1)];
    }

    /// <summary>Ouve o medidor do envio: de uma fábrica, nos testes, ou pelo nome, na linha de comando.</summary>
    private sealed class Medicao : IDisposable
    {
        private readonly MeterListener _ouvinte = new();
        private readonly Dictionary<string, long> _aceitos = new(StringComparer.Ordinal);
        private readonly Dictionary<string, long> _descartes = new(StringComparer.Ordinal);
        private readonly Dictionary<string, List<double>> _atrasos = new(StringComparer.Ordinal);
        private readonly Lock _trava = new();

        public Medicao(IMeterFactory? fabrica)
        {
            _ouvinte.InstrumentPublished = (instrumento, ouvinte) =>
            {
                if (instrumento.Meter.Name == MetricasDoEnvio.NomeDoMedidor && (fabrica is null || ReferenceEquals(instrumento.Meter.Scope, fabrica)))
                {
                    ouvinte.EnableMeasurementEvents(instrumento);
                }
            };
            _ouvinte.SetMeasurementEventCallback<long>((instrumento, valor, tags, _) =>
            {
                lock (_trava)
                {
                    if (instrumento.Name == "coletor.envio.aceitos")
                    {
                        Somar(_aceitos, Tag(tags, "destino"), valor);
                    }
                    else if (instrumento.Name == "coletor.envio.descartes")
                    {
                        Somar(_descartes, Tag(tags, "motivo"), valor);
                    }
                }
            });
            _ouvinte.SetMeasurementEventCallback<double>((instrumento, valor, tags, _) =>
            {
                if (instrumento.Name != "coletor.envio.atraso")
                {
                    return;
                }

                lock (_trava)
                {
                    var destino = Tag(tags, "destino");
                    if (!_atrasos.TryGetValue(destino, out var lista))
                    {
                        _atrasos[destino] = lista = [];
                    }

                    lista.Add(valor);
                }
            });
            _ouvinte.Start();
        }

        public ResultadoDaCarga Resultado(long enfileirados, double p99DeEnfileirar)
        {
            lock (_trava)
            {
                return new ResultadoDaCarga(
                    enfileirados,
                    new Dictionary<string, long>(_aceitos, StringComparer.Ordinal),
                    new Dictionary<string, long>(_descartes, StringComparer.Ordinal),
                    _atrasos.ToDictionary(a => a.Key, a => (Percentil(a.Value, 0.5), Percentil(a.Value, 0.99), a.Value.Max()), StringComparer.Ordinal),
                    p99DeEnfileirar);
            }
        }

        public void Dispose() => _ouvinte.Dispose();

        private static string Tag(ReadOnlySpan<KeyValuePair<string, object?>> tags, string nome)
        {
            foreach (var tag in tags)
            {
                if (tag.Key == nome)
                {
                    return tag.Value?.ToString() ?? string.Empty;
                }
            }

            return string.Empty;
        }

        private static void Somar(Dictionary<string, long> mapa, string chave, long valor) =>
            mapa[chave] = mapa.GetValueOrDefault(chave) + valor;
    }
}
