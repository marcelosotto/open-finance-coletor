using Microsoft.Extensions.Hosting;
using MongoDB.Driver;

namespace OpenFinance.Coletor.Infra.Coleta;

/// <summary>Cria os índices da coleta na subida, antes dos serviços que gravam.</summary>
public sealed class CriacaoDosIndices(IMongoDatabase banco) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken) => Indices.CriarAsync(banco, cancellationToken);

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
