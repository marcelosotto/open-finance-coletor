using MongoDB.Bson;
using MongoDB.Driver;
using OpenFinance.Coletor.Infra.Coleta;
using OpenFinance.Coletor.Testes.Compartilhado.Coleta;
using OpenFinance.Coletor.Testes.Integracao.Infraestrutura;

namespace OpenFinance.Coletor.Testes.Integracao.Coleta;

/// <summary>Os índices das coleções da coleta (T012).</summary>
public sealed class IndicesTests(ContainersFixture containers)
{
    [Fact]
    public async Task Os_indices_sao_criados_e_a_criacao_e_idempotente()
    {
        var ct = TestContext.Current.CancellationToken;
        using var ambiente = new AmbienteDaColeta(containers.ConexaoDoMongo);

        await Indices.CriarAsync(ambiente.Banco, ct);
        await Indices.CriarAsync(ambiente.Banco, ct);

        Assert.Superset(
            new HashSet<string> { "claim", "consentimento", "configuracao", "lista", "agenda", "fora_de_acao", "vencimento_do_consentimento" },
            await NomesAsync(ambiente, ColecoesDaColeta.Fluxos, ct));
        Assert.Superset(
            new HashSet<string> { "pseudonimo", "contas", "ausentes" },
            await NomesAsync(ambiente, ColecoesDaColeta.Consentimentos, ct));
        var retencao = (await (await ambiente.Colecao(ColecoesDaColeta.Conferencias).Indexes.ListAsync(ct)).ToListAsync(ct))
            .Single(i => i["name"] == "retencao");
        Assert.Equal(TimeSpan.FromDays(30).TotalSeconds, retencao["expireAfterSeconds"].ToDouble());
    }

    private static async Task<HashSet<string>> NomesAsync(AmbienteDaColeta ambiente, string colecao, CancellationToken ct) =>
        [.. (await (await ambiente.Colecao(colecao).Indexes.ListAsync(ct)).ToListAsync(ct)).Select(i => i["name"].AsString)];
}
