using System.Globalization;
using OpenFinance.Coletor.Captura.Cota;
using OpenFinance.Coletor.Coleta;
using OpenFinance.Coletor.Coleta.Execucao;
using OpenFinance.Coletor.Dominio.Coleta;
using StackExchange.Redis;

namespace OpenFinance.Coletor.Infra.Coleta;

/// <summary>
/// O TPM no Redis (research R5, ADR-007): um contador por transmissora × endpoint × minuto cheio, compartilhado entre
/// as instâncias. Sem ficha, espera o minuto seguinte. Depois de um 529, a transmissora fica freada pelo tempo
/// configurado.
/// </summary>
public sealed class LimiteDeTrafegoRedis(IConnectionMultiplexer redis, OpcoesDaColetaAtiva opcoes, MetricasDaColeta metricas, TimeProvider relogio) : ILimiteDeTrafego
{
    public async ValueTask PegarFichaAsync(string transmissora, string endpoint, int tpm, CancellationToken cancellationToken)
    {
        var banco = redis.GetDatabase();
        while (true)
        {
            var agora = relogio.GetUtcNow();
            var freio = await banco.StringGetAsync($"freio:{transmissora}").ConfigureAwait(false);
            var fator = freio.HasValue ? double.Parse(freio.ToString(), CultureInfo.InvariantCulture) : 1.0;
            var teto = FaixaDeTpm.Teto(tpm, opcoes.FracaoDoTpm, fator);
            var chave = $"tpm:{transmissora}:{endpoint}:{agora.UtcDateTime:yyyyMMddHHmm}";
            var usadas = await banco.StringIncrementAsync(chave).ConfigureAwait(false);
            if (usadas == 1)
            {
                await banco.KeyExpireAsync(chave, TimeSpan.FromMinutes(2)).ConfigureAwait(false);
            }

            if (usadas <= teto)
            {
                return;
            }

            metricas.EsperaDeFicha();
            var proximoMinuto = new DateTimeOffset(agora.UtcDateTime.Year, agora.UtcDateTime.Month, agora.UtcDateTime.Day, agora.UtcDateTime.Hour, agora.UtcDateTime.Minute, 0, TimeSpan.Zero).AddMinutes(1);
            await Task.Delay(proximoMinuto - agora, relogio, cancellationToken).ConfigureAwait(false);
        }
    }

    public async ValueTask FrearAsync(string transmissora, CancellationToken cancellationToken) =>
        await redis.GetDatabase().StringSetAsync(
            $"freio:{transmissora}", opcoes.Freio.Fator.ToString(CultureInfo.InvariantCulture), opcoes.Freio.Duracao).ConfigureAwait(false);
}

/// <summary>
/// A cota no Redis (research R6): um hash por transmissora × endpoint × objeto × cliente × mês, com <c>coleta</c>,
/// <c>produtos</c> e <c>reservado</c>. A reserva é atômica e respeita os tetos de 20% e 70% (RN34).
/// </summary>
public sealed class CotaRedis(IConnectionMultiplexer redis, OpcoesDaColetaAtiva opcoes) : ICota, IContagemDeConsumo
{
    public static readonly TimeSpan Validade = TimeSpan.FromDays(40);

    private const string Reserva = """
        local coleta = tonumber(redis.call('HGET', KEYS[1], 'coleta') or '0')
        local produtos = tonumber(redis.call('HGET', KEYS[1], 'produtos') or '0')
        local reservado = tonumber(redis.call('HGET', KEYS[1], 'reservado') or '0')
        if coleta + reservado + 1 > tonumber(ARGV[1]) then return 0 end
        if coleta + produtos + reservado + 1 > tonumber(ARGV[2]) then return 0 end
        redis.call('HINCRBY', KEYS[1], 'reservado', 1)
        redis.call('PEXPIRE', KEYS[1], ARGV[3])
        return 1
        """;

    private const string Confirmacao = """
        if tonumber(redis.call('HGET', KEYS[1], 'reservado') or '0') > 0 then redis.call('HINCRBY', KEYS[1], 'reservado', -1) end
        redis.call('HINCRBY', KEYS[1], 'coleta', 1)
        return 1
        """;

    private const string Devolucao = """
        if tonumber(redis.call('HGET', KEYS[1], 'reservado') or '0') > 0 then redis.call('HINCRBY', KEYS[1], 'reservado', -1) end
        return 1
        """;

    public static string Chave(ChaveDaCota chave)
    {
        ArgumentNullException.ThrowIfNull(chave);
        return $"cota:{chave.Transmissora}:{chave.Endpoint}:{chave.Objeto}:{chave.Cliente}:{chave.Mes}";
    }

    public async ValueTask<bool> ReservarAsync(ChaveDaCota chave, int limiteMensal, CancellationToken cancellationToken)
    {
        var resultado = await redis.GetDatabase().ScriptEvaluateAsync(
            Reserva,
            [Chave(chave)],
            [
                TetosDaCota.DaColeta(limiteMensal, opcoes.Cota.TetoDaColeta),
                TetosDaCota.DaInstituicao(limiteMensal, opcoes.Cota.TetoDaInstituicao),
                (long)Validade.TotalMilliseconds,
            ]).ConfigureAwait(false);
        return (int)resultado == 1;
    }

    public async ValueTask ConfirmarAsync(ChaveDaCota chave, CancellationToken cancellationToken) =>
        await redis.GetDatabase().ScriptEvaluateAsync(Confirmacao, [Chave(chave)]).ConfigureAwait(false);

    public async ValueTask DevolverAsync(ChaveDaCota chave, CancellationToken cancellationToken) =>
        await redis.GetDatabase().ScriptEvaluateAsync(Devolucao, [Chave(chave)]).ConfigureAwait(false);

    /// <summary>Uma resposta 2XX de um produto, medida pelo gateway (RN35).</summary>
    public async ValueTask ContarAsync(ChaveDaCota chave, CancellationToken cancellationToken)
    {
        var banco = redis.GetDatabase();
        var nome = Chave(chave);
        await banco.HashIncrementAsync(nome, "produtos").ConfigureAwait(false);
        await banco.KeyExpireAsync(nome, Validade).ConfigureAwait(false);
    }

    /// <summary>O que a chave tem: coleta, produtos e reservado. Para testes e para a consulta.</summary>
    public async Task<(long Coleta, long Produtos, long Reservado)> LerAsync(ChaveDaCota chave)
    {
        var campos = await redis.GetDatabase().HashGetAsync(Chave(chave), ["coleta", "produtos", "reservado"]).ConfigureAwait(false);
        return ((long?)campos[0] ?? 0, (long?)campos[1] ?? 0, (long?)campos[2] ?? 0);
    }
}
