extern alias ferramentas;
using System.Text.Json.Nodes;
using ferramentas::OpenFinance.Coletor.Ferramentas;
using MongoDB.Bson;
using MongoDB.Driver;
using OpenFinance.Coletor.Dominio.Fluxos;
using OpenFinance.Coletor.Infra.Coleta;
using OpenFinance.Coletor.Infra.Fluxos;
using OpenFinance.Coletor.Testes.Integracao.Infraestrutura;

namespace OpenFinance.Coletor.Testes.Integracao.Ferramentas;

/// <summary>Os comandos <c>fluxos</c> da ferramenta de operação contra o MongoDB (T014, T019).</summary>
public sealed class FluxosTests(ContainersFixture containers) : IDisposable
{
    private readonly string _nome = $"ferramenta-{Guid.NewGuid():N}";

    private IMongoDatabase Banco => new MongoClient(containers.ConexaoDoMongo).GetDatabase(_nome);

    public void Dispose() => Banco.Client.DropDatabase(_nome);

    private string[] Conexao => ["--mongo", containers.ConexaoDoMongo, "--banco", _nome];

    private async Task<(int Codigo, string Saida)> ExecutarAsync(params string[] argumentos)
    {
        using var saida = new StringWriter();
        var codigo = await Roteador.Executar([.. argumentos, .. Conexao], saida);
        return (codigo, saida.ToString());
    }

    private async Task FluxosAsync(string estado, int quantidade)
    {
        var desejados = Enumerable.Range(0, quantidade).Select(i => new FluxoDesejado
        {
            Transmissora = "banco-instavel",
            ConsentId = "urn:bancoinstavel:CARLA01",
            Familia = Familias.Contas,
            ResourceId = $"conta-{estado}-{i}",
            Fluxo = "transacoes",
            Estado = EstadosDoFluxo.Ativo,
            ConsentimentoAutorizado = true,
            RecursoDisponivel = true,
            Periodicidade = "P1D",
        }).ToList();
        await new RepositorioDeFluxosMongo(Banco).GarantirAsync(desejados, DateTimeOffset.UtcNow, CancellationToken.None);
        await Banco.GetCollection<BsonDocument>(ColecoesDaColeta.Fluxos).UpdateManyAsync(
            Builders<BsonDocument>.Filter.In("_id", desejados.Select(d => d.Id)),
            Builders<BsonDocument>.Update.Combine(
                Builders<BsonDocument>.Update.Set("estado", estado),
                Builders<BsonDocument>.Update.Set("falhasSeguidas", 5),
                Builders<BsonDocument>.Update.Set("ultimoCodigoDeErro", "500")));
    }

    [Fact]
    public async Task Lista_os_parados_e_reativa_com_motivo()
    {
        await FluxosAsync(EstadosDoFluxo.EmQuarentena, 3);
        await FluxosAsync(EstadosDoFluxo.Bloqueado, 1);

        var lista = await ExecutarAsync("fluxos", "listar", "--estado", EstadosDoFluxo.EmQuarentena);
        Assert.Equal(0, lista.Codigo);
        Assert.Contains("3 fluxos", lista.Saida, StringComparison.Ordinal);
        Assert.Contains("em_quarentena - 5 500", lista.Saida, StringComparison.Ordinal);

        var semMotivo = await ExecutarAsync("fluxos", "reativar", "--estado", EstadosDoFluxo.EmQuarentena, "--usuario", "otavio");
        Assert.Equal(1, semMotivo.Codigo);
        Assert.Contains("RECUSADO", semMotivo.Saida, StringComparison.Ordinal);

        var reativacao = await ExecutarAsync("fluxos", "reativar", "--transmissora", "banco-instavel", "--usuario", "otavio", "--motivo", "janela fora do ar encerrada");
        Assert.Equal(2, reativacao.Codigo);
        Assert.Contains("3 de 4 reativados", reativacao.Saida, StringComparison.Ordinal);
        Assert.Contains("sem_resposta", reativacao.Saida, StringComparison.Ordinal);
        Assert.Equal(3, await Banco.GetCollection<BsonDocument>(ColecoesDaColeta.Auditoria).CountDocumentsAsync(FilterDefinition<BsonDocument>.Empty));
    }

    [Fact]
    public async Task Mostra_e_muda_a_configuracao_com_a_versao()
    {
        Assert.Equal(1, (await ExecutarAsync("fluxos", "configuracao")).Codigo);
        await new RepositorioDaConfiguracaoMongo(Banco).SemearAsync(ConfiguracaoDeFluxos.Padrao(), DateTimeOffset.UtcNow, CancellationToken.None);

        var atual = await ExecutarAsync("fluxos", "configuracao");
        Assert.Equal(0, atual.Codigo);
        Assert.StartsWith("versão 1", atual.Saida, StringComparison.Ordinal);
        var json = JsonNode.Parse(atual.Saida[atual.Saida.IndexOf('{', StringComparison.Ordinal)..])!;
        json["versoesDesligadas"] = new JsonArray("accounts:v2");
        var arquivo = Path.Combine(Directory.CreateTempSubdirectory("fluxos-").FullName, "config.json");
        await File.WriteAllTextAsync(arquivo, json.ToJsonString());

        var mudanca = await ExecutarAsync("fluxos", "configurar", "--arquivo", arquivo, "--versao", "1", "--usuario", "rafael", "--motivo", "desliga a v2");
        Assert.Equal(0, mudanca.Codigo);
        Assert.Contains("versão 2 gravada", mudanca.Saida, StringComparison.Ordinal);

        var repetida = await ExecutarAsync("fluxos", "configurar", "--arquivo", arquivo, "--versao", "1", "--usuario", "rafael", "--motivo", "de novo");
        Assert.Equal(1, repetida.Codigo);
        Assert.Contains("mudou depois da leitura", repetida.Saida, StringComparison.Ordinal);

        Assert.Equal(1, (await ExecutarAsync("fluxos", "configurar", "--arquivo", arquivo)).Codigo);
        await File.WriteAllTextAsync(arquivo, "não é json");
        Assert.Equal(1, (await ExecutarAsync("fluxos", "configurar", "--arquivo", arquivo, "--versao", "2", "--usuario", "rafael", "--motivo", "x")).Codigo);
        await File.WriteAllTextAsync(arquivo, """{"ligados":[{"familia":"contas","fluxo":"inexistente","periodicidade":"P1D"}]}""");
        Assert.Equal(1, (await ExecutarAsync("fluxos", "configurar", "--arquivo", arquivo, "--versao", "2", "--usuario", "rafael", "--motivo", "x")).Codigo);
    }
}
