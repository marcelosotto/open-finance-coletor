using System.Net;
using OpenFinance.Coletor.Dominio.Consentimentos;
using OpenFinance.Coletor.Infra.Consentimentos;
using OpenFinance.Coletor.Testes.Compartilhado;
using OpenFinance.Coletor.Testes.Compartilhado.Coleta;
using OpenFinance.Coletor.Testes.Integracao.Infraestrutura;
using Fixtures = OpenFinance.Coletor.Testes.Compartilhado.Coleta.Consentimentos;

namespace OpenFinance.Coletor.Testes.Integracao.Gateway;

/// <summary>O gateway lê a base de consentimentos real (T030, US2, FR-009).</summary>
public sealed class RegistroDeConsentimentosMongoTests(ContainersFixture containers)
{
    private const string Mariana = "urn:bancoestavel:MARIANA01";

    private static Consentimento Ler(System.Text.Json.Nodes.JsonObject objeto) =>
        LeituraDoConsentimento.LerObjeto(Fixtures.Json(objeto), Fixtures.Pseudonimizacao()).Consentimento!;

    [Fact]
    public async Task Resolve_o_banco_o_cliente_e_as_contas_e_nada_para_o_desconhecido()
    {
        var ct = TestContext.Current.CancellationToken;
        using var ambiente = new AmbienteDaColeta(containers.ConexaoDoMongo);
        var gravado = Ler(Fixtures.Mariana());
        await ambiente.Base.GravarAsync(gravado, Fixtures.Base, ct);
        var registro = new RegistroDeConsentimentosMongo(ambiente.Banco);

        var resolvido = (await registro.ResolverAsync(Mariana, ct))!;

        Assert.Equal(new Guid(Fixtures.BancoEstavel), resolvido.ServerOrgId);
        Assert.Equal("https://api.bancoestavel.exemplo", resolvido.EndpointUriPrefix);
        Assert.Equal(gravado.DocumentHash, resolvido.DocumentHash);
        Assert.Equal("local-1", resolvido.HmacKeyVersion);
        Assert.Equal(gravado.Contas[0].AccountHash, resolvido.AccountHashPorConta["conta-mariana-1"]);
        Assert.Null(await registro.ResolverAsync("urn:bancoestavel:DESCONHECIDO", ct));
    }

    [Fact]
    public async Task O_revogado_continua_resolvido()
    {
        var ct = TestContext.Current.CancellationToken;
        using var ambiente = new AmbienteDaColeta(containers.ConexaoDoMongo);
        await ambiente.Base.GravarAsync(Ler(Fixtures.Mariana(EstadosDoConsentimento.Rejeitado)), Fixtures.Base, ct);

        Assert.NotNull(await new RegistroDeConsentimentosMongo(ambiente.Banco).ResolverAsync(Mariana, ct));
    }

    [Fact(Timeout = 120_000)]
    public async Task O_gateway_mede_com_a_base_e_o_revogado_continua_medido()
    {
        var ct = TestContext.Current.CancellationToken;
        using var coleta = new AmbienteDaColeta(containers.ConexaoDoMongo);
        var gravado = Ler(Fixtures.Mariana());
        await coleta.Base.GravarAsync(gravado, Fixtures.Base, ct);
        await using var gateway = await AmbienteDoGateway.CriarAsync(configuracao: new Dictionary<string, string?>
        {
            ["Coletor:Gateway:FonteDosConsentimentos"] = "base",
            ["Coletor:Mongo:Conexao"] = containers.ConexaoDoMongo,
            ["Coletor:Mongo:Banco"] = coleta.Banco.DatabaseNamespace.DatabaseName,
        });

        using (var resposta = await gateway.Cliente.GetAsync(AmbienteDoGateway.Url(Mariana, "/open-banking/accounts/v2/accounts"), ct))
        {
            Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        }

        var chamada = Assert.Single(await gateway.EsperarAsync(gateway.Pcm.Estado, 1));
        Assert.Equal(Fixtures.BancoEstavel, chamada.Evento.GetProperty("serverOrgId").GetString());
        Assert.Equal(gravado.DocumentHash, chamada.Evento.GetProperty("documentHash").GetString());

        await coleta.Base.GravarAsync(Ler(Fixtures.Mariana(EstadosDoConsentimento.Rejeitado, Fixtures.Base.AddMinutes(5))), Fixtures.Base, ct);
        using (var resposta = await gateway.Cliente.GetAsync(AmbienteDoGateway.Url(Mariana, "/open-banking/accounts/v2/accounts?page=2"), ct))
        {
            Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        }

        Assert.Equal(2, (await gateway.EsperarAsync(gateway.Pcm.Estado, 2)).Count);
    }
}
