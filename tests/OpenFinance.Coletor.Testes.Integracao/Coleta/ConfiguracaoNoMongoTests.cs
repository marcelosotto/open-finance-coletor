using Microsoft.Extensions.Logging.Abstractions;
using MongoDB.Bson;
using MongoDB.Driver;
using OpenFinance.Coletor.Coleta;
using OpenFinance.Coletor.Coleta.Execucao;
using OpenFinance.Coletor.Coleta.Fluxos;
using OpenFinance.Coletor.Coleta.Operacao;
using OpenFinance.Coletor.Dominio.Fluxos;
using OpenFinance.Coletor.Infra.Coleta;
using OpenFinance.Coletor.Infra.Fluxos;
using OpenFinance.Coletor.Testes.Compartilhado.Coleta;
using OpenFinance.Coletor.Testes.Integracao.Infraestrutura;

namespace OpenFinance.Coletor.Testes.Integracao.Coleta;

/// <summary>A configuração de fluxos no MongoDB, com versão, histórico e releitura (T016, US4).</summary>
public sealed class ConfiguracaoNoMongoTests(ContainersFixture containers) : IDisposable
{
    private readonly IMongoDatabase _banco = new MongoClient(containers.ConexaoDoMongo).GetDatabase($"configuracao-{Guid.NewGuid():N}");

    public void Dispose() => _banco.Client.DropDatabase(_banco.DatabaseNamespace.DatabaseName);

    private IMongoCollection<BsonDocument> Historico => _banco.GetCollection<BsonDocument>(ColecoesDaColeta.Historico);

    private RepositorioDaConfiguracaoMongo Repositorio() => new(_banco);

    private ConfiguracaoDosFluxos Servico() => new(Repositorio(), AmbienteDaColetaAtiva.Catalogo, new OpcoesDaColetaAtiva(), new MetricasDaColeta(), TimeProvider.System);

    private ConfiguracaoDeFluxosDoRepositorio Instancia(ConfiguracaoDeFluxos? inicial = null) => new(
        Repositorio(), inicial ?? ConfiguracaoDeFluxos.Padrao(), TimeSpan.FromMilliseconds(50), AmbienteDaColetaAtiva.Catalogo, 0.2, TimeProvider.System,
        NullLogger<ConfiguracaoDeFluxosDoRepositorio>.Instance);

    private static ConfiguracaoDeFluxos FaturasMensais(ConfiguracaoDeFluxos atual) => atual with
    {
        Ligados = [.. atual.Ligados.Select(l => l.Fluxo == "faturas" ? l with { Periodicidade = "P2M" } : l)],
    };

    [Fact]
    public async Task Duas_instancias_semeiam_uma_vez_so_na_versao_1()
    {
        var a = Instancia();
        var b = Instancia();

        await Task.WhenAll(a.AtualizarAsync(true, CancellationToken.None), b.AtualizarAsync(true, CancellationToken.None));

        Assert.Equal((1, 1), (a.Versao, b.Versao));
        var semente = await Historico.Find(FilterDefinition<BsonDocument>.Empty).SingleAsync();
        Assert.Equal((RepositorioDaConfiguracaoMongo.UsuarioDaSemente, 1L), (semente["usuario"].AsString, semente["versao"].ToInt64()));
        Assert.True(semente["antes"].IsBsonNull);
    }

    [Fact]
    public async Task A_mudanca_com_a_versao_certa_grava_o_historico_com_antes_e_depois()
    {
        await Instancia().AtualizarAsync(true, CancellationToken.None);
        var atual = (await Servico().LerAsync(CancellationToken.None))!;

        var nova = await Servico().MudarAsync(new MudancaDeConfiguracao(atual.Versao, FaturasMensais(atual.Valor), "rafael", "faturas a cada dois meses", "c-1"), CancellationToken.None);

        Assert.Equal(2, nova.Versao);
        Assert.Equal("P2M", nova.Valor.Ligado(Familias.Cartao, "faturas")!.Periodicidade);
        var registro = await Historico.Find(Builders<BsonDocument>.Filter.Eq("versao", 2L)).SingleAsync();
        Assert.Equal(("rafael", "faturas a cada dois meses", "c-1"), (registro["usuario"].AsString, registro["motivo"].AsString, registro["correlationId"].AsString));
        Assert.Contains(registro["antes"]["ligados"].AsBsonArray, l => l["fluxo"] == "faturas" && l["periodicidade"] != "P2M");
        Assert.Contains(registro["depois"]["ligados"].AsBsonArray, l => l["fluxo"] == "faturas" && l["periodicidade"] == "P2M");
    }

    [Fact]
    public async Task A_versao_antiga_e_recusada_e_nada_muda()
    {
        await Instancia().AtualizarAsync(true, CancellationToken.None);
        var atual = (await Servico().LerAsync(CancellationToken.None))!;
        await Servico().MudarAsync(new MudancaDeConfiguracao(1, FaturasMensais(atual.Valor), "rafael", "primeira", "c-1"), CancellationToken.None);

        await Assert.ThrowsAsync<VersaoDesatualizadaException>(() => Servico().MudarAsync(new MudancaDeConfiguracao(1, atual.Valor, "helena", "segunda", "c-2"), CancellationToken.None));

        Assert.Equal(2, (await Servico().LerAsync(CancellationToken.None))!.Versao);
        Assert.Equal(2, await Historico.CountDocumentsAsync(FilterDefinition<BsonDocument>.Empty));
    }

