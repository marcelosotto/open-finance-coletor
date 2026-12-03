using MongoDB.Bson;
using MongoDB.Driver;
using OpenFinance.Coletor.Coleta.Agendamento;
using OpenFinance.Coletor.Coleta.Fluxos;
using OpenFinance.Coletor.Coleta.Operacao;
using OpenFinance.Coletor.Dominio.Agendamento;
using OpenFinance.Coletor.Dominio.Consentimentos;
using OpenFinance.Coletor.Dominio.Fluxos;
using OpenFinance.Coletor.Infra.Coleta;

namespace OpenFinance.Coletor.Infra.Fluxos;

/// <summary>
/// Os fluxos no MongoDB, um documento por recurso × fluxo (research R4). Cada fluxo guarda uma cópia do estado do
/// consentimento e do recurso, para o claim decidir só pelo índice.
/// </summary>
public sealed class RepositorioDeFluxosMongo(IMongoDatabase banco) : IRepositorioDeFluxos, IFluxosDaOperacao
{
    /// <summary>Na coleção <c>travas</c>: os fluxos ligados cuja criação já percorreu os recursos conhecidos.</summary>
    public const string LigadosAplicados = "fluxos-ligados-aplicados";

    private static readonly string[] Bloqueaveis = [EstadosDoFluxo.Ativo, EstadosDoFluxo.Desligado, EstadosDoFluxo.EmQuarentena];

    private readonly IMongoCollection<BsonDocument> _travas = banco.WithWriteConcern(WriteConcern.WMajority).GetCollection<BsonDocument>(ColecoesDaColeta.Travas);

    private readonly IMongoCollection<BsonDocument> _colecao = (banco ?? throw new ArgumentNullException(nameof(banco)))
        .WithWriteConcern(WriteConcern.WMajority)
        .GetCollection<BsonDocument>(ColecoesDaColeta.Fluxos);

    private static FilterDefinitionBuilder<BsonDocument> Filtro => Builders<BsonDocument>.Filter;

    private static UpdateDefinitionBuilder<BsonDocument> Atualizar => Builders<BsonDocument>.Update;

    public async Task GarantirAsync(IReadOnlyCollection<FluxoDesejado> fluxos, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(fluxos);
        if (fluxos.Count == 0)
        {
            return;
        }

        var u = Atualizar;
        var agoraBson = new BsonDateTime(agora.UtcDateTime);
        var operacoes = new List<WriteModel<BsonDocument>>(fluxos.Count);
        foreach (var f in fluxos)
        {
            operacoes.Add(new UpdateOneModel<BsonDocument>(
                Filtro.Eq("_id", f.Id),
                u.Combine(
                    u.SetOnInsert("transmissora", f.Transmissora),
                    u.SetOnInsert("consentId", f.ConsentId),
                    u.SetOnInsert("familia", f.Familia),
                    u.SetOnInsert("resourceId", f.ResourceId),
                    u.SetOnInsert("fluxo", f.Fluxo),
                    u.SetOnInsert("estado", f.Estado),
                    u.SetOnInsert("periodicidade", f.Periodicidade),
                    u.SetOnInsert("proximoVencimento", agoraBson),
                    u.SetOnInsert("leaseDono", BsonNull.Value),
                    u.SetOnInsert("leaseAte", BsonNull.Value),
                    u.SetOnInsert("leaseNumero", 0L),
                    u.SetOnInsert("criadoEm", agoraBson),
                    u.Set("consentimentoAutorizado", f.ConsentimentoAutorizado),
                    u.Set<BsonValue>("expiraEm", f.ExpiraEm is { } expira ? new BsonDateTime(expira.UtcDateTime) : BsonNull.Value),
                    u.Set("recursoDisponivel", f.RecursoDisponivel),
                    u.Set<BsonValue>("statusDoRecurso", f.StatusDoRecurso is { } status ? new BsonString(status) : BsonNull.Value)))
            {
                IsUpsert = true,
            });
        }

        await _colecao.BulkWriteAsync(operacoes, new BulkWriteOptions { IsOrdered = false }, cancellationToken).ConfigureAwait(false);
    }

