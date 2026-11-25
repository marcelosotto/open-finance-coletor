using MongoDB.Bson;
using MongoDB.Driver;
using OpenFinance.Coletor.Captura.Envio;

namespace OpenFinance.Coletor.Infra.Envio;

/// <summary>Onde o buffer durável grava (research R7).</summary>
public sealed class OpcoesDoBufferDuravel
{
    public string Banco { get; set; } = "coletor";

    /// <summary>Identifica esta instância no lease.</summary>
    public string Instancia { get; set; } = System.Environment.GetEnvironmentVariable("HOSTNAME") is { Length: > 0 } nome ? nome : System.Environment.MachineName;
}

/// <summary>
/// Buffer durável da coleta ativa, no MongoDB (ADR-005, research R7). Um documento por evento × destino,
/// com lease por <c>correlationId</c> para várias instâncias não quebrarem a ordem da paginação (RN65).
/// </summary>
public sealed class BufferDuravelMongo : IBufferDeEnvio, IDisposable
{
    internal const string ColecaoDoBuffer = "buffer_de_envio";
    internal const string ColecaoDeAceites = "aceites";
    internal const string ColecaoDeDescartes = "descartes";
    internal const string ColecaoDeDesistencias = "desistencias";

    private readonly IMongoCollection<BsonDocument> _buffer;
    private readonly IMongoCollection<BsonDocument> _aceites;
    private readonly IMongoCollection<BsonDocument> _descartes;
    private readonly IMongoCollection<BsonDocument> _desistencias;
    private readonly OpcoesDoEnvio _opcoes;
    private readonly string _instancia;
    private readonly SemaphoreSlim _indices = new(1, 1);
    private bool _indicesCriados;

    public BufferDuravelMongo(IMongoClient cliente, OpcoesDoEnvio opcoes, OpcoesDoBufferDuravel duravel)
    {
        ArgumentNullException.ThrowIfNull(cliente);
        ArgumentNullException.ThrowIfNull(opcoes);
        ArgumentNullException.ThrowIfNull(duravel);
        var banco = cliente.GetDatabase(duravel.Banco).WithWriteConcern(WriteConcern.WMajority);
        _buffer = banco.GetCollection<BsonDocument>(ColecaoDoBuffer);
        _aceites = banco.GetCollection<BsonDocument>(ColecaoDeAceites);
        _descartes = banco.GetCollection<BsonDocument>(ColecaoDeDescartes);
        _desistencias = banco.GetCollection<BsonDocument>(ColecaoDeDesistencias);
        _opcoes = opcoes;
        _instancia = $"{duravel.Instancia}:{Guid.NewGuid():N}";
    }

    public async ValueTask<MotivoDeDescarte?> GravarAsync(EventoNoBuffer item, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);
        await CriarIndicesAsync(cancellationToken).ConfigureAwait(false);
        var tamanho = await TamanhoAsync(item.Destino, cancellationToken).ConfigureAwait(false);
        if (tamanho >= _opcoes.LimiteRigidoDoBufferDuravel)
        {
            return MotivoDeDescarte.BufferCheio;
        }

