using MongoDB.Bson;
using MongoDB.Driver;
using OpenFinance.Coletor.Dominio.Fluxos;
using OpenFinance.Coletor.Infra.Coleta;
using OpenFinance.Coletor.Testes.Compartilhado.Coleta;
using OpenFinance.Coletor.Testes.Integracao.Infraestrutura;
using Fixtures = OpenFinance.Coletor.Testes.Compartilhado.Coleta.Consentimentos;

namespace OpenFinance.Coletor.Testes.Integracao.Coleta;

/// <summary>A configuração de fluxos levada aos fluxos sem reiniciar (T038, FR-012, SC-007).</summary>
public sealed class ReconciliadorTests(ContainersFixture containers)
{
    private const string Mariana = "urn:bancoestavel:MARIANA01";

    private static readonly IReadOnlyList<RecursoDaApi> Recursos =
    [
        new("ACCOUNT", "conta-mariana-1", "AVAILABLE"),
        new("CREDIT_CARD_ACCOUNT", "cartao-mariana-1", "AVAILABLE"),
    ];

    private static async Task<AmbienteDaColeta> MontarAsync(string conexao, int consentimentos = 1)
    {
        var ambiente = new AmbienteDaColeta(conexao);
        await Indices.CriarAsync(ambiente.Banco, CancellationToken.None);
        for (var i = 0; i < consentimentos; i++)
        {
            var objeto = Fixtures.Mariana();
            objeto["consentId"] = i == 0 ? Mariana : $"urn:bancoestavel:C{i:D5}";
            objeto["permissoes"] = new System.Text.Json.Nodes.JsonArray(
                "RESOURCES_READ", "ACCOUNTS_READ", "ACCOUNTS_TRANSACTIONS_READ", "CREDIT_CARDS_ACCOUNTS_READ",
                "CREDIT_CARDS_ACCOUNTS_TRANSACTIONS_READ", "CREDIT_CARDS_ACCOUNTS_BILLS_READ");
            await ambiente.Processador.ProcessarItemAsync(Fixtures.Json(objeto), CancellationToken.None);
            await ambiente.Aplicacao.AplicarAsync(objeto["consentId"]!.GetValue<string>(), Recursos, CancellationToken.None);
        }

        Assert.True(await ambiente.Reconciliador().ReconciliarAsync(CancellationToken.None));
        return ambiente;
    }

    [Fact]
    public async Task Desligar_tira_da_fila_sem_apagar_e_ligar_volta()
    {
        using var ambiente = await MontarAsync(containers.ConexaoDoMongo);
        var semFaturas = ConfiguracaoDeFluxos.Padrao().Ligados.Where(l => l.Fluxo != "faturas").ToList();
        ambiente.Configuracao.Atual = new ConfiguracaoDeFluxos { Ligados = semFaturas };

        await ambiente.Reconciliador().ReconciliarAsync(CancellationToken.None);

        var faturas = await ambiente.FluxoAsync($"{Fixtures.BancoEstavel}:cartao:cartao-mariana-1:faturas");
        Assert.Equal(EstadosDoFluxo.Desligado, faturas["estado"].AsString);
        Assert.Equal(MotivosDoFluxo.FluxoDesligado, faturas["motivo"].AsString);

        ambiente.Configuracao.Atual = ConfiguracaoDeFluxos.Padrao();
        await ambiente.Reconciliador().ReconciliarAsync(CancellationToken.None);

        Assert.Equal(EstadosDoFluxo.Ativo, (await ambiente.FluxoAsync($"{Fixtures.BancoEstavel}:cartao:cartao-mariana-1:faturas"))["estado"].AsString);
    }

    [Fact]
    public async Task Ligar_um_fluxo_novo_cria_os_fluxos_dos_recursos_ja_conhecidos_em_lotes()
    {
        using var comCartao = await MontarComConfiguracaoAsync(containers.ConexaoDoMongo, 1_205);

        comCartao.Configuracao.Atual = ConfiguracaoDeFluxos.Padrao();
        await comCartao.Reconciliador().ReconciliarAsync(CancellationToken.None);

        var faturas = await comCartao.Colecao(ColecoesDaColeta.Fluxos).CountDocumentsAsync(Builders<BsonDocument>.Filter.Eq("fluxo", "faturas"));
        Assert.Equal(1_205, faturas);
        Assert.Contains("cartao:faturas", await comCartao.Fluxos.LigadosAplicadosAsync(CancellationToken.None));
    }

    [Fact]
    public async Task A_periodicidade_nova_vale_para_os_fluxos_existentes()
    {
        using var ambiente = await MontarAsync(containers.ConexaoDoMongo);
        ambiente.Configuracao.Atual = ConfiguracaoDeFluxos.Padrao() with
        {
            Ligados = [.. ConfiguracaoDeFluxos.Padrao().Ligados.Select(l => l.Fluxo == "transacoes" && l.Familia == "contas" ? l with { Periodicidade = "P2D" } : l)],
            PeriodicidadeDeRecursos = "P3D",
        };

        await ambiente.Reconciliador().ReconciliarAsync(CancellationToken.None);

        Assert.Equal("P2D", (await ambiente.FluxoAsync($"{Fixtures.BancoEstavel}:contas:conta-mariana-1:transacoes"))["periodicidade"].AsString);
        Assert.Equal("P3D", (await ambiente.FluxoAsync($"{Fixtures.BancoEstavel}:recursos:{Mariana}:recursos"))["periodicidade"].AsString);
    }

    [Fact]
    public async Task Duas_instancias_nao_reconciliam_ao_mesmo_tempo()
    {
        using var ambiente = await MontarAsync(containers.ConexaoDoMongo);
        var agora = ambiente.Relogio.GetUtcNow();
        await ambiente.Travas.TentarPegarAsync("reconciliacao-de-fluxos", "outra", agora, agora.AddMinutes(2), CancellationToken.None);

        Assert.False(await ambiente.Reconciliador("instancia-b").ReconciliarAsync(CancellationToken.None));
    }

    /// <summary>Monta com só transações de contas ligado, para depois ligar o cartão.</summary>
    private static async Task<AmbienteDaColeta> MontarComConfiguracaoAsync(string conexao, int consentimentos)
    {
        var ambiente = new AmbienteDaColeta(conexao);
        ambiente.Configuracao.Atual = new ConfiguracaoDeFluxos { Ligados = [new FluxoLigado("contas", "transacoes", "P1D")] };
        await Indices.CriarAsync(ambiente.Banco, CancellationToken.None);
        for (var i = 0; i < consentimentos; i++)
        {
            var objeto = Fixtures.Mariana();
            objeto["consentId"] = $"urn:bancoestavel:C{i:D5}";
            objeto["permissoes"] = new System.Text.Json.Nodes.JsonArray("RESOURCES_READ", "CREDIT_CARDS_ACCOUNTS_READ", "CREDIT_CARDS_ACCOUNTS_BILLS_READ");
            await ambiente.Processador.ProcessarItemAsync(Fixtures.Json(objeto), CancellationToken.None);
            await ambiente.Aplicacao.AplicarAsync(objeto["consentId"]!.GetValue<string>(), [new("CREDIT_CARD_ACCOUNT", $"cartao-{i}", "AVAILABLE")], CancellationToken.None);
        }

        await ambiente.Reconciliador().ReconciliarAsync(CancellationToken.None);
        Assert.Equal(0, await ambiente.Colecao(ColecoesDaColeta.Fluxos).CountDocumentsAsync(Builders<BsonDocument>.Filter.Eq("fluxo", "faturas")));
        return ambiente;
    }
}