    public async Task<long> AtualizarConsentimentoAsync(Consentimento consentimento, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(consentimento);
        var doConsentimento = Filtro.Eq("consentId", consentimento.ConsentId);
        var copia = await _colecao.UpdateManyAsync(
            doConsentimento,
            Atualizar.Combine(
                Atualizar.Set("consentimentoAutorizado", consentimento.Estado == EstadosDoConsentimento.Autorizado),
                Atualizar.Set<BsonValue>("expiraEm", consentimento.ExpiraEm is { } expira ? new BsonDateTime(expira.UtcDateTime) : BsonNull.Value)),
            cancellationToken: cancellationToken).ConfigureAwait(false);

        string? motivo = consentimento.Estado == EstadosDoConsentimento.Rejeitado
            ? MotivosDoFluxo.ConsentimentoRevogado
            : consentimento.VencidoEm(agora) ? MotivosDoFluxo.ConsentimentoVencido : null;
        if (motivo is null)
        {
            return copia.ModifiedCount;
        }

        var bloqueio = await _colecao.UpdateManyAsync(
            doConsentimento & Filtro.In("estado", Bloqueaveis),
            Bloquear(motivo),
            cancellationToken: cancellationToken).ConfigureAwait(false);
        return copia.ModifiedCount + bloqueio.ModifiedCount;
    }

    public async Task<long> BloquearVencidosAsync(DateTimeOffset ate, CancellationToken cancellationToken)
    {
        var resultado = await _colecao.UpdateManyAsync(
            Filtro.In("estado", Bloqueaveis) & Filtro.Lte("expiraEm", new BsonDateTime(ate.UtcDateTime)),
            Bloquear(MotivosDoFluxo.ConsentimentoVencido),
            cancellationToken: cancellationToken).ConfigureAwait(false);
        return resultado.ModifiedCount;
    }

    public async Task<long> MarcarRecursosAusentesAsync(string consentId, IReadOnlyCollection<string> presentes, CancellationToken cancellationToken)
    {
        var resultado = await _colecao.UpdateManyAsync(
            Filtro.Eq("consentId", consentId) & Filtro.Ne("familia", Familias.Recursos) & Filtro.Nin("resourceId", presentes),
            Atualizar.Combine(Atualizar.Set("recursoDisponivel", false), Atualizar.Set("statusDoRecurso", "AUSENTE_NA_API_DE_RECURSOS")),
            cancellationToken: cancellationToken).ConfigureAwait(false);
        return resultado.ModifiedCount;
    }

    public async Task<long> DesligarAsync(string familia, string fluxo, CancellationToken cancellationToken)
    {
        var resultado = await _colecao.UpdateManyAsync(
            DoFluxo(familia, fluxo) & Filtro.Eq("estado", EstadosDoFluxo.Ativo),
            Atualizar.Combine(Atualizar.Set("estado", EstadosDoFluxo.Desligado), Atualizar.Set("motivo", MotivosDoFluxo.FluxoDesligado)),
            cancellationToken: cancellationToken).ConfigureAwait(false);
        return resultado.ModifiedCount;
    }

    public async Task<long> LigarAsync(string familia, string fluxo, CancellationToken cancellationToken)
    {
        var resultado = await _colecao.UpdateManyAsync(
            DoFluxo(familia, fluxo) & Filtro.Eq("estado", EstadosDoFluxo.Desligado),
            Atualizar.Combine(Atualizar.Set("estado", EstadosDoFluxo.Ativo), Atualizar.Set("motivo", BsonNull.Value)),
            cancellationToken: cancellationToken).ConfigureAwait(false);
        return resultado.ModifiedCount;
    }

    public async Task<long> AtualizarPeriodicidadeAsync(string familia, string fluxo, string periodicidade, CancellationToken cancellationToken)
    {
        var resultado = await _colecao.UpdateManyAsync(
            DoFluxo(familia, fluxo) & Filtro.Ne("periodicidade", periodicidade),
            Atualizar.Set("periodicidade", periodicidade),
            cancellationToken: cancellationToken).ConfigureAwait(false);
        return resultado.ModifiedCount;
    }

