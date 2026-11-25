using MongoDB.Bson;
using MongoDB.Driver;
using OpenFinance.Coletor.Coleta.Fluxos;
using OpenFinance.Coletor.Dominio.Consentimentos;
using OpenFinance.Coletor.Dominio.Fluxos;
using OpenFinance.Coletor.Infra.Coleta;

namespace OpenFinance.Coletor.Infra.Fluxos;

/// <summary>
/// Os fluxos no MongoDB, um documento por recurso × fluxo (research R4). Cada fluxo guarda uma cópia do estado do
/// consentimento e do recurso, para o claim decidir só pelo índice.
/// </summary>
public sealed class RepositorioDeFluxosMongo(IMongoDatabase banco) : IRepositorioDeFluxos
{
    /// <summary>Na coleção <c>travas</c>: os fluxos ligados cuja criação já percorreu os recursos conhecidos.</summary>
    public const string LigadosAplicados = "fluxos-ligados-aplicados";

    private static readonly string[] Bloqueaveis = [EstadosDoFluxo.Ativo, EstadosDoFluxo.Desligado];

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

    private static FilterDefinition<BsonDocument> DoFluxo(string familia, string fluxo) =>
        Filtro.Eq("familia", familia) & Filtro.Eq("fluxo", fluxo);

    private static UpdateDefinition<BsonDocument> Bloquear(string motivo) =>
        Atualizar.Combine(Atualizar.Set("estado", EstadosDoFluxo.Bloqueado), Atualizar.Set("motivo", motivo));
}
