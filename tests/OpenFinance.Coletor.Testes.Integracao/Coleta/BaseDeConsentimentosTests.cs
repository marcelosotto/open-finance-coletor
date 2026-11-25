using MongoDB.Bson;
using OpenFinance.Coletor.Coleta.Consentimentos;
using OpenFinance.Coletor.Dominio.Consentimentos;
using OpenFinance.Coletor.Testes.Compartilhado.Coleta;
using OpenFinance.Coletor.Testes.Integracao.Infraestrutura;
using Fixtures = OpenFinance.Coletor.Testes.Compartilhado.Coleta.Consentimentos;

namespace OpenFinance.Coletor.Testes.Integracao.Coleta;

/// <summary>A base de consentimentos no MongoDB (T017, FR-002, FR-003).</summary>
public sealed class BaseDeConsentimentosTests(ContainersFixture containers)
{
    private static Consentimento Mariana(string estado = EstadosDoConsentimento.Autorizado, int minutos = 0) =>
        LeituraDoConsentimento.LerObjeto(Fixtures.Json(Fixtures.Mariana(estado, Fixtures.Base.AddMinutes(minutos))), Fixtures.Pseudonimizacao()).Consentimento!;

    [Fact]
    public async Task O_consentimento_e_gravado_so_com_pseudonimo()
    {
        var ct = TestContext.Current.CancellationToken;
        using var ambiente = new AmbienteDaColeta(containers.ConexaoDoMongo);

        Assert.True(await ambiente.Base.VaziaAsync(ct));
        Assert.Equal(ResultadoDaGravacao.Gravado, await ambiente.Base.GravarAsync(Mariana(), Fixtures.Base, ct));

        Assert.False(await ambiente.Base.VaziaAsync(ct));
        var documento = (await ambiente.ConsentimentoAsync("urn:bancoestavel:MARIANA01"))!;
        Assert.Equal(Fixtures.BancoEstavel, documento["serverOrgId"].AsString);
        Assert.Equal("AUTHORISED", documento["estado"].AsString);
        Assert.Equal("local-1", documento["versaoDaChave"].AsString);
        Assert.Equal(64, documento["documentHash"].AsString.Length);
        Assert.Single(documento["contas"].AsBsonArray);
        var json = documento.ToJson();
        Assert.DoesNotContain(Fixtures.DocumentoDeMariana, json, StringComparison.Ordinal);
        Assert.DoesNotContain(Fixtures.ContaDeMariana, json, StringComparison.Ordinal);
        Assert.DoesNotContain("campo desconhecido", json, StringComparison.Ordinal);
    }

    [Fact]
    public async Task So_a_versao_mais_nova_vale()
    {
        var ct = TestContext.Current.CancellationToken;
        using var ambiente = new AmbienteDaColeta(containers.ConexaoDoMongo);

        await ambiente.Base.GravarAsync(Mariana(minutos: 5), Fixtures.Base, ct);

        Assert.Equal(ResultadoDaGravacao.SemMudanca, await ambiente.Base.GravarAsync(Mariana(EstadosDoConsentimento.Rejeitado, 5), Fixtures.Base, ct));
        Assert.Equal(ResultadoDaGravacao.SemMudanca, await ambiente.Base.GravarAsync(Mariana(EstadosDoConsentimento.Rejeitado, 1), Fixtures.Base, ct));
        Assert.Equal("AUTHORISED", (await ambiente.ConsentimentoAsync("urn:bancoestavel:MARIANA01"))!["estado"].AsString);
        Assert.Equal(ResultadoDaGravacao.Gravado, await ambiente.Base.GravarAsync(Mariana(EstadosDoConsentimento.Rejeitado, 9), Fixtures.Base, ct));
        var gravado = (await ambiente.ConsentimentoAsync("urn:bancoestavel:MARIANA01"))!;
        Assert.Equal("REJECTED", gravado["estado"].AsString);
        Assert.Equal("CUSTOMER_MANUALLY_REVOKED", gravado["rejection"]["reasonCode"].AsString);
    }

    [Fact]
    public async Task Depois_de_rejected_um_authorised_mais_novo_fica_fora_do_contrato()
    {
        var ct = TestContext.Current.CancellationToken;
        using var ambiente = new AmbienteDaColeta(containers.ConexaoDoMongo);
        await ambiente.Base.GravarAsync(Mariana(EstadosDoConsentimento.Rejeitado, 1), Fixtures.Base, ct);

        Assert.Equal(ResultadoDaGravacao.ForaDoContrato, await ambiente.Base.GravarAsync(Mariana(minutos: 2), Fixtures.Base, ct));
        Assert.Equal("REJECTED", (await ambiente.ConsentimentoAsync("urn:bancoestavel:MARIANA01"))!["estado"].AsString);
    }

    [Fact]
    public async Task Gravadores_simultaneos_terminam_com_a_versao_mais_nova()
    {
        var ct = TestContext.Current.CancellationToken;
        using var ambiente = new AmbienteDaColeta(containers.ConexaoDoMongo);
        var versoes = Enumerable.Range(1, 30).Select(m => Mariana(minutos: m)).OrderBy(_ => Random.Shared.Next()).ToList();

        await Task.WhenAll(versoes.Select(v => Task.Run(() => ambiente.Base.GravarAsync(v, Fixtures.Base, ct), ct)));

        var gravado = (await ambiente.ConsentimentoAsync("urn:bancoestavel:MARIANA01"))!;
        Assert.Equal(Fixtures.Base.AddMinutes(30).UtcDateTime, gravado["atualizadoEm"].ToUniversalTime());
    }

    [Fact]
    public async Task Os_ativos_nao_conferidos_sao_so_os_authorised_gravados_antes_e_fora_da_lista()
    {
        var ct = TestContext.Current.CancellationToken;
        using var ambiente = new AmbienteDaColeta(containers.ConexaoDoMongo);
        var p = Fixtures.Pseudonimizacao();
        Consentimento Ler(System.Text.Json.Nodes.JsonObject o) => LeituraDoConsentimento.LerObjeto(Fixtures.Json(o), p).Consentimento!;
        var inicio = Fixtures.Base.AddHours(2);
        await ambiente.Base.GravarAsync(Ler(Fixtures.Mariana()), Fixtures.Base, ct);
        await ambiente.Base.GravarAsync(Ler(Fixtures.Joao()), Fixtures.Base, ct);
        await ambiente.Base.GravarAsync(Ler(Fixtures.Carla(EstadosDoConsentimento.Rejeitado)), Fixtures.Base, ct);
        await ambiente.Base.GravarAsync(
            Ler(Fixtures.Objeto("urn:bancoestavel:NOVO", Fixtures.BancoEstavel, "https://api.bancoestavel.exemplo", Fixtures.DocumentoDeJoao, "AUTHORISED", Fixtures.Base, null, false)),
            inicio.AddMinutes(1),
            ct);
        await ambiente.Base.MarcarConferidosAsync(["urn:bancoestavel:JOAO0001"], inicio, ct);
        await ambiente.Base.MarcarConferidosAsync([], inicio, ct);

        Assert.Equal(["urn:bancoestavel:MARIANA01"], await ambiente.Base.AtivosNaoConferidosDesdeAsync(inicio, ct));
    }
}