    public async Task<IReadOnlySet<string>> LigadosAplicadosAsync(CancellationToken cancellationToken)
    {
        var documento = await _travas.Find(Filtro.Eq("_id", LigadosAplicados)).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        return documento is null
            ? new HashSet<string>(StringComparer.Ordinal)
            : new HashSet<string>(documento["ligados"].AsBsonArray.Select(l => l.AsString), StringComparer.Ordinal);
    }

    public Task GravarLigadosAplicadosAsync(IReadOnlyCollection<string> ligados, CancellationToken cancellationToken) =>
        _travas.UpdateOneAsync(
            Filtro.Eq("_id", LigadosAplicados),
            Atualizar.Set("ligados", new BsonArray(ligados)),
            new UpdateOptions { IsUpsert = true },
            cancellationToken);

    public async Task<IReadOnlyList<FluxoPego>> PegarAsync(
        string transmissora, int teto, string dono, DateTimeOffset agora, DateTimeOffset ate, CancellationToken cancellationToken)
    {
        var agoraBson = new BsonDateTime(agora.UtcDateTime);
        var elegivel = Filtro.Eq("transmissora", transmissora)
            & Filtro.Eq("estado", EstadosDoFluxo.Ativo)
            & Filtro.Eq("consentimentoAutorizado", true)
            & Filtro.Eq("recursoDisponivel", true)
            & (Filtro.Eq("expiraEm", BsonNull.Value) | Filtro.Gt("expiraEm", agoraBson))
            & Filtro.Lte("proximoVencimento", agoraBson)
            & (Filtro.Eq("leaseAte", BsonNull.Value) | Filtro.Lte("leaseAte", agoraBson));
        var lease = Atualizar.Combine(
            Atualizar.Set("leaseDono", dono),
            Atualizar.Set("leaseAte", new BsonDateTime(ate.UtcDateTime)),
            Atualizar.Inc("leaseNumero", 1L));
        var opcoes = new FindOneAndUpdateOptions<BsonDocument>
        {
            Sort = Builders<BsonDocument>.Sort.Ascending("proximoVencimento"),
            ReturnDocument = ReturnDocument.After,
        };
        var pegos = new List<FluxoPego>(teto);
        while (pegos.Count < teto)
        {
            var documento = await _colecao.FindOneAndUpdateAsync(elegivel, lease, opcoes, cancellationToken).ConfigureAwait(false);
            if (documento is null)
            {
                break;
            }

            pegos.Add(new FluxoPego(
                documento["_id"].AsString,
                documento["transmissora"].AsString,
                documento["consentId"].AsString,
                documento["familia"].AsString,
                documento["resourceId"].AsString,
                documento["fluxo"].AsString,
                documento["periodicidade"].AsString,
                dono,
                documento["leaseNumero"].ToInt64(),
                documento.GetValue("dataCoberta", BsonNull.Value) is { IsValidDateTime: true } coberta ? DateOnly.FromDateTime(coberta.ToUniversalTime()) : null,
                documento.GetValue("falhasSeguidas", 0).ToInt32(),
                documento.GetValue("criadoEm", BsonNull.Value) is { IsValidDateTime: true } criado ? new DateTimeOffset(criado.ToUniversalTime(), TimeSpan.Zero) : null));
        }

        return pegos;
    }

    public async Task<IReadOnlyCollection<string>> RenovarAsync(IReadOnlyCollection<FluxoPego> fluxos, DateTimeOffset ate, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(fluxos);
        var perdidos = new List<string>();
        foreach (var fluxo in fluxos)
        {
            var resultado = await _colecao.UpdateOneAsync(
                Posse(fluxo),
                Atualizar.Set("leaseAte", new BsonDateTime(ate.UtcDateTime)),
                cancellationToken: cancellationToken).ConfigureAwait(false);
            if (resultado.MatchedCount == 0)
            {
                perdidos.Add(fluxo.Id);
            }
        }

        return perdidos;
    }