    [Fact]
    public async Task Configuracao_invalida_ou_sem_motivo_e_recusada()
    {
        await Instancia().AtualizarAsync(true, CancellationToken.None);
        var atual = (await Servico().LerAsync(CancellationToken.None))!;
        var diaria = atual.Valor with { Ligados = [.. atual.Valor.Ligados.Select(l => l.Fluxo == "transacoes" && l.Familia == Familias.Contas ? l with { Periodicidade = "PT1H" } : l)] };

        var semMotivo = await Assert.ThrowsAsync<PedidoInvalidoException>(() => Servico().MudarAsync(new MudancaDeConfiguracao(1, atual.Valor, "rafael", " ", "c"), CancellationToken.None));
        var semUsuario = await Assert.ThrowsAsync<PedidoInvalidoException>(() => Servico().MudarAsync(new MudancaDeConfiguracao(1, atual.Valor, null, "motivo", "c"), CancellationToken.None));
        var invalida = await Assert.ThrowsAsync<PedidoInvalidoException>(() => Servico().MudarAsync(new MudancaDeConfiguracao(1, diaria, "rafael", "motivo", "c"), CancellationToken.None));
        var foraDoCatalogo = await Assert.ThrowsAsync<PedidoInvalidoException>(() => Servico().MudarAsync(
            new MudancaDeConfiguracao(1, atual.Valor with { VersoesDesligadas = ["accounts:v99"] }, "rafael", "motivo", "c"), CancellationToken.None));

        Assert.Contains(semMotivo.Motivos, m => m.Contains("motivo", StringComparison.Ordinal));
        Assert.Contains(semUsuario.Motivos, m => m.Contains("usuário", StringComparison.Ordinal));
        Assert.NotEmpty(invalida.Motivos);
        Assert.Contains(foraDoCatalogo.Motivos, m => m.Contains("accounts:v99", StringComparison.Ordinal));
        Assert.Equal(1, (await Servico().LerAsync(CancellationToken.None))!.Versao);
    }

    [Fact]
    public async Task A_releitura_leva_a_versao_nova_a_todas_as_instancias()
    {
        var a = Instancia();
        var b = Instancia();
        await a.StartAsync(CancellationToken.None);
        await b.StartAsync(CancellationToken.None);
        var atual = (await Servico().LerAsync(CancellationToken.None))!;

        await Servico().MudarAsync(new MudancaDeConfiguracao(atual.Versao, atual.Valor with { VersoesDesligadas = ["accounts:v2"] }, "rafael", "desliga a v2", "c"), CancellationToken.None);

        var limite = DateTime.UtcNow.AddSeconds(10);
        while ((a.Versao < 2 || b.Versao < 2) && DateTime.UtcNow < limite)
        {
            await Task.Delay(20);
        }

        await a.StopAsync(CancellationToken.None);
        await b.StopAsync(CancellationToken.None);
        Assert.True(a.Atual.VersaoDesligada("accounts", "v2"));
        Assert.True(b.Atual.VersaoDesligada("accounts", "v2"));
        a.Dispose();
        b.Dispose();
    }

    [Fact]
    public async Task Uma_versao_invalida_gravada_por_fora_e_recusada_e_a_anterior_continua()
    {
        var instancia = Instancia();
        await instancia.AtualizarAsync(true, CancellationToken.None);
        await _banco.GetCollection<BsonDocument>(ColecoesDaColeta.Configuracao).UpdateOneAsync(
            Builders<BsonDocument>.Filter.Eq("_id", RepositorioDaConfiguracaoMongo.Secao),
            Builders<BsonDocument>.Update.Combine(
                Builders<BsonDocument>.Update.Set("versao", 2L),
                Builders<BsonDocument>.Update.Set("valor.versoesDesligadas", new BsonArray { "nao-e-versao" })));

        await instancia.AtualizarAsync(false, CancellationToken.None);

        Assert.Equal(2, instancia.Versao);
        Assert.Empty(instancia.Atual.VersoesDesligadas);
    }

    [Fact]
    public async Task Sem_o_mongodb_a_ultima_lida_continua()
    {
        var instancia = new ConfiguracaoDeFluxosDoRepositorio(
            new RepositorioDaConfiguracaoMongo(new MongoClient("mongodb://127.0.0.1:1/?serverSelectionTimeoutMS=200").GetDatabase("x")),
            ConfiguracaoDeFluxos.Padrao(), TimeSpan.FromSeconds(30), AmbienteDaColetaAtiva.Catalogo, 0.2, TimeProvider.System, NullLogger<ConfiguracaoDeFluxosDoRepositorio>.Instance);

        await instancia.AtualizarAsync(true, CancellationToken.None);

        Assert.Equal(0, instancia.Versao);
        Assert.Equal(ConfiguracaoDeFluxos.Padrao().Ligados.Count, instancia.Atual.Ligados.Count);
    }
}
