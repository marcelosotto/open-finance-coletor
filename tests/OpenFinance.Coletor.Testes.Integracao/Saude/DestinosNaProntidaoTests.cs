using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using OpenFinance.Coletor.Captura.Envio;
using OpenFinance.Coletor.IngestorFalso;
using OpenFinance.Coletor.Testes.Compartilhado;
using OpenFinance.Coletor.Testes.Integracao.Infraestrutura;

namespace OpenFinance.Coletor.Testes.Integracao.Saude;

/// <summary>T058: os dois destinos na prontidão (FR-025).</summary>
public sealed class DestinosNaProntidaoTests(ContainersFixture containers)
{
    [Fact]
    public async Task Com_os_dois_falsos_os_destinos_estao_prontos()
    {
        await using var mqd = await IngestorFalsoApp.IniciarAsync(new OpcoesDoFalso { Destino = "mqd" }, TestContext.Current.CancellationToken);
        await using var pcm = await IngestorFalsoApp.IniciarAsync(new OpcoesDoFalso { Destino = "pcm" }, TestContext.Current.CancellationToken);
        await using var fabrica = Fabrica(mqd.Endereco.ToString(), pcm.Endereco.ToString());
        using var cliente = fabrica.CreateClient();

        var (status, dependencias) = await Pronto(cliente);

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("pronto", dependencias.GetProperty("ValidadorMqd").GetString());
        Assert.Equal("pronto", dependencias.GetProperty("ValidadorPcm").GetString());
    }

    [Fact]
    public async Task Sem_url_do_pcm_o_destino_fica_fora()
    {
        await using var mqd = await IngestorFalsoApp.IniciarAsync(new OpcoesDoFalso { Destino = "mqd" }, TestContext.Current.CancellationToken);
        await using var fabrica = Fabrica(mqd.Endereco.ToString(), "");
        using var cliente = fabrica.CreateClient();

        var (status, dependencias) = await Pronto(cliente);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, status);
        Assert.Equal("fora", dependencias.GetProperty("ValidadorPcm").GetString());
        Assert.Equal("pronto", dependencias.GetProperty("ValidadorMqd").GetString());
    }

    [Fact]
    public async Task Pausado_por_401_fica_fora_e_so_parado_continua_pronto()
    {
        await using var mqd = await IngestorFalsoApp.IniciarAsync(new OpcoesDoFalso { Destino = "mqd" }, TestContext.Current.CancellationToken);
        var pcm = await IngestorFalsoApp.IniciarAsync(new OpcoesDoFalso { Destino = "pcm", ExigirCredencial = true }, TestContext.Current.CancellationToken);
        await using var fabrica = Fabrica(mqd.Endereco.ToString(), pcm.Endereco.ToString());
        using var cliente = fabrica.CreateClient();
        var envio = fabrica.Services.GetRequiredService<IEnvioDeEventos>();
        var estado = fabrica.Services.GetRequiredService<IEstadoDoEnvio>();

        await envio.GravarAsync(Exemplos.Chamada(), TestContext.Current.CancellationToken);
        var limite = DateTime.UtcNow.AddSeconds(15);
        while (estado.Situacao(Destino.ValidadorPcm) != SituacaoDoDestino.Pausado401 && DateTime.UtcNow < limite)
        {
            await Task.Delay(100, TestContext.Current.CancellationToken);
        }

        var (status, dependencias) = await Pronto(cliente);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, status);
        Assert.Equal("fora", dependencias.GetProperty("ValidadorPcm").GetString());

        await pcm.DisposeAsync();
        var (statusDoMqd, dependenciasDoMqd) = await Pronto(cliente);
        Assert.Equal("pronto", dependenciasDoMqd.GetProperty("ValidadorMqd").GetString());
        Assert.NotEqual(default, statusDoMqd);
    }

    private static async Task<(HttpStatusCode Status, JsonElement Dependencias)> Pronto(HttpClient cliente)
    {
        var resposta = await cliente.GetAsync(new Uri("/saude/pronto", UriKind.Relative), TestContext.Current.CancellationToken);
        using var corpo = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return (resposta.StatusCode, corpo.RootElement.GetProperty("dependencias").Clone());
    }

    private WebApplicationFactory<Program> Fabrica(string urlDoMqd, string urlDoPcm) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(web =>
        {
            web.UseSetting("Coletor:Mongo:Conexao", containers.ConexaoDoMongo);
            web.UseSetting("Coletor:Mongo:Banco", "prontidao_" + Guid.NewGuid().ToString("N")[..12]);
            web.UseSetting("Coletor:Redis:Conexao", containers.ConexaoDoRedis);
            web.UseSetting("Coletor:Envio:Destinos:ValidadorMqd:Url", urlDoMqd);
            web.UseSetting("Coletor:Envio:Destinos:ValidadorPcm:Url", urlDoPcm);
        });
}
