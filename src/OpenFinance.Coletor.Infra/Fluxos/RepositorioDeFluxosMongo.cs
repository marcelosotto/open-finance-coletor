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
    private static readonly string[] Bloqueaveis = [EstadosDoFluxo.Ativo, EstadosDoFluxo.Desligado];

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

    private static UpdateDefinition<BsonDocument> Bloquear(string motivo) =>
        Atualizar.Combine(Atualizar.Set("estado", EstadosDoFluxo.Bloqueado), Atualizar.Set("motivo", motivo));
}
