using System.Collections.Concurrent;
using MongoDB.Bson;
using MongoDB.Driver;
using OpenFinance.Coletor.Captura.Envio;
using OpenFinance.Coletor.Coleta.Execucao;
using OpenFinance.Coletor.Dominio.Consentimentos;
using OpenFinance.Coletor.Infra.Envio;

namespace OpenFinance.Coletor.Infra.Coleta;

/// <summary>O QCA de cada transmissora: os consentimentos <c>AUTHORISED</c> da instituição com ela, com cache de 1 hora (RN31).</summary>
public sealed class QcaMongo(IMongoDatabase banco, TimeProvider relogio) : IQuantidadeDeConsentimentosAtivos
{
    public static readonly TimeSpan Validade = TimeSpan.FromHours(1);

    private readonly IMongoCollection<BsonDocument> _colecao = banco.GetCollection<BsonDocument>(ColecoesDaColeta.Consentimentos);
    private readonly ConcurrentDictionary<string, (long Qca, DateTimeOffset Ate)> _cache = new(StringComparer.Ordinal);

    public async ValueTask<long> ContarAsync(string transmissora, CancellationToken cancellationToken)
    {
        var agora = relogio.GetUtcNow();
        if (_cache.TryGetValue(transmissora, out var guardado) && guardado.Ate > agora)
        {
            return guardado.Qca;
        }

        var filtro = Builders<BsonDocument>.Filter.Eq("serverOrgId", transmissora) & Builders<BsonDocument>.Filter.Eq("estado", EstadosDoConsentimento.Autorizado);
        var qca = await _colecao.CountDocumentsAsync(filtro, cancellationToken: cancellationToken).ConfigureAwait(false);
        _cache[transmissora] = (qca, agora + Validade);
        return qca;
    }
}

/// <summary>Os aceites e as desistências da spec 002, vistos pela coleta (RN16, RN63).</summary>
public sealed class AceitesDaPaginacao(IRegistroDeAceites registro, IAvisosDeDesistencia desistencias) : IAceitesDaPaginacao
{
    public async ValueTask<(int Pcm, int Mqd)> ContarAsync(string correlationId, CancellationToken cancellationToken)
    {
        var contagem = await registro.ContarAsync(correlationId, cancellationToken).ConfigureAwait(false);
        return (contagem.GetValueOrDefault(Destino.ValidadorPcm), contagem.GetValueOrDefault(Destino.ValidadorMqd));
    }

    public async ValueTask<bool> DesistiuAsync(string correlationId, DateTimeOffset desde, CancellationToken cancellationToken) =>
        (await desistencias.LerAsync(desde, cancellationToken).ConfigureAwait(false)).Contains(correlationId, StringComparer.Ordinal);

    public ValueTask ApagarAsync(string correlationId, CancellationToken cancellationToken) => registro.ApagarAsync(correlationId, cancellationToken);
}
