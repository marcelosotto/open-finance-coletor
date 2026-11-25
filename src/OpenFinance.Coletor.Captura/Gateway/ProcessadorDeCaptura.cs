using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OpenFinance.Coletor.Captura.Consentimentos;
using OpenFinance.Coletor.Captura.Cota;
using OpenFinance.Coletor.Captura.Envio;
using OpenFinance.Coletor.Captura.Gateway.Dominio;
using OpenFinance.Coletor.Catalogo;

namespace OpenFinance.Coletor.Captura.Gateway;

/// <summary>O filtro do MQD em vigor; o host troca a versão sem reiniciar (research R9).</summary>
public interface IFiltroMqdAtual
{
    OpcoesDoFiltroMqd Atual { get; }
}

/// <summary>Um filtro que não muda, para os testes e para quem não tem configuração recarregável.</summary>
public sealed class FiltroMqdFixo(OpcoesDoFiltroMqd filtro) : IFiltroMqdAtual
{
    public OpcoesDoFiltroMqd Atual { get; } = filtro;
}

/// <summary>
/// Processa os registros fora do caminho da chamada (research R4): consentimento, catálogo, conta, filtro do
/// MQD, montagem e <c>TentarEnfileirar</c>. Uma falha num registro vira log e métrica, e o próximo segue (US3).
/// </summary>
public sealed partial class ProcessadorDeCaptura(
    FilaDeCaptura fila,
    IRegistroDeConsentimentos consentimentos,
    ICatalogo catalogo,
    IEnvioDeEventos envio,
    IFiltroMqdAtual filtro,
    CacheDeContas contas,
    OpcoesDoGateway opcoes,
    OpcoesDoEnvio opcoesDoEnvio,
    MetricasDoGateway metricas,
    MetricasDoEnvio metricasDoEnvio,
    TimeProvider relogio,
    ILogger<ProcessadorDeCaptura> log,
    IContagemDeConsumo? contagem = null) : BackgroundService
{
    private readonly OrigemDosEventos _origem = new(
        opcoes.ClientOrgId,
        opcoes.ClientSSId,
        envio.Identidade.Environment,
        envio.Identidade.Producer,
        opcoes.TetoDoCorpo ?? opcoesDoEnvio.TetoDoCorpo);

    /// <summary>Processa um registro. Nunca lança, salvo o cancelamento do processo.</summary>
    public async Task ProcessarAsync(RegistroDeCaptura registro, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(registro);
        try
        {
            var consentimento = await consentimentos.ResolverAsync(registro.ConsentId, cancellationToken).ConfigureAwait(false);
            if (consentimento is null)
            {
                metricasDoEnvio.Descartados(Destino.ValidadorPcm, MotivoDeDescarte.ContextoIncompleto, 1);
                metricas.Descarte(MotivoDeDescarte.ContextoIncompleto);
                LogDoGateway.ContextoIncompleto(log);
                return;
            }

            if (registro.Corpo is { } corpo)
            {
                contas.Aprender(consentimento.ServerOrgId, registro.Metodo, registro.Rota, registro.Status, corpo.Span);
            }

            var endpoint = catalogo.Identificar(registro.Metodo, registro.Rota);
            var eventos = MontadorDeEventos.Montar(
                registro, consentimento, endpoint, filtro.Atual, _origem, relogio.GetUtcNow(), id => contas.Buscar(consentimento.ServerOrgId, id));
            for (var i = 0; i < eventos.Count; i++)
            {
                envio.TentarEnfileirar(eventos[i]);
            }

            await ContarConsumoAsync(registro, consentimento, endpoint, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
#pragma warning disable CA1031 // Uma falha da medição nunca derruba o processador (US3, G2).
        catch (Exception erro)
#pragma warning restore CA1031
        {
            metricas.FalhaNaMedicao("processamento");
            LogDoGateway.FalhaNaMedicao(log, "processamento", erro.GetType().Name);
        }
    }

    /// <summary>
    /// Soma a resposta 2XX do produto à cota da instituição, quando o endpoint tem limite operacional (RN35, ADR-007).
    /// Uma falha é contada e não muda nada.
    /// </summary>
    private async Task ContarConsumoAsync(RegistroDeCaptura registro, ConsentimentoResolvido consentimento, EndpointIdentificado endpoint, CancellationToken cancellationToken)
    {
        if (contagem is null || registro.Status is not (>= 200 and < 300) || endpoint.Classe?.LimiteMensal is null
            || endpoint.UnknownEndpoint || consentimento.DocumentHash is not { } cliente)
        {
            return;
        }

        try
        {
            var objeto = LeituraDaRota.Recurso(endpoint.Endpoint, registro.Rota) ?? registro.ConsentId;
            var mes = relogio.GetUtcNow().ToOffset(TimeSpan.FromHours(-3)).ToString("yyyyMM", System.Globalization.CultureInfo.InvariantCulture);
            await contagem.ContarAsync(new ChaveDaCota(consentimento.ServerOrgId.ToString("D"), endpoint.Endpoint, objeto, cliente, mes), cancellationToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
#pragma warning disable CA1031 // Uma contagem perdida não para nada (ADR-007): conta e segue.
        catch (Exception erro)
#pragma warning restore CA1031
        {
            metricas.FalhaNaMedicao("cota");
            LogDoGateway.FalhaNaMedicao(log, "cota", erro.GetType().Name);
        }
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var leitores = new Task[Math.Max(1, opcoes.Processadores)];
        for (var i = 0; i < leitores.Length; i++)
        {
            leitores[i] = LerAsync(stoppingToken);
        }

        return Task.WhenAll(leitores);
    }

    private async Task LerAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var registro in fila.Leitor.ReadAllAsync(stoppingToken).ConfigureAwait(false))
            {
                await ProcessarAsync(registro, stoppingToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Parada do processo.
        }
    }
}

/// <summary>Logs com nome próprio do gateway. Nunca levam cabeçalho, URL com query, corpo nem documento (RN73).</summary>
public static partial class LogDoGateway
{
    [LoggerMessage(EventId = 3010, EventName = "Gateway.FalhaNaMedicao", Level = LogLevel.Error, Message = "Falha na medição de uma chamada, na etapa {Etapa} ({Tipo}); a resposta ao sistema não mudou")]
    public static partial void FalhaNaMedicao(ILogger logger, string etapa, string tipo);

    [LoggerMessage(EventId = 3011, EventName = "Envio.Descarte", Level = LogLevel.Error, Message = "Medição descartada: consentimento desconhecido (contexto_incompleto)")]
    public static partial void ContextoIncompleto(ILogger logger);
}
