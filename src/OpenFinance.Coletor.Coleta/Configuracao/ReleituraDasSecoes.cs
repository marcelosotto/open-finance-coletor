using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OpenFinance.Coletor.Coleta.Operacao;
using OpenFinance.Coletor.Dominio.Configuracao;

namespace OpenFinance.Coletor.Coleta.Configuracao;

/// <summary>
/// Relê as seções e as transmissoras desligadas a cada intervalo, em toda instância (FR-014, RNF12, research R1 a R3).
/// Sem a seção, semeia a versão 1 com o valor do serviço. Uma seção inválida no banco é recusada com log, e o último
/// valor válido continua; com o MongoDB fora do ar, tudo continua como estava.
/// </summary>
public sealed partial class ReleituraDasSecoes(
    IRepositorioDeSecoes repositorio,
    ITransmissoras? transmissoras,
    ConfiguracaoViva viva,
    ValoresIniciais iniciais,
    IReadOnlyCollection<string> canaisConhecidos,
    TimeSpan intervalo,
    TimeProvider relogio,
    ILogger<ReleituraDasSecoes> log) : BackgroundService
{
    private readonly Dictionary<string, long> _versoes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, long> _aplicadas = new(StringComparer.Ordinal);

    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        await AtualizarAsync(cancellationToken).ConfigureAwait(false);
        await base.StartAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Uma rodada: lê cada seção e as desligadas e troca o que mudou.</summary>
    public async Task AtualizarAsync(CancellationToken cancellationToken)
    {
        var atual = new ValoresIniciais(viva.Cota, viva.FiltroMqd, viva.Semaforo, viva.Coleta, viva.DestinosDeAlerta);
        var novo = atual with
        {
            Cota = await LerAsync(Secoes.Cota, atual.Cota, ValidacaoDasSecoes.Validar, cancellationToken).ConfigureAwait(false),
            FiltroMqd = await LerAsync(Secoes.FiltroMqd, atual.FiltroMqd, ValidacaoDasSecoes.Validar, cancellationToken).ConfigureAwait(false),
            Semaforo = await LerAsync(Secoes.Semaforo, atual.Semaforo, ValidacaoDasSecoes.Validar, cancellationToken).ConfigureAwait(false),
            Coleta = await LerAsync(Secoes.Coleta, atual.Coleta, ValidacaoDasSecoes.Validar, cancellationToken).ConfigureAwait(false),
            DestinosDeAlerta = await LerAsync(Secoes.DestinosDeAlerta, atual.DestinosDeAlerta, v => ValidacaoDasSecoes.Validar(v, canaisConhecidos), cancellationToken).ConfigureAwait(false),
        };
        var desligadas = await DesligadasAsync(cancellationToken).ConfigureAwait(false);
        viva.Trocar(novo, desligadas);

        // A versão só é anotada depois da troca: quem vê a versão nova já vê o valor novo.
        foreach (var (secao, versao) in _aplicadas)
        {
            viva.Anotar(secao, versao);
        }

        _aplicadas.Clear();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(intervalo, relogio, stoppingToken).ConfigureAwait(false);
                await AtualizarAsync(stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
        }
    }

    private async Task<T> LerAsync<T>(string secao, T anterior, Func<T, IReadOnlyList<ErroDeCampo>> validar, CancellationToken cancellationToken)
        where T : class
    {
        try
        {
            var lida = await repositorio.LerAsync(secao, cancellationToken).ConfigureAwait(false);
            if (lida is null)
            {
                await repositorio.SemearAsync(secao, iniciais.Json(secao), relogio.GetUtcNow(), cancellationToken).ConfigureAwait(false);
                lida = await repositorio.LerAsync(secao, cancellationToken).ConfigureAwait(false);
            }

            if (lida is null || (_versoes.TryGetValue(secao, out var versao) && versao == lida.Versao))
            {
                return anterior;
            }

            _versoes[secao] = lida.Versao;
            var valor = JsonDasSecoes.Ler<T>(lida.ValorJson);
            if (validar(valor) is { Count: > 0 } erros)
            {
                Recusada(log, secao, lida.Versao, string.Join(" ", erros.Select(e => $"{e.Campo}: {e.Mensagem}")));
                return anterior;
            }

            _aplicadas[secao] = lida.Versao;
            Aplicada(log, secao, lida.Versao);
            return valor;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (ValorInvalidoException erro)
        {
            Recusada(log, secao, _versoes.GetValueOrDefault(secao), erro.Message);
            return anterior;
        }
#pragma warning disable CA1031 // O MongoDB fora do ar não para a instância: o último valor lido continua valendo.
        catch (Exception erro)
#pragma warning restore CA1031
        {
            LeituraFalhou(log, secao, erro.GetType().Name, erro);
            return anterior;
        }
    }

    private async Task<IReadOnlySet<string>> DesligadasAsync(CancellationToken cancellationToken)
    {
        if (transmissoras is null)
        {
            return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }

        try
        {
            return await transmissoras.DesligadasAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
#pragma warning disable CA1031 // Sem o MongoDB, as desligadas lidas por último continuam valendo.
        catch (Exception erro)
#pragma warning restore CA1031
        {
            LeituraFalhou(log, Secoes.Transmissoras, erro.GetType().Name, erro);
            return viva.Desligadas;
        }
    }

    [LoggerMessage(EventId = 4090, EventName = "Configuracao.SecaoAplicada", Level = LogLevel.Information, Message = "Seção {Secao} na versão {Versao} em vigor nesta instância")]
    private static partial void Aplicada(ILogger logger, string secao, long versao);

    [LoggerMessage(EventId = 4091, EventName = "Configuracao.SecaoRecusada", Level = LogLevel.Error, Message = "Seção {Secao} na versão {Versao} recusada: {Motivo}. O valor anterior continua valendo")]
    private static partial void Recusada(ILogger logger, string secao, long versao, string motivo);

    [LoggerMessage(EventId = 4092, EventName = "Configuracao.LeituraFalhou", Level = LogLevel.Warning, Message = "A leitura da seção {Secao} falhou ({Tipo}); o último valor lido continua valendo")]
    private static partial void LeituraFalhou(ILogger logger, string secao, string tipo, Exception erro);
}
