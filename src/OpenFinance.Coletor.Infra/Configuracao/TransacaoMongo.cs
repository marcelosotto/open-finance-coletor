using MongoDB.Driver;

namespace OpenFinance.Coletor.Infra.Configuracao;

/// <summary>
/// Grava a mudança e o registro do histórico numa transação só: ou valem os dois, ou nenhum (RN84). O MongoDB do
/// Coletor roda como conjunto de réplicas em todo ambiente, o que a transação exige.
/// </summary>
internal static class TransacaoMongo
{
    private static readonly TransactionOptions Opcoes = new(readConcern: ReadConcern.Snapshot, writeConcern: WriteConcern.WMajority);

    /// <remarks>O driver repete o trabalho nos erros transitórios da transação; por isso ele só usa o que recebe.</remarks>
    public static async Task<T> ExecutarAsync<T>(IMongoDatabase banco, Func<IClientSessionHandle, CancellationToken, Task<T>> trabalho, CancellationToken cancellationToken)
    {
        using var sessao = await banco.Client.StartSessionAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
        return await sessao.WithTransactionAsync(trabalho, Opcoes, cancellationToken).ConfigureAwait(false);
    }
}
