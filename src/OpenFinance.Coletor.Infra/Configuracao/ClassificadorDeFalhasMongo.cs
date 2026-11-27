using MongoDB.Driver;
using OpenFinance.Coletor.Coleta.Operacao;

namespace OpenFinance.Coletor.Infra.Configuracao;

/// <summary>Os erros do driver do MongoDB que querem dizer "o banco não respondeu" (503 na API de operação).</summary>
public sealed class ClassificadorDeFalhasMongo : IClassificadorDeFalhas
{
    /// <remarks>
    /// <see cref="MongoConnectionException"/> cobre a conexão perdida, recusada ou sem autenticação; as outras duas
    /// aparecem na troca do primário do conjunto de réplicas. A seleção de servidor sem resposta chega como
    /// <see cref="TimeoutException"/>, que a API já trata.
    /// </remarks>
    public bool BancoIndisponivel(Exception erro) =>
        erro is MongoConnectionException or MongoNotPrimaryException or MongoNodeIsRecoveringException;
}
