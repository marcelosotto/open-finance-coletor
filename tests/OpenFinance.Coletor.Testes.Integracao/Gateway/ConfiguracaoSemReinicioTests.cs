using System.Text;
using System.Text.Json;
using OpenFinance.Coletor.ProxyFalso;
using OpenFinance.Coletor.Testes.Compartilhado;

namespace OpenFinance.Coletor.Testes.Integracao.Gateway;

/// <summary>
/// T042a e T046: a troca da chave e o filtro do MQD mudam com o Coletor no ar, sem reiniciar (FR-016,
/// RN74a), e o teto do corpo não corta a resposta ao sistema.
/// </summary>
public sealed class ConfiguracaoSemReinicioTests
{
    private const string DocumentoLocal1 = "4d2c9a26e101c1c186613e4aae819c0b4465d81de493bbf6ad99877924a8e769";

    [Fact(Timeout = 60_000)]
    public async Task Trocar_a_versao_ativa_faz_os_pseudonimos_novos_sairem_com_a_versao_nova()
    {
        await using var ambiente = await AmbienteDoGateway.CriarAsync();
        var ct = TestContext.Current.CancellationToken;
        await ambiente.Cliente.GetAsync(AmbienteDoGateway.Url(AmbienteDoGateway.Mariana, "/open-banking/resources/v3/resources"), ct);
        var antes = Assert.Single(await ambiente.EsperarAsync(ambiente.Pcm.Estado, 1)).Evento;
        Assert.Equal(("local-1", DocumentoLocal1), (antes.GetProperty("hmacKeyVersion").GetString(), antes.GetProperty("documentHash").GetString()));

        ambiente.Reconfigurar(new Dictionary<string, string?>
        {
            ["Coletor:Pseudonimo:Versoes:0:Versao"] = "local-2",
            ["Coletor:Pseudonimo:Versoes:0:Estado"] = "ativa",
            ["Coletor:Pseudonimo:Versoes:0:Chave"] = AmbienteDoGateway.OutraChaveFalsa,
            ["Coletor:Pseudonimo:Versoes:1:Versao"] = "local-1",
            ["Coletor:Pseudonimo:Versoes:1:Estado"] = "so-busca",
            ["Coletor:Pseudonimo:Versoes:1:Chave"] = AmbienteDoGateway.ChaveFalsa,
        });
        Assert.True(await AmbienteDoGateway.EsperarAteAsync(() => ambiente.Logs.Registros.Any(r => r.Evento == "Pseudonimo.VersoesTrocadas")));

        await ambiente.Cliente.GetAsync(AmbienteDoGateway.Url(AmbienteDoGateway.Mariana, "/open-banking/resources/v3/resources"), ct);
        await ambiente.Cliente.GetAsync(AmbienteDoGateway.Url(AmbienteDoGateway.Aurora, "/open-banking/resources/v3/resources"), ct);
        var depois = (await ambiente.EsperarAsync(ambiente.Pcm.Estado, 3)).Skip(1).Select(e => e.Evento).ToList();
        Assert.Equal(2, depois.Count);
        Assert.All(depois, e => Assert.Equal("local-2", e.GetProperty("hmacKeyVersion").GetString()));
        Assert.DoesNotContain(depois, e => e.GetProperty("documentHash").GetString() == DocumentoLocal1);

        ambiente.Reconfigurar(new Dictionary<string, string?> { ["Coletor:Pseudonimo:Versoes:1:Estado"] = "ativa" });
        Assert.True(await AmbienteDoGateway.EsperarAteAsync(() => ambiente.Logs.Registros.Any(r => r.Evento == "Pseudonimo.VersoesRecusadas")));
        Assert.DoesNotContain(ambiente.Logs.Registros, r => r.Mensagem.Contains(AmbienteDoGateway.ChaveFalsa, StringComparison.Ordinal));
    }