        try
        {
            await _buffer.InsertOneAsync(ParaDocumento(item), cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (MongoWriteException erro) when (erro.WriteError.Category == ServerErrorCategory.DuplicateKey)
        {
            // O mesmo evento gravado de novo: já está no buffer (RN61).
        }

        return null;
    }

    public async ValueTask<IReadOnlyList<EventoNoBuffer>> ReservarLoteAsync(
        Destino destino, LimitesDoLote limites, TimeSpan maxEspera, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(limites);
        await CriarIndicesAsync(cancellationToken).ConfigureAwait(false);
        var agoraUtc = agora.UtcDateTime;
        var livre = Builders<BsonDocument>.Filter.Or(
            Builders<BsonDocument>.Filter.Eq("leaseAte", BsonNull.Value),
            Builders<BsonDocument>.Filter.Lte("leaseAte", agoraUtc));
        var candidatos = await _buffer.Find(Builders<BsonDocument>.Filter.And(
                Builders<BsonDocument>.Filter.Eq("destino", destino.Texto()),
                Builders<BsonDocument>.Filter.Lte("proximaTentativaEm", agoraUtc),
                Builders<BsonDocument>.Filter.Gt("prazoAte", agoraUtc),
                livre))
            .Sort(Builders<BsonDocument>.Sort.Ascending("gravadoEm").Ascending("sequencia"))
            .Limit(limites.MaxEventos)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        if (candidatos.Count == 0)
        {
            return [];
        }

        var elegiveis = await CabecasDasPaginacoesAsync(destino, candidatos, agoraUtc, cancellationToken).ConfigureAwait(false);
        var lote = Captura.Envio.Dominio.MontagemDoLote.Montar([.. elegiveis.Select(DeDocumento)], limites);
        if (lote.Count == 0)
        {
            return [];
        }

        var leaseAte = EmMilissegundos(agora + _opcoes.Lease);
        var ids = lote.Select(i => Id(i.EventId, destino)).ToList();
        await _buffer.UpdateManyAsync(
            Builders<BsonDocument>.Filter.And(Builders<BsonDocument>.Filter.In("_id", ids), livre),
            Builders<BsonDocument>.Update.Set("leaseAte", leaseAte).Set("dono", _instancia),
            cancellationToken: cancellationToken).ConfigureAwait(false);
        var meus = await _buffer.Find(Builders<BsonDocument>.Filter.And(
                Builders<BsonDocument>.Filter.In("_id", ids),
                Builders<BsonDocument>.Filter.Eq("dono", _instancia),
                Builders<BsonDocument>.Filter.Eq("leaseAte", leaseAte)))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var reservados = meus.Select(d => d["_id"].AsString).ToHashSet(StringComparer.Ordinal);
        return [.. lote.Where(i => reservados.Contains(Id(i.EventId, destino)))];
    }

    public async ValueTask ConfirmarAsync(Destino destino, IReadOnlyList<EventoNoBuffer> aceitos, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(aceitos);
        if (aceitos.Count == 0)
        {
            return;
        }

        var comPaginacao = aceitos.Where(a => a.CorrelationId is not null).ToList();
        if (comPaginacao.Count > 0)
        {
            var gravacoes = comPaginacao.Select(a => new ReplaceOneModel<BsonDocument>(
                Builders<BsonDocument>.Filter.Eq("_id", Id(a.EventId, destino)),
                new BsonDocument
                {
                    ["_id"] = Id(a.EventId, destino),
                    ["correlationId"] = a.CorrelationId,
                    ["destino"] = destino.Texto(),
                    ["aceitoEm"] = agora.UtcDateTime,
                })
            { IsUpsert = true });
            await _aceites.BulkWriteAsync(gravacoes, cancellationToken: cancellationToken).ConfigureAwait(false);
        }

        await Remover(destino, aceitos, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask DescartarAsync(
        Destino destino, IReadOnlyList<EventoNoBuffer> itens, MotivoDeDescarte motivo, string? motivoDoIngestor, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(itens);
        if (itens.Count == 0)
        {
            return;
        }

        await _descartes.InsertManyAsync(
            itens.Select(i => new BsonDocument
            {
                ["eventId"] = i.EventId.ToString("D"),
                ["destino"] = destino.Texto(),
                ["motivo"] = motivo.Texto(),
                ["motivoDoIngestor"] = (BsonValue?)motivoDoIngestor ?? BsonNull.Value,
                ["correlationId"] = (BsonValue?)i.CorrelationId ?? BsonNull.Value,
                ["em"] = agora.UtcDateTime,
            }),
            cancellationToken: cancellationToken).ConfigureAwait(false);

        if (motivo == MotivoDeDescarte.EnvioFalhou)
        {
            var desistencias = itens.Select(i => i.CorrelationId).OfType<string>().Distinct(StringComparer.Ordinal)
                .Select(c => new ReplaceOneModel<BsonDocument>(
                    Builders<BsonDocument>.Filter.Eq("_id", $"{c}:{destino.Texto()}"),
                    new BsonDocument { ["_id"] = $"{c}:{destino.Texto()}", ["correlationId"] = c, ["destino"] = destino.Texto(), ["em"] = agora.UtcDateTime })
                { IsUpsert = true })
                .ToList();
            if (desistencias.Count > 0)
            {
                await _desistencias.BulkWriteAsync(desistencias, cancellationToken: cancellationToken).ConfigureAwait(false);
            }
        }

        await Remover(destino, itens, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask DevolverAsync(Destino destino, IReadOnlyList<EventoNoBuffer> itens, DateTimeOffset proximaTentativa, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(itens);
        if (itens.Count == 0)
        {
            return;
        }

        await _buffer.UpdateManyAsync(
            Builders<BsonDocument>.Filter.And(
                Builders<BsonDocument>.Filter.In("_id", itens.Select(i => Id(i.EventId, destino))),
                Builders<BsonDocument>.Filter.Eq("dono", _instancia)),
            Builders<BsonDocument>.Update
                .Set("proximaTentativaEm", proximaTentativa.UtcDateTime)
                .Set("leaseAte", BsonNull.Value)
                .Inc("tentativas", 1),
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<IReadOnlyList<EventoNoBuffer>> VencidosAsync(Destino destino, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        await CriarIndicesAsync(cancellationToken).ConfigureAwait(false);
        var agoraUtc = agora.UtcDateTime;
        var vencidos = await _buffer.Find(Builders<BsonDocument>.Filter.And(
                Builders<BsonDocument>.Filter.Eq("destino", destino.Texto()),
                Builders<BsonDocument>.Filter.Lte("prazoAte", agoraUtc),
                Builders<BsonDocument>.Filter.Or(
                    Builders<BsonDocument>.Filter.Eq("leaseAte", BsonNull.Value),
                    Builders<BsonDocument>.Filter.Lte("leaseAte", agoraUtc))))
            .Limit(_opcoes.Lote.MaxEventos)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        if (vencidos.Count == 0)
        {
            return [];
        }

        // Reserva os vencidos para esta instância, para duas instâncias não desistirem do mesmo evento.
        var leaseAte = EmMilissegundos(agora + _opcoes.Lease);
        var ids = vencidos.Select(d => d["_id"].AsString).ToList();
        await _buffer.UpdateManyAsync(
            Builders<BsonDocument>.Filter.And(
                Builders<BsonDocument>.Filter.In("_id", ids),
                Builders<BsonDocument>.Filter.Or(
                    Builders<BsonDocument>.Filter.Eq("leaseAte", BsonNull.Value),
                    Builders<BsonDocument>.Filter.Lte("leaseAte", agoraUtc))),
            Builders<BsonDocument>.Update.Set("leaseAte", leaseAte).Set("dono", _instancia),
            cancellationToken: cancellationToken).ConfigureAwait(false);
        var meus = await _buffer.Find(Builders<BsonDocument>.Filter.And(
                Builders<BsonDocument>.Filter.In("_id", ids),
                Builders<BsonDocument>.Filter.Eq("dono", _instancia),
                Builders<BsonDocument>.Filter.Eq("leaseAte", leaseAte)))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. meus.Select(DeDocumento)];
    }

    public async ValueTask<long> TamanhoAsync(Destino destino, CancellationToken cancellationToken) =>
        await _buffer.CountDocumentsAsync(Builders<BsonDocument>.Filter.Eq("destino", destino.Texto()), cancellationToken: cancellationToken).ConfigureAwait(false);

    /// <summary>Cria os índices e os TTL na primeira vez (data-model.md).</summary>
    internal async Task CriarIndicesAsync(CancellationToken cancellationToken)
    {
        if (_indicesCriados)
        {
            return;
        }

        await _indices.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_indicesCriados)
            {
                return;
            }

            var chave = Builders<BsonDocument>.IndexKeys;
            await _buffer.Indexes.CreateManyAsync(
                [
                    new CreateIndexModel<BsonDocument>(chave.Ascending("destino").Ascending("proximaTentativaEm").Ascending("leaseAte"), new CreateIndexOptions { Name = "reserva" }),
                    new CreateIndexModel<BsonDocument>(chave.Ascending("destino").Ascending("correlationId").Ascending("sequencia"), new CreateIndexOptions { Name = "ordem" }),
                    new CreateIndexModel<BsonDocument>(chave.Ascending("prazoAte"), new CreateIndexOptions { Name = "prazo" }),
                ],
                cancellationToken).ConfigureAwait(false);
            await _aceites.Indexes.CreateManyAsync(
                [
                    new CreateIndexModel<BsonDocument>(chave.Ascending("correlationId").Ascending("destino"), new CreateIndexOptions { Name = "paginacao" }),
                    new CreateIndexModel<BsonDocument>(chave.Ascending("aceitoEm"), new CreateIndexOptions { Name = "ttl", ExpireAfter = TimeSpan.FromDays(7) }),
                ],
                cancellationToken).ConfigureAwait(false);
            await _descartes.Indexes.CreateOneAsync(
                new CreateIndexModel<BsonDocument>(chave.Ascending("em"), new CreateIndexOptions { Name = "ttl", ExpireAfter = TimeSpan.FromDays(30) }),
                cancellationToken: cancellationToken).ConfigureAwait(false);
            await _desistencias.Indexes.CreateOneAsync(
                new CreateIndexModel<BsonDocument>(chave.Ascending("em"), new CreateIndexOptions { Name = "ttl", ExpireAfter = TimeSpan.FromDays(7) }),
                cancellationToken: cancellationToken).ConfigureAwait(false);
            _indicesCriados = true;
        }
        finally
        {
            _indices.Release();
        }
    }

    public void Dispose() => _indices.Dispose();

    internal static string Id(Guid eventId, Destino destino) => $"{eventId:D}:{destino.Texto()}";

    /// <summary>O MongoDB guarda data-hora em milissegundos: o lease é comparado por igualdade.</summary>
    private static DateTime EmMilissegundos(DateTimeOffset instante) =>
        DateTimeOffset.FromUnixTimeMilliseconds(instante.ToUnixTimeMilliseconds()).UtcDateTime;

    /// <summary>
    /// De cada <c>correlationId</c>, só o documento de menor <c>sequencia</c> ainda no buffer pode sair, e só
    /// se nenhum documento daquela paginação estiver reservado por alguém (research R6).
    /// </summary>
    private async Task<List<BsonDocument>> CabecasDasPaginacoesAsync(Destino destino, List<BsonDocument> candidatos, DateTime agoraUtc, CancellationToken cancellationToken)
    {
        var correlacoes = candidatos.Where(c => c.Contains("correlationId") && !c["correlationId"].IsBsonNull)
            .Select(c => c["correlationId"].AsString).Distinct(StringComparer.Ordinal).ToList();
        if (correlacoes.Count == 0)
        {
            return candidatos;
        }

        var daPaginacao = await _buffer.Find(Builders<BsonDocument>.Filter.And(
                Builders<BsonDocument>.Filter.Eq("destino", destino.Texto()),
                Builders<BsonDocument>.Filter.In("correlationId", correlacoes)))
            .Project(Builders<BsonDocument>.Projection.Include("correlationId").Include("sequencia").Include("leaseAte"))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var menor = daPaginacao.GroupBy(d => d["correlationId"].AsString, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Min(d => d["sequencia"].ToInt64()), StringComparer.Ordinal);
        var emVoo = daPaginacao
            .Where(d => d.Contains("leaseAte") && !d["leaseAte"].IsBsonNull && d["leaseAte"].ToUniversalTime() > agoraUtc)
            .Select(d => d["correlationId"].AsString)
            .ToHashSet(StringComparer.Ordinal);

        return [.. candidatos.Where(c =>
        {
            if (!c.Contains("correlationId") || c["correlationId"].IsBsonNull)
            {
                return true;
            }

            var chave = c["correlationId"].AsString;
            return !emVoo.Contains(chave) && c["sequencia"].ToInt64() == menor[chave];
        })];
    }

    private Task<DeleteResult> Remover(Destino destino, IReadOnlyList<EventoNoBuffer> itens, CancellationToken cancellationToken) =>
        _buffer.DeleteManyAsync(Builders<BsonDocument>.Filter.In("_id", itens.Select(i => Id(i.EventId, destino))), cancellationToken);

    private static BsonDocument ParaDocumento(EventoNoBuffer item) => new()
    {
        ["_id"] = Id(item.EventId, item.Destino),
        ["eventId"] = item.EventId.ToString("D"),
        ["destino"] = item.Destino.Texto(),
        ["eventType"] = item.EventType,
        ["correlationId"] = (BsonValue?)item.CorrelationId ?? BsonNull.Value,
        ["sequencia"] = item.Sequencia,
        ["producedAt"] = item.ProducedAt.UtcDateTime,
        ["gravadoEm"] = item.GravadoEm.UtcDateTime,
        ["prazoAte"] = item.PrazoAte.UtcDateTime,
        ["proximaTentativaEm"] = item.ProximaTentativaEm.UtcDateTime,
        ["tentativas"] = item.Tentativas,
        ["leaseAte"] = BsonNull.Value,
        ["dono"] = BsonNull.Value,
        ["evento"] = System.Text.Encoding.UTF8.GetString(item.Json.Span),
    };

    private static EventoNoBuffer DeDocumento(BsonDocument documento) => new()
    {
        EventId = Guid.Parse(documento["eventId"].AsString),
        Destino = documento["destino"].AsString == Destino.ValidadorMqd.Texto() ? Destino.ValidadorMqd : Destino.ValidadorPcm,
        EventType = documento["eventType"].AsString,
        CorrelationId = documento["correlationId"].IsBsonNull ? null : documento["correlationId"].AsString,
        Sequencia = documento["sequencia"].ToInt64(),
        Json = System.Text.Encoding.UTF8.GetBytes(documento["evento"].AsString),
        ProducedAt = new DateTimeOffset(documento["producedAt"].ToUniversalTime(), TimeSpan.Zero),
        GravadoEm = new DateTimeOffset(documento["gravadoEm"].ToUniversalTime(), TimeSpan.Zero),
        PrazoAte = new DateTimeOffset(documento["prazoAte"].ToUniversalTime(), TimeSpan.Zero),
        Tentativas = documento["tentativas"].ToInt32(),
        ProximaTentativaEm = new DateTimeOffset(documento["proximaTentativaEm"].ToUniversalTime(), TimeSpan.Zero),
    };
}
