using Microsoft.Extensions.Logging;
using MongoDB.Bson;
using MongoDB.Driver;
using OpenFinance.Coletor.Coleta;
using OpenFinance.Coletor.Dominio.Fluxos;
using OpenFinance.Coletor.Infra.Coleta;
using OpenFinance.Coletor.Testes.Compartilhado.Coleta;
using OpenFinance.Coletor.Testes.Integracao.Infraestrutura;
using Fixtures = OpenFinance.Coletor.Testes.Compartilhado.Coleta.Consentimentos;

namespace OpenFinance.Coletor.Testes.Integracao.Coleta;

/// <summary>
/// Depois de eventos, conferências e recursos com documentos e contas conhecidos, nenhum valor em claro no MongoDB nem
/// nos logs (T058, SC-006, princípio VI). A coleta não cria traces próprios: o que sai dela sai por log e métrica.
/// </summary>
public sealed class PrivacidadeDaColetaTests(ContainersFixture containers)
{
    private static readonly string[] EmClaro =
    [
        Fixtures.DocumentoDeMariana, Fixtures.DocumentoDeJoao, Fixtures.DocumentoDeCarla, Fixtures.ContaDeMariana,
        "529.982.247-25", "111.444.777-35",
    ];

    [Fact]
    public async Task Nenhum_documento_nem_conta_em_claro_no_mongodb_nem_nos_logs()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var lista = await ListaFalsa.IniciarAsync();
        var logs = new LogsEmMemoria();
        using var ambiente = new AmbienteDaColeta(containers.ConexaoDoMongo, lista.Endereco, logs);
        await Indices.CriarAsync(ambiente.Banco, ct);

        // Pelo evento: válido, repetido, inválido e fora do contrato depois de REJECTED.
        await ambiente.Processador.ProcessarEventoAsync(Fixtures.Json(Fixtures.Evento(Fixtures.Mariana())), ct);
        await ambiente.Processador.ProcessarEventoAsync(Fixtures.Json(Fixtures.Evento(Fixtures.Mariana())), ct);
        var semOrg = Fixtures.Joao();
        semOrg.Remove("serverOrgId");
        await ambiente.Processador.ProcessarEventoAsync(Fixtures.Json(Fixtures.Evento(semOrg)), ct);
        var mascarado = Fixtures.Joao();
        mascarado["documento"] = "111.444.777-35";
        await ambiente.Processador.ProcessarEventoAsync(Fixtures.Json(Fixtures.Evento(mascarado)), ct);

        // Pela lista: a inteira, com um ausente e um revogado, e uma que falha no meio.
        lista.Por(Fixtures.Carla());
        lista.Por(Fixtures.Mariana("REJECTED", Fixtures.Base.AddMinutes(5)));
        using var cliente = new HttpClient();
        await ambiente.Conferencia(cliente).RodarSeDevidaAsync(ct);
        lista.FalharNaPagina = 1;
        ambiente.Relogio.Advance(TimeSpan.FromHours(1));
        await ambiente.Conferencia(cliente).RodarSeDevidaAsync(ct);
        await ambiente.Aplicacao.AplicarAsync("urn:bancolento:CARLA0001", [new RecursoDaApi("ACCOUNT", "conta-carla-1", "AVAILABLE")], ct);
        await new ContagemPeriodica(ambiente.Base, ambiente.Fluxos, ambiente.Metricas, ambiente.Relogio, ambiente.Logs.CreateLogger<ContagemPeriodica>()).ContarAsync(ct);

        var tudo = new List<string>();
        foreach (var nome in await (await ambiente.Banco.ListCollectionNamesAsync(cancellationToken: ct)).ToListAsync(ct))
        {
            tudo.AddRange((await ambiente.Banco.GetCollection<BsonDocument>(nome).Find(FilterDefinition<BsonDocument>.Empty).ToListAsync(ct)).Select(d => d.ToJson()));
        }

        tudo.AddRange(logs.Linhas);
        Assert.NotEmpty(logs.Linhas);
        Assert.Equal(3, await ambiente.Colecao(ColecoesDaColeta.Consentimentos).CountDocumentsAsync(FilterDefinition<BsonDocument>.Empty, cancellationToken: ct));
        foreach (var valor in EmClaro)
        {
            Assert.DoesNotContain(tudo, linha => linha.Contains(valor, StringComparison.Ordinal));
        }
    }
}