    [Fact(Timeout = 60_000)]
    public async Task Mudar_o_filtro_faz_a_proxima_get_404_ir_ao_mqd_e_a_saude_mostra_a_versao()
    {
        await using var ambiente = await AmbienteDoGateway.CriarAsync(configuracao: new Dictionary<string, string?> { ["Coletor:FiltroMqd:Versao"] = "v1" });
        var ct = TestContext.Current.CancellationToken;
        var erro = """{"errors":[{"code":"NAO_ENCONTRADO","title":"t","detail":"d"}],"meta":{"requestDateTime":"2026-11-24T10:00:00Z"}}""";
        var passo = new PassoDoProxy { Status = 404, Cabecalhos = new() { ["Content-Type"] = "application/json" }, Corpo = erro };
        ambiente.Proxy.Estado.Programar([passo]);
        await ambiente.Cliente.GetAsync(AmbienteDoGateway.Url(AmbienteDoGateway.Mariana, "/open-banking/accounts/v2/accounts"), ct);
        await ambiente.EsperarAsync(ambiente.Pcm.Estado, 1);
        Assert.Contains("Filtro do MQD: v1", await Saude(ambiente), StringComparison.Ordinal);
        Assert.Empty(ambiente.Mqd.Estado.Recebidos());

        ambiente.Reconfigurar(new Dictionary<string, string?> { ["Coletor:FiltroMqd:StatusAte"] = "404", ["Coletor:FiltroMqd:Versao"] = "v2" });
        Assert.True(await AmbienteDoGateway.EsperarAteAsync(() => Saude(ambiente).Result.Contains("Filtro do MQD: v2", StringComparison.Ordinal)));
        ambiente.Proxy.Estado.Programar([passo]);
        await ambiente.Cliente.GetAsync(AmbienteDoGateway.Url(AmbienteDoGateway.Mariana, "/open-banking/accounts/v2/accounts"), ct);
        var resposta = Assert.Single(await ambiente.EsperarAsync(ambiente.Mqd.Estado, 1)).Evento;
        Assert.Equal(404, resposta.GetProperty("statusCode").GetInt32());
        Assert.Equal("NAO_ENCONTRADO", resposta.GetProperty("body").GetProperty("errors")[0].GetProperty("code").GetString());
    }

    [Fact(Timeout = 60_000)]
    public async Task Resposta_acima_do_teto_chega_inteira_ao_sistema_e_vai_ao_mqd_sem_o_corpo()
    {
        await using var ambiente = await AmbienteDoGateway.CriarAsync(configuracao: new Dictionary<string, string?> { ["Coletor:Gateway:TetoDoCorpo"] = (2 * 1024 * 1024).ToString(System.Globalization.CultureInfo.InvariantCulture) });
        var ct = TestContext.Current.CancellationToken;
        var corpo = "{\"data\":[" + string.Join(',', Enumerable.Repeat("{\"transactionId\":\"" + new string('t', 90) + "\"}", 30_000)) + "],\"links\":{\"self\":\"https://x.exemplo\"},\"meta\":{\"totalRecords\":30000}}";
        Assert.True(Encoding.UTF8.GetByteCount(corpo) > 3 * 1024 * 1024);
        ambiente.Proxy.Estado.Programar([new PassoDoProxy { Cabecalhos = new() { ["Content-Type"] = "application/json" }, Corpo = corpo, Blocos = 10 }]);

        using var resposta = await ambiente.Cliente.GetAsync(AmbienteDoGateway.Url(AmbienteDoGateway.Mariana, "/open-banking/accounts/v2/accounts/acc-1/transactions"), ct);
        Assert.Equal(corpo, await resposta.Content.ReadAsStringAsync(ct));

        var evento = Assert.Single(await ambiente.EsperarAsync(ambiente.Mqd.Estado, 1)).Evento;
        Assert.Equal("corpo_grande_demais", evento.GetProperty("bodySkipReason").GetString());
        Assert.Equal(Encoding.UTF8.GetByteCount(corpo), evento.GetProperty("bodyBytes").GetInt64());
        Assert.False(evento.TryGetProperty("body", out var body) && body.ValueKind != JsonValueKind.Null);
    }

    private static async Task<string> Saude(AmbienteDoGateway ambiente) =>
        await (await ambiente.Cliente.GetAsync(new Uri("/saude/pronto", UriKind.Relative))).Content.ReadAsStringAsync();
}