    public async Task<bool> GravarResultadoAsync(FluxoPego fluxo, ResultadoDaExecucao resultado, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(fluxo);
        ArgumentNullException.ThrowIfNull(resultado);

        // Um só $set por pipeline, com a cerca do lease no filtro: o estado novo pode depender do estado atual (R2).
        var mudancas = new BsonDocument
        {
            ["leaseAte"] = BsonNull.Value,
            ["leaseDono"] = BsonNull.Value,
            ["ultimaExecucaoEm"] = new BsonDateTime(agora.UtcDateTime),
            ["ultimoDesfecho"] = Literal(resultado.Desfecho),
        };
        var reacao = resultado.Reacao;
        if (reacao?.EstadoNovo is null)
        {
            var proximo = (reacao is null ? resultado.ProximoVencimento : reacao.ProximoVencimento) ?? Vencimento.Proximo(agora, fluxo.Periodicidade);
            mudancas["proximoVencimento"] = new BsonDateTime(proximo.UtcDateTime);
        }

        if (reacao is not null)
        {
            mudancas["falhasSeguidas"] = reacao.FalhasSeguidas;
            mudancas["ultimoCodigoDeErro"] = resultado.CodigoDeErro is { } codigo ? Literal(codigo) : BsonNull.Value;
            switch (reacao.EstadoNovo)
            {
                case EstadosDoFluxo.Bloqueado:
                    // O bloqueio vence o desligado e a quarentena (data model da spec 004).
                    mudancas["estado"] = EstadosDoFluxo.Bloqueado;
                    mudancas["motivo"] = Literal(reacao.Motivo!);
                    break;
                case EstadosDoFluxo.EmQuarentena:
                    // Só o fluxo ativo entra em quarentena; o desligado continua desligado, com a contagem (FR-003).
                    var ativo = new BsonDocument("$eq", new BsonArray { "$estado", EstadosDoFluxo.Ativo });
                    mudancas["estado"] = new BsonDocument("$cond", new BsonArray { ativo, EstadosDoFluxo.EmQuarentena, "$estado" });
                    mudancas["motivo"] = new BsonDocument("$cond", new BsonArray { ativo, Literal(reacao.Motivo!), "$motivo" });
                    break;
            }
        }

        if (resultado.DataCoberta is { } coberta)
        {
            mudancas["dataCoberta"] = new BsonDateTime(coberta.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        }

        if (resultado.CorrelationId is { } correlationId)
        {
            mudancas["ultimoCorrelationId"] = Literal(correlationId);
        }

        if (resultado.Falha is { } falha)
        {
            // A última falha, sobrescrita a cada coleta sem sucesso (RN96).
            mudancas["ultimaFalhaEm"] = new BsonDateTime(falha.Em.UtcDateTime);
            mudancas["ultimaFalha"] = new BsonDocument("$literal", DocumentoDaFalha.Para(falha));
        }

        var pipeline = new EmptyPipelineDefinition<BsonDocument>().AppendStage<BsonDocument, BsonDocument, BsonDocument>(new BsonDocument("$set", mudancas));
        var gravacao = await _colecao.UpdateOneAsync(Posse(fluxo), Atualizar.Pipeline(pipeline), cancellationToken: cancellationToken).ConfigureAwait(false);
        return gravacao.MatchedCount == 1;
    }

    public async Task<IReadOnlyDictionary<string, long>> VencidosPorTransmissoraAsync(DateTimeOffset agora, CancellationToken cancellationToken)
    {
        var agoraBson = new BsonDateTime(agora.UtcDateTime);
        var naFila = Filtro.Eq("estado", EstadosDoFluxo.Ativo)
            & Filtro.Eq("consentimentoAutorizado", true)
            & Filtro.Eq("recursoDisponivel", true)
            & (Filtro.Eq("expiraEm", BsonNull.Value) | Filtro.Gt("expiraEm", agoraBson))
            & Filtro.Lte("proximoVencimento", agoraBson);
        var grupos = await _colecao.Aggregate()
            .Match(naFila)
            .Group(new BsonDocument { ["_id"] = "$transmissora", ["n"] = new BsonDocument("$sum", 1) })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return grupos.ToDictionary(g => g["_id"].AsString, g => g["n"].ToInt64(), StringComparer.Ordinal);
    }

    public async Task<IReadOnlyList<string>> TransmissorasComFluxoAsync(CancellationToken cancellationToken)
    {
        var cursor = await _colecao.DistinctAsync<string>("transmissora", Filtro.Eq("estado", EstadosDoFluxo.Ativo), cancellationToken: cancellationToken)
            .ConfigureAwait(false);
        return await cursor.ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<FluxoDaOperacao>> ListarAsync(FiltroDeFluxos filtro, int teto, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        // Com ids e sem estado, vêm em qualquer estado: o fluxo ativo aparece como não reativável (FR-011).
        var condicao = Filtro.Empty;
        if (filtro.Ids is { Count: > 0 } ids)
        {
            condicao &= Filtro.In("_id", ids);
        }

        if (filtro.Estado is { Length: > 0 } estado)
        {
            condicao &= Filtro.Eq("estado", estado);
        }
        else if (filtro.Ids is not { Count: > 0 })
        {
            condicao &= Filtro.In("estado", [EstadosDoFluxo.EmQuarentena, EstadosDoFluxo.Bloqueado]);
        }

        if (filtro.Transmissora is { Length: > 0 } transmissora)
        {
            condicao &= Filtro.Eq("transmissora", transmissora);
        }

        if (filtro.Familia is { Length: > 0 } familia)
        {
            condicao &= Filtro.Eq("familia", familia);
        }

        var documentos = await _colecao.Find(condicao).Sort(Builders<BsonDocument>.Sort.Ascending("_id")).Limit(teto).ToListAsync(cancellationToken).ConfigureAwait(false);
        return documentos.ConvertAll(d => new FluxoDaOperacao(
            d["_id"].AsString,
            d["transmissora"].AsString,
            d["consentId"].AsString,
            d["familia"].AsString,
            d["fluxo"].AsString,
            d["estado"].AsString,
            Texto(d, "motivo"),
            d.GetValue("falhasSeguidas", 0).ToInt32(),
            Texto(d, "ultimoCodigoDeErro"),
            Texto(d, "ultimoDesfecho"),
            Texto(d, "resourceId")));
    }

    public async Task<bool> ReativarAsync(string id, string estadoEsperado, string estadoNovo, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        var resultado = await _colecao.UpdateOneAsync(
            Filtro.Eq("_id", id) & Filtro.Eq("estado", estadoEsperado),
            Atualizar.Combine(
                Atualizar.Set("estado", estadoNovo),
                Atualizar.Set<BsonValue>("motivo", estadoNovo == EstadosDoFluxo.Desligado ? new BsonString(MotivosDoFluxo.FluxoDesligado) : BsonNull.Value),
                Atualizar.Set("falhasSeguidas", 0),
                Atualizar.Set("ultimoCodigoDeErro", BsonNull.Value),
                Atualizar.Set("proximoVencimento", new BsonDateTime(agora.UtcDateTime)),
                Atualizar.Set("leaseDono", BsonNull.Value),
                Atualizar.Set("leaseAte", BsonNull.Value)),
            cancellationToken: cancellationToken).ConfigureAwait(false);
        return resultado.ModifiedCount == 1;
    }

    private static string? Texto(BsonDocument documento, string campo) =>
        documento.GetValue(campo, BsonNull.Value) is { IsString: true } valor ? valor.AsString : null;

    private static FilterDefinition<BsonDocument> Posse(FluxoPego fluxo) =>
        Filtro.Eq("_id", fluxo.Id) & Filtro.Eq("leaseDono", fluxo.LeaseDono) & Filtro.Eq("leaseNumero", fluxo.LeaseNumero);

    private static FilterDefinition<BsonDocument> DoFluxo(string familia, string fluxo) =>
        Filtro.Eq("familia", familia) & Filtro.Eq("fluxo", fluxo);

    /// <summary>Um texto no pipeline, sem ser lido como campo (<c>$...</c>).</summary>
    private static BsonDocument Literal(string valor) => new("$literal", valor);

    private static UpdateDefinition<BsonDocument> Bloquear(string motivo) =>
        Atualizar.Combine(Atualizar.Set("estado", EstadosDoFluxo.Bloqueado), Atualizar.Set("motivo", motivo));
}
