using MongoDB.Bson;
using MongoDB.Driver;
using OpenFinance.Coletor.Coleta.Configuracao;
using OpenFinance.Coletor.Coleta.Fluxos;
using OpenFinance.Coletor.Dominio.Configuracao;
using OpenFinance.Coletor.Dominio.Fluxos;
using OpenFinance.Coletor.Infra.Coleta;
using OpenFinance.Coletor.Infra.Configuracao;
using OpenFinance.Coletor.Infra.Fluxos;
using OpenFinance.Coletor.Testes.Integracao.Infraestrutura;

namespace OpenFinance.Coletor.Testes.Integracao.Operacao;

/// <summary>Sem o registro no histórico, a mudança não vale: a transação desfaz tudo (RN84).</summary>
public sealed class TransacaoDoHistoricoTests(ContainersFixture containers) : IDisposable
{
    private static readonly Autoria Helena = new("helena", "engenharia", "mudança de teste aprovada", null, null, "c-1");

    private readonly IMongoDatabase _banco = new MongoClient(containers.ConexaoDoMongo).GetDatabase($"transacao-{Guid.NewGuid():N}");

    public void Dispose() => _banco.Client.DropDatabase(_banco.DatabaseNamespace.DatabaseName);

    /// <summary>A partir daqui, o histórico recusa todo registro novo.</summary>
    private Task<BsonDocument> HistoricoRecusaTudoAsync() => _banco.RunCommandAsync<BsonDocument>(
        new BsonDocument
        {
            ["collMod"] = ColecoesDaColeta.Historico,
            ["validator"] = new BsonDocument("$jsonSchema", new BsonDocument("required", new BsonArray { "campoQueNinguemGrava" })),
        },
        cancellationToken: TestContext.Current.CancellationToken);

    private Task<long> RegistrosAsync() =>
        _banco.GetCollection<BsonDocument>(ColecoesDaColeta.Historico).CountDocumentsAsync(FilterDefinition<BsonDocument>.Empty, cancellationToken: TestContext.Current.CancellationToken);

    [Fact]
    public async Task A_secao_nao_muda_se_o_historico_falha()
    {
        var repositorio = new RepositorioDeSecoesMongo(_banco);
        var inicial = JsonDasSecoes.Escrever(ValorDaCota.Padrao);
        Assert.True(await repositorio.SemearAsync(Secoes.Cota, inicial, DateTimeOffset.UtcNow, TestContext.Current.CancellationToken));
        await HistoricoRecusaTudoAsync();

        await Assert.ThrowsAsync<MongoWriteException>(() =>
            repositorio.GravarAsync(Secoes.Cota, 1, JsonDasSecoes.Escrever(new ValorDaCota(15, 70)), Helena, DateTimeOffset.UtcNow, TestContext.Current.CancellationToken));

        var gravada = await repositorio.LerAsync(Secoes.Cota, TestContext.Current.CancellationToken);
        Assert.Equal(1, gravada!.Versao);
        Assert.Equal(ValorDaCota.Padrao, JsonDasSecoes.Ler<ValorDaCota>(gravada.ValorJson));
        Assert.Equal(1, await RegistrosAsync());
    }

    [Fact]
    public async Task A_semente_nao_fica_sem_historico()
    {
        await _banco.CreateCollectionAsync(ColecoesDaColeta.Historico, cancellationToken: TestContext.Current.CancellationToken);
        await HistoricoRecusaTudoAsync();
        var repositorio = new RepositorioDeSecoesMongo(_banco);

        await Assert.ThrowsAsync<MongoWriteException>(() =>
            repositorio.SemearAsync(Secoes.Cota, JsonDasSecoes.Escrever(ValorDaCota.Padrao), DateTimeOffset.UtcNow, TestContext.Current.CancellationToken));

        Assert.Null(await repositorio.LerAsync(Secoes.Cota, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Os_fluxos_nao_mudam_se_o_historico_falha()
    {
        var repositorio = new RepositorioDaConfiguracaoMongo(_banco);
        Assert.True(await repositorio.SemearAsync(ConfiguracaoDeFluxos.Padrao(), DateTimeOffset.UtcNow, TestContext.Current.CancellationToken));
        await HistoricoRecusaTudoAsync();
        var nova = ConfiguracaoDeFluxos.Padrao() with { PeriodicidadeDeRecursos = "P2D" };

        await Assert.ThrowsAsync<MongoWriteException>(() =>
            repositorio.GravarAsync(new MudancaDeConfiguracao(1, nova, "helena", "recursos a cada dois dias", "c-2"), DateTimeOffset.UtcNow, TestContext.Current.CancellationToken));

        var gravada = await repositorio.LerAsync(TestContext.Current.CancellationToken);
        Assert.Equal(1, gravada!.Versao);
        Assert.Equal(ConfiguracaoDeFluxos.Padrao().PeriodicidadeDeRecursos, gravada.Valor.PeriodicidadeDeRecursos);
    }

    [Fact]
    public async Task A_transmissora_nao_muda_nem_nasce_se_o_historico_falha()
    {
        var transmissoras = new TransmissorasMongo(_banco);
        var estavel = await transmissoras.CadastrarAsync("11111111-1111-4111-8111-111111111111", "Banco Estável", true, Helena, TestContext.Current.CancellationToken);
        await HistoricoRecusaTudoAsync();

        await Assert.ThrowsAsync<MongoWriteException>(() =>
            transmissoras.MudarAsync(estavel.OrganisationId, estavel.Versao, null, false, Helena, TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<MongoWriteException>(() =>
            transmissoras.CadastrarAsync("22222222-2222-4222-8222-222222222222", "Banco Lento", true, Helena, TestContext.Current.CancellationToken));

        var depois = await transmissoras.ObterAsync(estavel.OrganisationId, TestContext.Current.CancellationToken);
        Assert.Equal((1L, true), (depois!.Versao, depois.Ativa));
        Assert.Null(await transmissoras.ObterAsync("22222222-2222-4222-8222-222222222222", TestContext.Current.CancellationToken));
    }
}
