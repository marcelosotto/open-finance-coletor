using Microsoft.Extensions.Logging.Abstractions;
using OpenFinance.Coletor.Coleta.Consentimentos;
using OpenFinance.Coletor.Dominio.Consentimentos;
using OpenFinance.Coletor.Infra.Coleta;
using OpenFinance.Coletor.Pseudonimo.Dominio;
using OpenFinance.Coletor.Testes.Compartilhado.Coleta;
using OpenFinance.Coletor.Testes.Integracao.Infraestrutura;
using Fixtures = OpenFinance.Coletor.Testes.Compartilhado.Coleta.Consentimentos;

namespace OpenFinance.Coletor.Testes.Integracao.Coleta;

/// <summary>A troca da versão ativa da chave regrava os pseudônimos pela lista inteira (T031, FR-007, US2 cenário 4).</summary>
public sealed class TrocaDaChaveTests(ContainersFixture containers)
{
    [Fact]
    public async Task A_troca_pede_a_lista_inteira_e_a_conferencia_regrava_os_pseudonimos()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var lista = await ListaFalsa.IniciarAsync();
        lista.Por(Fixtures.Mariana());
        lista.Por(Fixtures.Joao());

        // Antes da troca: a base com a local-1.
        var banco = $"coleta-{Guid.NewGuid():N}";
        // Sem Dispose: o banco é o mesmo do ambiente seguinte, que o apaga no fim.
        var antes = new AmbienteDaColeta(containers.ConexaoDoMongo, lista.Endereco, banco: banco);
        using (var cliente = new HttpClient())
        {
            await Indices.CriarAsync(antes.Banco, ct);
            await antes.Conferencia(cliente).RodarSeDevidaAsync(ct);
        }

        // Depois: a local-2 ativa.
        var versoes = Fixtures.VersoesDepoisDaTroca();
        using var depois = new AmbienteDaColeta(containers.ConexaoDoMongo, lista.Endereco, pseudonimizacao: Fixtures.Pseudonimizacao(versoes), banco: banco);
        var hashAntigo = (await depois.ConsentimentoAsync("urn:bancoestavel:MARIANA01"))!["documentHash"].AsString;
        var aviso = new AvisoDaTrocaDaChave(versoes, depois.Base, depois.Travas, depois.Relogio, NullLogger<AvisoDaTrocaDaChave>.Instance);

        Assert.True(await aviso.ConferirAsync(ct));
        Assert.False(await aviso.ConferirAsync(ct));
        depois.Relogio.Advance(TimeSpan.FromMinutes(1));
        using var outroCliente = new HttpClient();
        var decisao = await depois.Conferencia(outroCliente).RodarSeDevidaAsync(ct);

        Assert.Equal(AgendaDaConferencia.MotivoTrocaDaChave, decisao!.Motivo);
        var mariana = (await depois.ConsentimentoAsync("urn:bancoestavel:MARIANA01"))!;
        Assert.Equal("local-2", mariana["versaoDaChave"].AsString);
        Assert.NotEqual(hashAntigo, mariana["documentHash"].AsString);
        Assert.Equal(new Pseudonimizador(versoes).Documento(Fixtures.DocumentoDeMariana)!.Hash, mariana["documentHash"].AsString);
        Assert.False(await depois.Base.HaPseudonimoDeOutraVersaoAsync("local-2", ct));
        Assert.False(await depois.Travas.HaPedidoDeListaInteiraAsync(ct));
    }

    [Fact]
    public async Task Sem_pseudonimo_de_outra_versao_nada_e_pedido()
    {
        var ct = TestContext.Current.CancellationToken;
        using var ambiente = new AmbienteDaColeta(containers.ConexaoDoMongo);
        await ambiente.Base.GravarAsync(
            LeituraDoConsentimento.LerObjeto(Fixtures.Json(Fixtures.Mariana()), Fixtures.Pseudonimizacao()).Consentimento!, Fixtures.Base, ct);
        var versoes = VersoesDaChave.De([("local-1", "ativa", "Y29sZXRvci1jaGF2ZS1mYWxzYS1kby1hbWJpZW50ZS1sb2NhbA==")]);

        Assert.False(await new AvisoDaTrocaDaChave(versoes, ambiente.Base, ambiente.Travas, ambiente.Relogio, NullLogger<AvisoDaTrocaDaChave>.Instance).ConferirAsync(ct));
        Assert.False(await ambiente.Travas.HaPedidoDeListaInteiraAsync(ct));
    }
}
